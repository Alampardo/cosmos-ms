<#
.SYNOPSIS
  Prueba de extremo a extremo de Cosmos.Reportes (CQRS): emite boletos por el gateway y verifica que
  aparecen en los tres reportes, que llegan solo por RabbitMQ y que los totales cuadran.

.DESCRIPTION
  1. Prepara un vendedor con sucursal propia (la sucursal viaja en el JWT y Ventas la copia en la venta).
  2. Programa un viaje nuevo (viaje.programado -> Reportes registra su capacidad).
  3. Toma una "foto" de los tres reportes del día.
  4. El vendedor vende 2 boletos en efectivo (venta.boletos-emitidos) y un pasajero compra 1 con QR en la
     pasarela simulada (venta.boletos-emitidos + pago.confirmado).
  5. Espera a que los reportes reflejen exactamente esas ventas (diferencias contra la foto).
  6. Anula un boleto (venta.boletos-anulados) y verifica el descuento.
  7. Verifica que la cola reportes.eventos quedó vacía, con consumidor y sin mensajes muertos.

  Requiere el perfil "reportes" levantado (docker compose --profile reportes up -d) y la pasarela SIMULADA.
  Se puede correr varias veces. Devuelve 0 si todo pasa y 1 si algo falla.

.EXAMPLE
  .\scripts\e2e-reportes.ps1

.EXAMPLE
  # Desarrollo sin Docker (RabbitMQ local con guest)
  .\scripts\e2e-reportes.ps1 -RabbitPanel http://localhost:15672 -RabbitUsuario guest -RabbitClave guest
#>
param(
    [string]$Gateway = 'http://localhost:5000',
    [string]$RabbitPanel = 'http://127.0.0.1:15673',
    [string]$RabbitUsuario = 'cosmos',
    [string]$RabbitClave = 'cambiar-rabbit',
    [string]$AdminUsuario = 'admin',
    [string]$AdminClave = 'Admin123*',
    [string]$Sucursal = 'Terminal E2E Reportes'
)

$ErrorActionPreference = 'Stop'
$Gateway = $Gateway.TrimEnd('/'); $RabbitPanel = $RabbitPanel.TrimEnd('/')
$script:fallas = 0; $script:n = 0
$mqAuth = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("${RabbitUsuario}:${RabbitClave}")) }
$hoy = (Get-Date).ToString('yyyy-MM-dd')

# ------------------------------------------------------------------ ayudas
function Verificar([bool]$condicion, [string]$texto) {
    $script:n++
    if ($condicion) { Write-Host ("OK    {0,2}. {1}" -f $script:n, $texto) -ForegroundColor Green }
    else { Write-Host ("FALLA {0,2}. {1}" -f $script:n, $texto) -ForegroundColor Red; $script:fallas++ }
}
function Titulo([string]$t) { Write-Host "`n=== $t ===" -ForegroundColor Cyan }

function Api([string]$metodo, [string]$url, [string]$token, $cuerpo, [string]$form) {
    $h = @{}; if ($token) { $h.Authorization = "Bearer $token" }
    $p = @{ Uri = $url; Method = $metodo; Headers = $h; UseBasicParsing = $true }
    if ($null -ne $cuerpo) { $p.ContentType = 'application/json; charset=utf-8'; $p.Body = [Text.Encoding]::UTF8.GetBytes(($cuerpo | ConvertTo-Json -Depth 8)) }
    if ($form) { $p.ContentType = 'application/x-www-form-urlencoded'; $p.Body = $form }
    try {
        $r = Invoke-WebRequest @p
        $s = [int]$r.StatusCode; $txt = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray())
    } catch {
        if (-not $_.Exception.Response) { throw }
        $s = [int]$_.Exception.Response.StatusCode
        $txt = (New-Object IO.StreamReader($_.Exception.Response.GetResponseStream(), [Text.Encoding]::UTF8)).ReadToEnd()
    }
    $d = $null
    if ($txt -and ($txt.TrimStart().StartsWith('{') -or $txt.TrimStart().StartsWith('['))) { $d = $txt | ConvertFrom-Json }
    [pscustomobject]@{ S = $s; D = $d; T = $txt }
}
function Mq([string]$ruta) {
    $o = (Invoke-WebRequest -Uri "$RabbitPanel/api/$ruta" -Headers $mqAuth -UseBasicParsing).Content | ConvertFrom-Json
    if ($o -is [array]) { foreach ($x in $o) { $x } } else { $o }
}
function Esperar([scriptblock]$consulta, [int]$segundos = 30) {
    $fin = (Get-Date).AddSeconds($segundos)
    while ((Get-Date) -lt $fin) { $v = & $consulta; if ($v) { return $v }; Start-Sleep -Milliseconds 500 }
    return $null
}
function Url([string]$s) { [Uri]::EscapeDataString($s) }

# Foto de los tres reportes: lo que importa para comparar antes / después.
function Foto() {
    $v = (Api GET "$Gateway/api/reportes/ventas-por-vendedor?desde=$hoy&hasta=$hoy&sucursal=$(Url $Sucursal)" $adm).D
    $fila = @($v.filas) | Where-Object { $_.vendedor -eq $vendedor }
    $i = (Api GET "$Gateway/api/reportes/ingresos?desde=$hoy&hasta=$hoy&agrupacion=dia" $adm).D.totales
    $salida = ([datetime]$viaje.fechaSalida).ToString('yyyy-MM-dd')
    $o = @((Api GET "$Gateway/api/reportes/ocupacion-por-ruta?desde=$salida&hasta=$salida" $adm).D.filas) | Where-Object { $_.idRuta -eq $viaje.idRuta }
    [pscustomobject]@{
        VBoletos = [int]$fila.boletosEmitidos; VMonto = [decimal]$fila.montoEmitido; VAnulados = [int]$fila.boletosAnulados; VNeto = [decimal]$fila.montoNeto
        IBoletos = [int]$i.boletosEmitidos; IVentanilla = [decimal]$i.ventanilla; IEnLinea = [decimal]$i.enLinea
        IAnulado = [decimal]$i.montoAnulado; IPagos = [decimal]$i.pagosAcreditados
        OVendidos = [int]$o.asientosVendidos; OOfrecidos = [int]$o.asientosOfrecidos; OViajes = [int]$o.viajes
    }
}

# ------------------------------------------------------------------ preparación
Titulo "Preparación ($Gateway)"
foreach ($i in 1..60) { try { Invoke-RestMethod "$Gateway/health" | Out-Null; break } catch { Start-Sleep 2 } }
$login = Api POST "$Gateway/api/auth/login" $null @{ usuario = $AdminUsuario; password = $AdminClave }
if ($login.S -ne 200) { Write-Host "No se pudo iniciar sesión como $AdminUsuario ($($login.S)): $($login.T)" -ForegroundColor Red; exit 1 }
$adm = $login.D.token

$sonda = Api GET "$Gateway/api/reportes/ingresos?desde=$hoy&hasta=$hoy" $adm
Verificar ($sonda.S -eq 200) "Cosmos.Reportes responde por el gateway (HTTP $($sonda.S))"
if ($sonda.S -ne 200) { Write-Host '¿Está levantado el perfil? docker compose --profile reportes up -d' -ForegroundColor Yellow; exit 1 }
Verificar ((Api GET "$Gateway/api/reportes/ingresos?desde=$hoy&hasta=$hoy" $null).S -eq 401) 'Sin token: 401'

$roles = (Api GET "$Gateway/api/roles" $adm).D
$idVendedor = ($roles | Where-Object { $_.nombre -eq 'VENDEDOR' }).idRol
$idPasajero = ($roles | Where-Object { $_.nombre -eq 'PASAJERO' }).idRol
$vendedor = 'e2e-reportes'
$u = (Api GET "$Gateway/api/usuarios" $adm).D | Where-Object { $_.username -eq $vendedor }
if (-not $u) {
    $u = (Api POST "$Gateway/api/usuarios" $adm @{ nombre = 'Vendedor'; apellido = 'Reportes'; email = 'e2e-reportes@cosmos.test'; username = $vendedor
        password = 'reportes-2026'; idRoles = @($idVendedor); sucursal = $Sucursal }).D
} elseif ($u.sucursal -ne $Sucursal) {
    $u = (Api PUT "$Gateway/api/usuarios/$($u.idUsuario)" $adm @{ nombre = $u.nombre; apellido = $u.apellido; ci = $u.ci; email = $u.email; username = $u.username; activo = $true; sucursal = $Sucursal }).D
}
Verificar ($u.sucursal -eq $Sucursal) "Vendedor $vendedor con sucursal ""$($u.sucursal)"""
$ven = (Api POST "$Gateway/api/auth/login" $null @{ usuario = $vendedor; password = 'reportes-2026' }).D.token
$sinPermiso = (Api GET "$Gateway/api/reportes/ingresos?desde=$hoy&hasta=$hoy" $ven).S
Verificar ($sinPermiso -eq 403) "El vendedor (sin REPORTES_VER) recibe 403"

$null = Api POST "$Gateway/api/usuarios" $adm @{ nombre = 'Pasajero'; apellido = 'Reportes'; email = 'e2e-rep-pas@cosmos.test'; username = 'e2e-rep-pas'; password = 'reportes-2026'; idRoles = @($idPasajero) }
$pas = (Api POST "$Gateway/api/auth/login" $null @{ usuario = 'e2e-rep-pas'; password = 'reportes-2026' }).D.token
Verificar ([bool]$ven -and [bool]$pas) 'Vendedor y pasajero con sesión'

# Viaje nuevo: primera fecha libre de un horario Santa Cruz -> Cochabamba.
$horario = (Api GET "$Gateway/api/horarios" $adm).D | Where-Object { $_.origen -like 'Santa Cruz*' -and $_.destino -eq 'Cochabamba' } | Select-Object -First 1
$buses = @((Api GET "$Gateway/api/buses" $adm).D | Where-Object { $_.activo -and $_.totalAsientos -gt 0 })
$viaje = $null
foreach ($dias in 1..90) {
    $fecha = (Get-Date).AddDays($dias).ToString('yyyy-MM-dd')
    foreach ($b in $buses) {
        $r = Api POST "$Gateway/api/viajes" $adm @{ idHorario = $horario.idHorario; idBus = $b.idBus; fechaSalida = $fecha }
        if ($r.S -eq 201) { $viaje = $r.D; break }
    }
    if ($viaje) { break }
}
Verificar ($null -ne $viaje) "Viaje $($viaje.idViaje) programado: $($viaje.origen) -> $($viaje.destino) $($viaje.fechaSalida), $($viaje.totalAsientos) asientos"
if (-not $viaje) { exit 1 }

# El viaje programado llega a Reportes: la ocupación de su ruta ese día suma sus asientos.
$antes = Esperar { $f = Foto; if ($f.OOfrecidos -ge $viaje.totalAsientos) { $f } }
Verificar ($null -ne $antes) "viaje.programado consumido: la ruta ofrece $($antes.OOfrecidos) asientos en $($antes.OViajes) viaje(s) ese día"

$doc = Get-Random -Minimum 1000000 -Maximum 9999999
function Reservar([string]$token, [int[]]$asientos) {
    $script:doc++
    $r = Api POST "$Gateway/api/reservas" $token @{
        idViaje = $viaje.idViaje
        cliente = @{ documento = "R$($script:doc)"; nombres = 'Cliente'; apellidos = 'Reportes' }
        asientos = @($asientos | ForEach-Object { @{ numero = $_; pasajero = @{ documento = "RP$($script:doc)-$_"; nombres = 'Pasajero'; apellidos = "N$_" } } })
    }
    if ($r.S -ne 201) { throw "No se pudo reservar $($asientos -join ','): $($r.S) $($r.T)" }
    $r.D
}

# ------------------------------------------------------------------ emisión
Titulo 'Emisión de boletos: 2 en ventanilla (efectivo) y 1 en línea (QR)'
$rv = Reservar $ven @(1, 2)
$cv = Api POST "$Gateway/api/reservas/$($rv.idReserva)/confirmar" $ven $null
$ventaEf = $cv.D
Verificar ($cv.S -eq 200 -and @($ventaEf.boletos).Count -eq 2) "Venta $($ventaEf.idVenta) en efectivo por Bs $($ventaEf.total): $(($ventaEf.boletos | ForEach-Object codigo) -join ', ')"

$rq = Reservar $pas @(3)
$pago = (Api POST "$Gateway/api/pagos" $pas @{ idReserva = $rq.idReserva }).D
$null = Api POST "$Gateway$(([Uri]$pago.urlPasarela).AbsolutePath)/pagar" $null $null "monto=$($pago.monto)"
$rqOk = Esperar { $x = (Api GET "$Gateway/api/reservas/$($rq.idReserva)" $pas).D; if ($x.idVenta) { $x } }
Verificar ($null -ne $rqOk) "Venta $($rqOk.idVenta) en línea pagada con QR (Bs $($pago.monto))"

# ------------------------------------------------------------------ los boletos aparecen en los reportes
Titulo 'Los boletos aparecen en los reportes (llegan por RabbitMQ)'
$esperado = @{ VBoletos = $antes.VBoletos + 2; IBoletos = $antes.IBoletos + 3; OVendidos = $antes.OVendidos + 3 }
$despues = Esperar { $f = Foto; if ($f.VBoletos -ge $esperado.VBoletos -and $f.IBoletos -ge $esperado.IBoletos -and $f.OVendidos -ge $esperado.OVendidos -and $f.IPagos -ge $antes.IPagos + $pago.monto) { $f } }
if (-not $despues) { $despues = Foto }
Verificar ($despues.VBoletos -eq $esperado.VBoletos -and $despues.VMonto -eq $antes.VMonto + $ventaEf.total) "Ventas por vendedor ($Sucursal / $vendedor): +2 boletos, +Bs $($despues.VMonto - $antes.VMonto) (venta: Bs $($ventaEf.total))"
Verificar ($despues.OVendidos -eq $esperado.OVendidos) "Ocupación por ruta: +$($despues.OVendidos - $antes.OVendidos) asientos vendidos de $($despues.OOfrecidos) ofrecidos"
Verificar ($despues.IBoletos -eq $esperado.IBoletos) "Ingresos del día: +$($despues.IBoletos - $antes.IBoletos) boletos"
Verificar ($despues.IVentanilla - $antes.IVentanilla -eq $ventaEf.total -and $despues.IEnLinea - $antes.IEnLinea -eq $pago.monto) "Ingresos por canal: ventanilla +Bs $($despues.IVentanilla - $antes.IVentanilla), en línea +Bs $($despues.IEnLinea - $antes.IEnLinea)"
Verificar ($despues.IPagos - $antes.IPagos -eq $pago.monto) "Pagos acreditados: +Bs $($despues.IPagos - $antes.IPagos) (pago.confirmado)"

# ------------------------------------------------------------------ anulación
Titulo 'Anulación de un boleto en efectivo'
$b = $ventaEf.boletos[0]
$an = Api POST "$Gateway/api/ventas/$($ventaEf.idVenta)/anular" $adm @{ idBoletos = @($b.idBoleto); motivo = 'Prueba de extremo a extremo de Reportes' }
Verificar ($an.S -eq 200) "ADMIN anula $($b.codigo) (Bs $($b.precio))"
$tras = Esperar { $f = Foto; if ($f.VAnulados -ge $despues.VAnulados + 1) { $f } }
if (-not $tras) { $tras = Foto }
Verificar ($tras.VAnulados -eq $despues.VAnulados + 1 -and $tras.VNeto -eq $despues.VNeto - $b.precio) "Ventas por vendedor: 1 anulado más, neto -Bs $($despues.VNeto - $tras.VNeto)"
Verificar ($tras.OVendidos -eq $despues.OVendidos - 1) 'Ocupación: el asiento anulado deja de contar'
Verificar ($tras.IAnulado - $despues.IAnulado -eq $b.precio) "Ingresos: anulado +Bs $($tras.IAnulado - $despues.IAnulado)"

# ------------------------------------------------------------------ cola
Titulo 'Cola de Reportes en RabbitMQ'
$q = Mq 'queues/%2F/reportes.eventos'
$dlq = Mq 'queues/%2F/reportes.eventos.dlq'
Verificar ($q.consumers -ge 1 -and $q.messages -eq 0) "reportes.eventos: $($q.consumers) consumidor(es), $($q.messages) mensaje(s) pendientes"
Verificar ($dlq.messages -eq 0) "reportes.eventos.dlq: $($dlq.messages) mensaje(s) muertos"
$enlaces = @(Mq 'exchanges/%2F/cosmos.eventos/bindings/source' | Where-Object { $_.destination -eq 'reportes.eventos' } | ForEach-Object routing_key)
Verificar (@('viaje.programado', 'venta.boletos-emitidos', 'venta.boletos-anulados', 'pago.confirmado' | Where-Object { $enlaces -notcontains $_ }).Count -eq 0) "Enlaces: $($enlaces -join ', ')"

# ------------------------------------------------------------------ resultado
Write-Host ''
if ($script:fallas -eq 0) { Write-Host "TODO OK: $($script:n) verificaciones." -ForegroundColor Green; exit 0 }
Write-Host "$($script:fallas) de $($script:n) verificaciones fallaron." -ForegroundColor Red; exit 1
