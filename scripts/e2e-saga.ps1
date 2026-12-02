<#
.SYNOPSIS
  Prueba de punta a punta del SAGA Ventas <-> Pagos con RabbitMQ real, entrando siempre por el gateway.

.DESCRIPTION
  Escenarios:
    1. Pago exitoso que emite los boletos.
    2. Pago rechazado que libera los asientos.
    3. Pago que llega después de vencer la reserva: venta.fallida -> devolución (compensación).
    4. Anulación de un boleto pagado -> devolución parcial.
    5. Entrega duplicada del mismo pago.confirmado (publicado a mano en RabbitMQ) sin efectos.
  Al final verifica que las colas (incluidas las de mensajes muertos) queden vacías.

  Requiere los cinco procesos levantados (Seguridad, Catálogo, Ventas, Pagos, Gateway), RabbitMQ con el
  panel de administración y la pasarela SIMULADA. El escenario 3 necesita reservas cortas: arrancar Ventas
  con Reservas:MinutosExpiracion = 1 (en Docker: RESERVAS_MINUTOS_EXPIRACION=1); si no, se omite.

  Se puede correr varias veces: crea usuarios y viajes nuevos o reutiliza los existentes.
  Devuelve código de salida 0 si todo pasa y 1 si algo falla.

.EXAMPLE
  # Docker (valores de .env.example)
  .\scripts\e2e-saga.ps1

.EXAMPLE
  # Desarrollo sin Docker (RabbitMQ local con el usuario guest)
  .\scripts\e2e-saga.ps1 -RabbitPanel http://localhost:15672 -RabbitUsuario guest -RabbitClave guest
#>
param(
    [string]$Gateway = 'http://localhost:5000',
    [string]$RabbitPanel = 'http://127.0.0.1:15673',
    [string]$RabbitUsuario = 'cosmos',
    [string]$RabbitClave = 'cambiar-rabbit',
    [string]$AdminUsuario = 'admin',
    [string]$AdminClave = 'Admin123*',
    [int]$EsperaVencimientoSeg = 150
)

$ErrorActionPreference = 'Stop'
$Gateway = $Gateway.TrimEnd('/'); $RabbitPanel = $RabbitPanel.TrimEnd('/')
$script:fallas = 0; $script:omitidos = 0; $script:n = 0
$mqAuth = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("${RabbitUsuario}:${RabbitClave}")) }

# ------------------------------------------------------------------ ayudas
function Verificar([bool]$condicion, [string]$texto) {
    $script:n++
    if ($condicion) { Write-Host ("OK    {0,2}. {1}" -f $script:n, $texto) -ForegroundColor Green }
    else { Write-Host ("FALLA {0,2}. {1}" -f $script:n, $texto) -ForegroundColor Red; $script:fallas++ }
}
function Omitir([string]$texto) { $script:n++; $script:omitidos++; Write-Host ("OMIT  {0,2}. {1}" -f $script:n, $texto) -ForegroundColor Yellow }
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
function Mq([string]$ruta, [string]$metodo = 'GET', $cuerpo) {
    $p = @{ Uri = "$RabbitPanel/api/$ruta"; Method = $metodo; Headers = $mqAuth; UseBasicParsing = $true }
    if ($null -ne $cuerpo) { $p.ContentType = 'application/json'; $p.Body = ($cuerpo | ConvertTo-Json -Depth 6 -Compress) }
    $o = (Invoke-WebRequest @p).Content | ConvertFrom-Json
    # Windows PowerShell 5.1 devuelve un arreglo JSON como UN objeto: se emite elemento por elemento.
    if ($o -is [array]) { foreach ($x in $o) { $x } } else { $o }
}
# Repite $consulta hasta que devuelva algo (o se agote el tiempo). Devuelve el valor o $null.
function Esperar([scriptblock]$consulta, [int]$segundos = 20) {
    $fin = (Get-Date).AddSeconds($segundos)
    while ((Get-Date) -lt $fin) { $v = & $consulta; if ($v) { return $v }; Start-Sleep -Milliseconds 500 }
    return $null
}
function RutaSimulador($pago) { ([Uri]$pago.urlPasarela).AbsolutePath }

# ------------------------------------------------------------------ preparación
Titulo "Preparación ($Gateway)"
foreach ($i in 1..60) { try { Invoke-RestMethod "$Gateway/health" | Out-Null; break } catch { Start-Sleep 2 } }
$login = Api POST "$Gateway/api/auth/login" $null @{ usuario = $AdminUsuario; password = $AdminClave }
if ($login.S -ne 200) { Write-Host "No se pudo iniciar sesión como $AdminUsuario ($($login.S)): $($login.T)" -ForegroundColor Red; exit 1 }
$adm = $login.D.token

$idPasajero = ((Api GET "$Gateway/api/roles" $adm).D | Where-Object { $_.nombre -eq 'PASAJERO' }).idRol
$null = Api POST "$Gateway/api/usuarios" $adm @{ nombre = 'Prueba'; apellido = 'SAGA'; email = 'saga@cosmos.test'; username = 'saga'; password = 'saga-2026'; idRoles = @($idPasajero) }
$pas = (Api POST "$Gateway/api/auth/login" $null @{ usuario = 'saga'; password = 'saga-2026' }).D.token
Verificar ([bool]$pas) 'Pasajero de prueba "saga" con sesión'

# Viaje nuevo: primera fecha libre para el horario Santa Cruz -> Cochabamba de las 08:00 con un bus activo.
$horario = (Api GET "$Gateway/api/horarios" $adm).D | Where-Object { $_.origen -like 'Santa Cruz*' -and $_.destino -eq 'Cochabamba' -and $_.horaSalida -like '08:00*' } | Select-Object -First 1
$buses = @((Api GET "$Gateway/api/buses" $adm).D | Where-Object { $_.activo -and $_.totalAsientos -gt 0 })
$viaje = $null
foreach ($dias in 1..60) {
    $fecha = (Get-Date).AddDays($dias).ToString('yyyy-MM-dd')
    foreach ($b in $buses) {
        $r = Api POST "$Gateway/api/viajes" $adm @{ idHorario = $horario.idHorario; idBus = $b.idBus; fechaSalida = $fecha }
        if ($r.S -eq 201) { $viaje = $r.D; break }
    }
    if ($viaje) { break }
}
Verificar ($null -ne $viaje) "Viaje $($viaje.idViaje) programado: $($viaje.origen) -> $($viaje.destino) $($viaje.fechaSalida), $($viaje.totalAsientos) asientos"
if (-not $viaje) { exit 1 }

$doc = Get-Random -Minimum 1000000 -Maximum 9999999
function Reservar([int[]]$asientos) {
    $script:doc++
    $r = Api POST "$Gateway/api/reservas" $pas @{
        idViaje = $viaje.idViaje
        cliente = @{ documento = "C$($script:doc)"; nombres = 'Cliente'; apellidos = 'SAGA' }
        asientos = @($asientos | ForEach-Object { @{ numero = $_; pasajero = @{ documento = "P$($script:doc)-$_"; nombres = 'Pasajero'; apellidos = "N$_" } } })
    }
    if ($r.S -ne 201) { throw "No se pudo reservar $($asientos -join ','): $($r.S) $($r.T)" }
    $r.D
}
function Libres() { (Api GET "$Gateway/api/viajes/$($viaje.idViaje)/asientos" $pas).D.libres }

# ------------------------------------------------------------------ topología
Titulo 'Topología en RabbitMQ'
$ex = Mq 'exchanges/%2F/cosmos.eventos'
Verificar ($ex.type -eq 'topic' -and $ex.durable) "Exchange cosmos.eventos: $($ex.type), durable=$($ex.durable)"
$colas = @(Mq 'queues/%2F' | Where-Object { $_.name -like '*eventos*' })
foreach ($c in 'ventas.eventos-pagos', 'pagos.eventos-ventas') {
    $q = $colas | Where-Object { $_.name -eq $c }
    Verificar ($q -and $q.durable -and $q.consumers -ge 1) "Cola $c durable con $($q.consumers) consumidor(es)"
}
$enlaces = @(Mq 'exchanges/%2F/cosmos.eventos/bindings/source' | ForEach-Object { "$($_.routing_key)->$($_.destination)" })
Verificar (@('pago.confirmado->ventas.eventos-pagos', 'pago.rechazado->ventas.eventos-pagos', 'venta.fallida->pagos.eventos-ventas', 'venta.boletos-anulados->pagos.eventos-ventas' | Where-Object { $enlaces -notcontains $_ }).Count -eq 0) "Enlaces: $($enlaces -join ', ')"

# ------------------------------------------------------------------ 1. pago exitoso
Titulo 'Escenario 1: pago exitoso que emite los boletos'
$libres0 = Libres
$r1 = Reservar @(1, 2)
$cobro = Api POST "$Gateway/api/pagos" $pas @{ idReserva = $r1.idReserva; monto = 1 }
$pago1 = $cobro.D
Verificar ($cobro.S -eq 201 -and $pago1.monto -eq $r1.total) "Cobro de Bs $($pago1.monto): lo dicta Ventas, no el cliente (que mandó monto=1)"
Verificar ((Api POST "$Gateway/api/pagos" $pas @{ idReserva = $r1.idReserva }).D.idPago -eq $pago1.idPago) 'Pedir el cobro otra vez devuelve el mismo pago'
$aviso = Api GET "$Gateway/api/pasarela/callback?transaction_id=FALSO&identificador=$($pago1.identificador)" $null
Verificar ($aviso.S -eq 200 -and $aviso.D.estado -eq 'DESCARTADO' -and (Api GET "$Gateway/api/pagos/$($pago1.idPago)" $pas).D.estado -eq 'PENDIENTE') 'Un aviso falso al callback público se descarta y no confirma nada'
$pagar = Api POST "$Gateway$(RutaSimulador $pago1)/pagar" $null $null "monto=$($pago1.monto)"
Verificar ($pagar.S -eq 200 -and $pagar.T -match 'Aviso enviado al comercio: HTTP 200') 'El cliente paga en la pasarela simulada y ella avisa al callback'
$confirmada = Esperar { $x = (Api GET "$Gateway/api/reservas/$($r1.idReserva)" $pas).D; if ($x.idVenta) { $x } }
Verificar ($null -ne $confirmada) "Ventas consumió pago.confirmado: reserva $($confirmada.estado), venta $($confirmada.idVenta)"
$venta1 = (Api GET "$Gateway/api/ventas/$($confirmada.idVenta)" $pas).D
Verificar ($venta1.origenConfirmacion -eq 'PAGOS' -and @($venta1.boletos).Count -eq 2 -and $venta1.idPago -eq $pago1.idPago) "Venta de origen PAGOS con 2 boletos: $(($venta1.boletos | ForEach-Object codigo) -join ', ')"
Verificar ((Libres) -eq $libres0 - 2) 'Los dos asientos quedaron vendidos'

# ------------------------------------------------------------------ 2. pago rechazado
Titulo 'Escenario 2: pago rechazado que libera los asientos'
$r2 = Reservar @(3, 4)
Verificar ((Libres) -eq $libres0 - 4) 'Asientos 3 y 4 reservados'
$pago2 = (Api POST "$Gateway/api/pagos" $pas @{ idReserva = $r2.idReserva }).D
$null = Api POST "$Gateway$(RutaSimulador $pago2)/rechazar" $null
$p2 = Esperar { $x = (Api GET "$Gateway/api/pagos/$($pago2.idPago)" $pas).D; if ($x.estado -ne 'PENDIENTE') { $x } }
Verificar ($p2.estado -eq 'RECHAZADO') "Pago RECHAZADO: $($p2.motivo)"
$c2 = Esperar { $x = (Api GET "$Gateway/api/reservas/$($r2.idReserva)" $pas).D; if ($x.estado -ne 'PENDIENTE') { $x } }
Verificar ($c2.estado -eq 'CANCELADA') "Ventas consumió pago.rechazado: reserva $($c2.estado)"
Verificar ((Libres) -eq $libres0 - 2) 'Los asientos 3 y 4 volvieron a estar libres'

# ------------------------------------------------------------------ 3. pago tardío -> compensación
Titulo 'Escenario 3: pago que llega tarde -> venta.fallida -> devolución'
$r3 = Reservar @(5, 6)
$duracion = ([datetime]$r3.expiraEn - [datetime]$r3.fechaCreacion).TotalSeconds
if ($duracion -gt $EsperaVencimientoSeg) {
    Omitir "Las reservas duran $([math]::Round($duracion / 60)) min: arranque Ventas con reservas de 1 minuto (RESERVAS_MINUTOS_EXPIRACION=1) para probar la compensación"
    $null = Api DELETE "$Gateway/api/reservas/$($r3.idReserva)" $pas
} else {
    $pago3 = (Api POST "$Gateway/api/pagos" $pas @{ idReserva = $r3.idReserva }).D
    Write-Host "      (nadie paga: esperando que venza la reserva, ~$([math]::Round($duracion)) s)"
    $exp = Esperar { $x = (Api GET "$Gateway/api/reservas/$($r3.idReserva)" $pas).D; if ($x.estado -eq 'EXPIRADA') { $x } } ($duracion + 40)
    Verificar ($null -ne $exp) 'Ventas expiró la reserva y liberó los asientos'
    $null = Api POST "$Gateway$(RutaSimulador $pago3)/pagar" $null $null "monto=$($pago3.monto)"
    $dev = Esperar { $x = (Api GET "$Gateway/api/pagos/$($pago3.idPago)" $pas).D; if ($x.estado -eq 'DEVUELTO') { $x } } 30
    Verificar ($null -ne $dev) 'El pago tardío se confirmó, Ventas respondió venta.fallida y Pagos lo dejó DEVUELTO'
    $d = @($dev.devoluciones)[0]
    Verificar (@($dev.devoluciones).Count -eq 1 -and $d.motivo -eq 'VENTA_FALLIDA' -and $d.monto -eq $pago3.monto) "Una devolución de Bs $($d.monto) ($($d.motivo)): $($d.detalle)"
    Verificar (-not (Api GET "$Gateway/api/reservas/$($r3.idReserva)" $pas).D.idVenta) 'La reserva vencida no generó venta'
}

# ------------------------------------------------------------------ 4. anulación de un boleto pagado
Titulo 'Escenario 4: anulación de un boleto pagado -> devolución parcial'
$b = $venta1.boletos[0]
$an = Api POST "$Gateway/api/ventas/$($venta1.idVenta)/anular" $adm @{ idBoletos = @($b.idBoleto); motivo = 'Prueba de punta a punta del SAGA' }
Verificar ($an.S -eq 200) "ADMIN anula $($b.codigo) (asiento $($b.numeroAsiento))"
$devs = Esperar { $x = @((Api GET "$Gateway/api/devoluciones?idPago=$($pago1.idPago)" $adm).D); if ($x.Count -gt 0) { , $x } }
Verificar ($devs -and $devs[0].motivo -eq 'BOLETOS_ANULADOS' -and $devs[0].monto -eq $b.precio) "Pagos consumió venta.boletos-anulados: devolución de Bs $($devs[0].monto) ($($devs[0].detalle))"
$p1 = (Api GET "$Gateway/api/pagos/$($pago1.idPago)" $adm).D
Verificar ($p1.estado -eq 'CONFIRMADO' -and $p1.montoDevuelto -eq $b.precio) "Pago $($p1.idPago): $($p1.estado), devuelto Bs $($p1.montoDevuelto) de $($p1.montoAcreditado)"

# ------------------------------------------------------------------ 5. entrega duplicada
Titulo 'Escenario 5: RabbitMQ entrega dos veces el mismo pago.confirmado'
$sobre = @{ idEvento = [guid]::NewGuid().ToString(); tipo = 'pago.confirmado'; fecha = (Get-Date).ToString('s'); origen = 'e2e-saga'
    datos = @{ idReserva = $venta1.idReserva; idPago = $venta1.idPago; monto = $venta1.total; moneda = 'BOB'; fechaPago = (Get-Date).ToString('s'); pasarela = 'SIMULADA'; idTransaccion = 'duplicado' } } | ConvertTo-Json -Depth 5 -Compress
$pub = Mq 'exchanges/%2F/cosmos.eventos/publish' 'POST' @{ properties = @{ delivery_mode = 2; message_id = 'duplicado' }; routing_key = 'pago.confirmado'; payload = $sobre; payload_encoding = 'string' }
Verificar ($pub.routed) 'Publicado a mano en cosmos.eventos (enrutado a la cola de Ventas)'
Start-Sleep 4
$v = (Api GET "$Gateway/api/ventas/$($venta1.idVenta)" $adm).D
Verificar (@($v.boletos).Count -eq 2 -and (Api GET "$Gateway/api/reservas/$($venta1.idReserva)" $pas).D.idVenta -eq $venta1.idVenta) 'Ventas lo procesó sin efectos: la misma venta y los mismos 2 boletos'
Verificar (@((Api GET "$Gateway/api/devoluciones?idPago=$($pago1.idPago)" $adm).D).Count -eq 1) 'Y no pidió ninguna devolución (no hubo venta.fallida)'

# ------------------------------------------------------------------ estado final
Titulo 'Estado final de las colas'
# Una cola sin consumidor es la de un servicio de perfil opcional que no está levantado (Reportes,
# Notificaciones): sus eventos esperan ahí a propósito, hasta que arranque. Se exigen vacías las colas
# con consumidor y TODAS las de mensajes muertos (.dlq).
$aRevisar = { param($q) $q.name -like '*.dlq' -or $q.consumers -gt 0 }
$vacias = Esperar { $q = @(Mq 'queues/%2F' | Where-Object { $_.name -like '*eventos*' } | Where-Object { & $aRevisar $_ }); if (@($q | Where-Object { $_.messages -gt 0 }).Count -eq 0) { , $q } } 15
foreach ($q in @(Mq 'queues/%2F' | Where-Object { $_.name -like '*eventos*' })) {
    $nota = if (& $aRevisar $q) { '' } else { ' (servicio no levantado: los eventos esperan)' }
    Write-Host "      $($q.name): $($q.messages) mensajes, $($q.consumers) consumidor(es)$nota"
}
Verificar ($null -ne $vacias) 'Las colas con consumidor y las de mensajes muertos (.dlq) quedaron vacías'

Write-Host ''
if ($script:fallas -eq 0) {
    Write-Host ("TODO OK: {0} verificaciones{1}" -f ($script:n - $script:omitidos), $(if ($script:omitidos) { ", $($script:omitidos) omitida(s)" } else { '' })) -ForegroundColor Green
    exit 0
}
Write-Host "$($script:fallas) FALLA(S)" -ForegroundColor Red
exit 1
