<#
.SYNOPSIS
  Prueba de un cobro REAL con Libélula por 1 Bs, de punta a punta.

.DESCRIPTION
  1. Deja en el catálogo una ruta de prueba "Santa Cruz de la Sierra -> Prueba Libélula" con tarifa de
     1 Bs para el servicio NORMAL (si ya existe, la reutiliza).
  2. Programa un viaje, reserva un asiento y pide el cobro: Pagos registra la deuda en Libélula.
  3. Muestra el QR de Libélula y espera el pago. Al pagarlo (1 Bs reales), Libélula avisa al callback,
     Pagos verifica con CONSULTAR PAGOS, acredita, y Ventas emite el boleto.

  Requiere Pagos con PASARELA_PROVEEDOR=Libelula, LIBELULA_APPKEY, LIBELULA_URL_BASE y una
  PASARELA_CALLBACK_URL pública (ver README, "Configurar Libélula"). La appkey nunca pasa por este script.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\prueba-libelula.ps1
#>
param(
    [string]$Gateway = 'http://localhost:5000',
    [string]$AdminUsuario = 'admin',
    [string]$AdminClave = 'Admin123*',
    [decimal]$Precio = 1,
    [int]$EsperaMinutos = 14
)

$ErrorActionPreference = 'Stop'
$Gateway = $Gateway.TrimEnd('/')
$NombreCiudad = 'Prueba Libélula'

function Api([string]$metodo, [string]$url, [string]$token, $cuerpo) {
    $h = @{}; if ($token) { $h.Authorization = "Bearer $token" }
    $p = @{ Uri = $url; Method = $metodo; Headers = $h; UseBasicParsing = $true }
    if ($null -ne $cuerpo) { $p.ContentType = 'application/json; charset=utf-8'; $p.Body = [Text.Encoding]::UTF8.GetBytes(($cuerpo | ConvertTo-Json -Depth 8)) }
    try { $r = Invoke-WebRequest @p; $s = [int]$r.StatusCode; $txt = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray()) }
    catch {
        if (-not $_.Exception.Response) { throw }
        $s = [int]$_.Exception.Response.StatusCode
        $txt = (New-Object IO.StreamReader($_.Exception.Response.GetResponseStream(), [Text.Encoding]::UTF8)).ReadToEnd()
    }
    $d = $null; if ($txt -and ($txt.TrimStart().StartsWith('{') -or $txt.TrimStart().StartsWith('['))) { $d = $txt | ConvertFrom-Json }
    [pscustomobject]@{ S = $s; D = $d; T = $txt }
}
function Exigir($r, [int[]]$codigos, [string]$que) {
    if ($codigos -notcontains $r.S) { Write-Host "$que falló: HTTP $($r.S) $($r.T)" -ForegroundColor Red; exit 1 }
    $r.D
}

# ------------------------------------------------------------------ catálogo de prueba
$login = Api POST "$Gateway/api/auth/login" $null @{ usuario = $AdminUsuario; password = $AdminClave }
$adm = (Exigir $login 200 'Iniciar sesión como admin').token

$ciudades = @((Api GET "$Gateway/api/ciudades" $adm).D)
$origen = $ciudades | Where-Object { $_.nombre -eq 'Santa Cruz de la Sierra' } | Select-Object -First 1
$destino = $ciudades | Where-Object { $_.nombre -eq $NombreCiudad } | Select-Object -First 1
if (-not $destino) {
    # Las rutas deben unir departamentos distintos: la ciudad de prueba va en otro departamento.
    $otroDepto = ($ciudades | Where-Object { $_.idDepartamento -ne $origen.idDepartamento } | Select-Object -First 1).idDepartamento
    $destino = Exigir (Api POST "$Gateway/api/ciudades" $adm @{ idDepartamento = $otroDepto; nombre = $NombreCiudad }) 201 'Crear la ciudad de prueba'
}

$ruta = @((Api GET "$Gateway/api/rutas" $adm).D) | Where-Object { $_.idCiudadOrigen -eq $origen.idCiudad -and $_.idCiudadDestino -eq $destino.idCiudad } | Select-Object -First 1
if (-not $ruta) {
    $ruta = Exigir (Api POST "$Gateway/api/rutas" $adm @{ idCiudadOrigen = $origen.idCiudad; idCiudadDestino = $destino.idCiudad; distanciaKm = 10; tiempoEstimadoMin = 30 }) 201 'Crear la ruta de prueba'
}

$horario = @((Api GET "$Gateway/api/horarios" $adm).D) | Where-Object { $_.idRuta -eq $ruta.idRuta } | Select-Object -First 1
if (-not $horario) {
    $horario = Exigir (Api POST "$Gateway/api/horarios" $adm @{ idRuta = $ruta.idRuta; horaSalida = '23:00'; horaLlegada = '23:30'; dias = @('LUN', 'MAR', 'MIE', 'JUE', 'VIE', 'SAB', 'DOM') }) 201 'Crear el horario de prueba'
}

$bus = @((Api GET "$Gateway/api/buses" $adm).D) | Where-Object { $_.activo -and $_.totalAsientos -gt 0 -and $_.tipoServicio -eq 'NORMAL' } | Select-Object -First 1
if (-not $bus) { Write-Host 'No hay un bus NORMAL activo.' -ForegroundColor Red; exit 1 }
$hoy = (Get-Date).ToString('yyyy-MM-dd')
$tarifa = @((Api GET "$Gateway/api/tarifas?idRuta=$($ruta.idRuta)&idTipoServicio=$($bus.idTipoServicio)" $adm).D) | Select-Object -First 1
if (-not $tarifa) {
    $tarifa = Exigir (Api POST "$Gateway/api/tarifas" $adm @{ idRuta = $ruta.idRuta; idTipoServicio = $bus.idTipoServicio; precio = $Precio; vigenteDesde = $hoy }) 201 'Crear la tarifa de prueba'
} elseif ([decimal]$tarifa.precio -ne $Precio) {
    $tarifa = Exigir (Api PUT "$Gateway/api/tarifas/$($tarifa.idTarifa)" $adm @{ idRuta = $ruta.idRuta; idTipoServicio = $bus.idTipoServicio; precio = $Precio; vigenteDesde = $tarifa.vigenteDesde; vigenteHasta = $tarifa.vigenteHasta }) 200 'Ajustar la tarifa de prueba'
}
Write-Host "Ruta de prueba $($ruta.idRuta): $($origen.nombre) -> $NombreCiudad, $($horario.horaSalida), bus $($bus.numeroInterno) ($($bus.tipoServicio)), tarifa Bs $($tarifa.precio)"

# ------------------------------------------------------------------ viaje, reserva y cobro
$viaje = $null
foreach ($dias in 1..60) {
    $fecha = (Get-Date).AddDays($dias).ToString('yyyy-MM-dd')
    $r = Api POST "$Gateway/api/viajes" $adm @{ idHorario = $horario.idHorario; idBus = $bus.idBus; fechaSalida = $fecha }
    if ($r.S -eq 201) { $viaje = $r.D; break }
}
if (-not $viaje) { Write-Host 'No se pudo programar un viaje de prueba.' -ForegroundColor Red; exit 1 }

$idPasajero = ((Api GET "$Gateway/api/roles" $adm).D | Where-Object { $_.nombre -eq 'PASAJERO' }).idRol
$null = Api POST "$Gateway/api/usuarios" $adm @{ nombre = 'Prueba'; apellido = 'Libelula'; email = 'libelula@cosmos.test'; username = 'libelula'; password = 'libelula-2026'; idRoles = @($idPasajero) }
$pas = (Exigir (Api POST "$Gateway/api/auth/login" $null @{ usuario = 'libelula'; password = 'libelula-2026' }) 200 'Iniciar sesión como pasajero').token

$doc = "$(Get-Random -Minimum 1000000 -Maximum 9999999)"
$reserva = Exigir (Api POST "$Gateway/api/reservas" $pas @{
        idViaje = $viaje.idViaje
        cliente = @{ documento = $doc; nombres = 'Cliente'; apellidos = 'Prueba' }
        asientos = @(@{ numero = 1; pasajero = @{ documento = $doc; nombres = 'Cliente'; apellidos = 'Prueba' } })
    }) 201 'Reservar'
Write-Host "Viaje $($viaje.idViaje) del $($viaje.fechaSalida); reserva $($reserva.idReserva) por Bs $($reserva.total)"

$pago = Exigir (Api POST "$Gateway/api/pagos" $pas @{ idReserva = $reserva.idReserva }) 200, 201 'Pedir el cobro'
Write-Host ''
Write-Host "Cobro registrado en $($pago.pasarela)" -ForegroundColor Green
Write-Host "  Referencia:            $($pago.identificador)"
Write-Host "  Transacción:           $($pago.idTransaccion)"
Write-Host "  Código de recaudación: $($pago.codigoRecaudacion)"
Write-Host "  Monto:                 Bs $($pago.monto)"
Write-Host "  QR:                    $($pago.qr)"
Write-Host "  Pasarela de pagos:     $($pago.urlPasarela)"
Write-Host ''
Write-Host "Pague el QR (o la pasarela) por Bs $($pago.monto). Se espera hasta $EsperaMinutos min..." -ForegroundColor Cyan

# ------------------------------------------------------------------ espera del pago
$fin = (Get-Date).AddMinutes($EsperaMinutos)
$estado = 'PENDIENTE'
while ((Get-Date) -lt $fin) {
    Start-Sleep 5
    $p = (Api GET "$Gateway/api/pagos/$($pago.idPago)" $pas).D
    if ($p.estado -ne $estado) { $estado = $p.estado; Write-Host "  $(Get-Date -Format HH:mm:ss) pago $estado" }
    if ($estado -ne 'PENDIENTE') { break }
}
if ($estado -ne 'CONFIRMADO') { Write-Host "El pago terminó en $estado." -ForegroundColor Yellow; exit 1 }

foreach ($i in 1..30) {
    $r = (Api GET "$Gateway/api/reservas/$($reserva.idReserva)" $pas).D
    if ($r.idVenta) { break }; Start-Sleep 1
}
if (-not $r.idVenta) { Write-Host 'El pago se acreditó pero Ventas no emitió la venta.' -ForegroundColor Red; exit 1 }
$venta = (Api GET "$Gateway/api/ventas/$($r.idVenta)" $pas).D
Write-Host "Venta $($venta.idVenta) emitida: $(@($venta.boletos).Count) boleto(s), Bs $($venta.total)" -ForegroundColor Green
