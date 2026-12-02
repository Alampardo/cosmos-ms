<#
.SYNOPSIS
  Prueba de extremo a extremo del perfil "correo": DNS (Bind9), servidor de correo y Cosmos.Notificaciones.

.DESCRIPTION
  1. DNS: consulta el Bind9 publicado en el equipo (MX, registros A del gateway y del frontend, PTR inverso).
  2. Historial: GET /api/notificaciones responde 200 al ADMIN, 401 sin token y 403 sin NOTIFICACIONES_VER.
  3. Vende 2 boletos en ventanilla con correo pasajero1@correotecnoweb.com y verifica que la notificación
     queda ENVIADO y que el correo llegó al buzón (doveadm search dentro del contenedor del servidor).
  4. Idempotencia: vuelve a publicar DOS veces el mismo evento (el original, tomado del outbox de Ventas)
     en la cola notificaciones.eventos: no aparece otra notificación ni otro correo.
  5. Anula un boleto: llega el correo de anulación.
  6. Compra en línea pagada con QR (pasarela SIMULADA) para pasajero2: llegan el correo de los boletos y
     el del pago acreditado.
  7. Falla del servidor de correo: detiene el contenedor, vende otro boleto, la notificación queda
     PENDIENTE con intentos y error; al volver el servidor se envía sola y el correo llega.
  8. La cola notificaciones.eventos queda vacía, con consumidor y sin mensajes muertos.

  Requiere el perfil levantado (docker compose --profile correo up -d) y la pasarela SIMULADA.
  Se puede correr varias veces. Devuelve 0 si todo pasa y 1 si algo falla.

.EXAMPLE
  .\scripts\e2e-correo.ps1
#>
param(
    [string]$Gateway = 'http://localhost:5000',
    [string]$Dns = '127.0.0.1',
    [string]$RabbitPanel = 'http://127.0.0.1:15673',
    [string]$RabbitUsuario = 'cosmos',
    [string]$RabbitClave = 'cambiar-rabbit',
    [string]$AdminUsuario = 'admin',
    [string]$AdminClave = 'Admin123*',
    [string]$Buzon1 = 'pasajero1@correotecnoweb.com',
    [string]$Buzon2 = 'pasajero2@correotecnoweb.com'
)

$ErrorActionPreference = 'Stop'
$Gateway = $Gateway.TrimEnd('/'); $RabbitPanel = $RabbitPanel.TrimEnd('/')
$script:fallas = 0; $script:n = 0
$mqAuth = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("${RabbitUsuario}:${RabbitClave}")) }
Push-Location (Split-Path $PSScriptRoot -Parent)   # docker compose se ejecuta desde la raíz del repositorio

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
# docker compose sin que su salida de progreso (stderr) corte el script.
function Compose {
    $ErrorActionPreference = 'Continue'
    $input | docker compose @args 2>$null
}
# Notificaciones de una reserva (todas las páginas que hagan falta: son pocas).
function Notificaciones([int]$idReserva, [string]$tipo) {
    $r = Api GET "$Gateway/api/notificaciones?idReserva=$idReserva&tipo=$tipo&tamano=100" $adm
    @($r.D.items)
}
# Correos en la bandeja de entrada que contienen el texto (búsqueda de Dovecot dentro del contenedor).
function CorreosCon([string]$buzon, [string]$texto) {
    $salida = Compose exec -T mailserver doveadm search -u $buzon mailbox INBOX text $texto
    @($salida | Where-Object { $_ -match '\S' }).Count
}
# Correos con el Message-ID estable de un evento ({IdEvento}@correotecnoweb.com).
function CorreosDelEvento([string]$buzon, [string]$idEvento) {
    $salida = Compose exec -T mailserver doveadm search -u $buzon mailbox INBOX header Message-ID $idEvento
    @($salida | Where-Object { $_ -match '\S' }).Count
}
function AsuntoDe([string]$buzon, [string]$texto) {
    $salida = Compose exec -T mailserver doveadm -f flow fetch -u $buzon hdr.subject mailbox INBOX text $texto
    $crudo = (@($salida) -join ' ') -replace '^.*?hdr\.subject=', ''
    # Palabras codificadas MIME (=?utf-8?b?...?=) a texto legible.
    [regex]::Replace($crudo, '=\?utf-8\?b\?([^?]*)\?=\s*', { param($m) [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($m.Groups[1].Value)) + ' ' }, 'IgnoreCase')
}

# ------------------------------------------------------------------ DNS
Titulo "DNS de correotecnoweb.com en $Dns"
try {
    $mx = Resolve-DnsName correotecnoweb.com -Type MX -Server $Dns -DnsOnly -ErrorAction Stop | Where-Object Type -eq 'MX'
    Verificar ($mx.NameExchange -eq 'mail.correotecnoweb.com') "MX correotecnoweb.com -> $($mx.NameExchange) (preferencia $($mx.Preference))"
    foreach ($par in @(@('gateway', '172.31.53.50'), @('frontend', '172.31.53.60'), @('mail', '172.31.53.20'))) {
        $a = Resolve-DnsName "$($par[0]).correotecnoweb.com" -Type A -Server $Dns -DnsOnly -ErrorAction Stop | Where-Object Type -eq 'A'
        Verificar ($a.IPAddress -eq $par[1]) "A $($par[0]).correotecnoweb.com -> $($a.IPAddress)"
    }
    $ptr = Resolve-DnsName 172.31.53.20 -Type PTR -Server $Dns -DnsOnly -ErrorAction Stop
    Verificar ($ptr.NameHost -eq 'mail.correotecnoweb.com') "PTR 172.31.53.20 -> $($ptr.NameHost) (zona inversa)"
} catch {
    Verificar $false "El DNS no responde en ${Dns}: $($_.Exception.Message)"
}

# ------------------------------------------------------------------ preparación
Titulo "Preparación ($Gateway)"
foreach ($i in 1..60) { try { Invoke-RestMethod "$Gateway/health" | Out-Null; break } catch { Start-Sleep 2 } }
$login = Api POST "$Gateway/api/auth/login" $null @{ usuario = $AdminUsuario; password = $AdminClave }
if ($login.S -ne 200) { Write-Host "No se pudo iniciar sesión como $AdminUsuario ($($login.S)): $($login.T)" -ForegroundColor Red; Pop-Location; exit 1 }
$adm = $login.D.token

$sonda = Api GET "$Gateway/api/notificaciones" $adm
Verificar ($sonda.S -eq 200) "Cosmos.Notificaciones responde por el gateway (HTTP $($sonda.S), $($sonda.D.total) notificaciones)"
if ($sonda.S -ne 200) {
    Write-Host '¿Está levantado el perfil? docker compose --profile correo up -d   ¿Se aplicó la migración 2026-12-02_notificaciones.sql?' -ForegroundColor Yellow
    Pop-Location; exit 1
}
Verificar ((Api GET "$Gateway/api/notificaciones" $null).S -eq 401) 'Historial sin token: 401'

$roles = (Api GET "$Gateway/api/roles" $adm).D
$idVendedor = ($roles | Where-Object { $_.nombre -eq 'VENDEDOR' }).idRol
$idPasajero = ($roles | Where-Object { $_.nombre -eq 'PASAJERO' }).idRol
$null = Api POST "$Gateway/api/usuarios" $adm @{ nombre = 'Vendedor'; apellido = 'Correo'; email = 'e2e-correo@cosmos.test'; username = 'e2e-correo'
    password = 'correo-2026'; idRoles = @($idVendedor); sucursal = 'Terminal E2E Correo' }
$ven = (Api POST "$Gateway/api/auth/login" $null @{ usuario = 'e2e-correo'; password = 'correo-2026' }).D.token
Verificar ((Api GET "$Gateway/api/notificaciones" $ven).S -eq 403) 'Historial con un vendedor (sin NOTIFICACIONES_VER): 403'
$null = Api POST "$Gateway/api/usuarios" $adm @{ nombre = 'Pasajera'; apellido = 'Dos'; email = $Buzon2; username = 'e2e-correo-pas'; password = 'correo-2026'; idRoles = @($idPasajero) }
$pas = (Api POST "$Gateway/api/auth/login" $null @{ usuario = 'e2e-correo-pas'; password = 'correo-2026' }).D.token
Verificar ([bool]$ven -and [bool]$pas) 'Vendedor y pasajero con sesión'

# Viaje nuevo: primera fecha libre de un horario Santa Cruz -> Cochabamba.
$horario = (Api GET "$Gateway/api/horarios" $adm).D | Where-Object { $_.origen -like 'Santa Cruz*' -and $_.destino -eq 'Cochabamba' } | Select-Object -First 1
$buses = @((Api GET "$Gateway/api/buses" $adm).D | Where-Object { $_.activo -and $_.totalAsientos -gt 0 })
$viaje = $null
foreach ($dias in 1..120) {
    $fecha = (Get-Date).AddDays($dias).ToString('yyyy-MM-dd')
    foreach ($b in $buses) {
        $r = Api POST "$Gateway/api/viajes" $adm @{ idHorario = $horario.idHorario; idBus = $b.idBus; fechaSalida = $fecha }
        if ($r.S -eq 201) { $viaje = $r.D; break }
    }
    if ($viaje) { break }
}
Verificar ($null -ne $viaje) "Viaje $($viaje.idViaje) programado: $($viaje.origen) -> $($viaje.destino) $($viaje.fechaSalida)"
if (-not $viaje) { Pop-Location; exit 1 }

$doc = Get-Random -Minimum 1000000 -Maximum 9999999
function Reservar([string]$token, [int[]]$asientos, [string]$email) {
    $script:doc++
    $r = Api POST "$Gateway/api/reservas" $token @{
        idViaje = $viaje.idViaje
        cliente = @{ documento = "C$($script:doc)"; nombres = 'Cliente'; apellidos = 'Correo'; email = $email }
        asientos = @($asientos | ForEach-Object { @{ numero = $_; pasajero = @{ documento = "CP$($script:doc)-$_"; nombres = 'Pasajero'; apellidos = "N$_" } } })
    }
    if ($r.S -ne 201) { throw "No se pudo reservar $($asientos -join ','): $($r.S) $($r.T)" }
    $r.D
}
function EsperarEstado([int]$idReserva, [string]$tipo, [string]$estado, [int]$segundos = 60) {
    Esperar { $x = Notificaciones $idReserva $tipo | Where-Object { $_.estado -eq $estado }; if ($x) { $x } } $segundos
}

# ------------------------------------------------------------------ boletos emitidos
Titulo "Venta en ventanilla con correo $Buzon1"
$rv = Reservar $ven @(1, 2) $Buzon1
$cv = Api POST "$Gateway/api/reservas/$($rv.idReserva)/confirmar" $ven $null
$venta = $cv.D
$codigo = $venta.boletos[0].codigo
Verificar ($cv.S -eq 200) "Venta $($venta.idVenta): $(($venta.boletos | ForEach-Object codigo) -join ', ')"
$nEmi = EsperarEstado $rv.idReserva 'venta.boletos-emitidos' 'ENVIADO'
Verificar ($null -ne $nEmi -and $nEmi.destinatario -eq $Buzon1) "Notificación $($nEmi.idNotificacion) ENVIADO a $($nEmi.destinatario): ""$($nEmi.asunto)"""
$llego = Esperar { if ((CorreosCon $Buzon1 $codigo) -ge 1) { $true } } 30
Verificar ([bool]$llego) "El correo está en la bandeja de $Buzon1 (contiene $codigo): ""$(AsuntoDe $Buzon1 $codigo)"""
$det = (Api GET "$Gateway/api/notificaciones/$($nEmi.idNotificacion)" $adm).D
Verificar ($det.cuerpoHtml -like "*$codigo*" -and $det.messageId -eq "$($nEmi.idEvento)@correotecnoweb.com") "Detalle: cuerpo con los boletos y Message-ID $($det.messageId)"

# ------------------------------------------------------------------ idempotencia
Titulo 'El mismo evento dos veces más: ni otra notificación ni otro correo'
$sql = "select contenido from db_cosmos_ventas.mensaje_saliente where id_evento='$($nEmi.idEvento)'"
# La consulta va por la entrada estándar y la clave sale de la variable del contenedor (nunca se ve aquí).
$original = ($sql | Compose exec -T mariadb sh -c 'MYSQL_PWD=$MARIADB_ROOT_PASSWORD exec mariadb -uroot -N -r') -join "`n"
Verificar ($original -like "*$($nEmi.idEvento)*") "Evento original $($nEmi.idEvento) leído del outbox de Ventas"
foreach ($i in 1..2) {
    $cuerpo = @{ properties = @{ message_id = $nEmi.idEvento; type = 'venta.boletos-emitidos'; content_type = 'application/json'; delivery_mode = 2 }
        routing_key = 'notificaciones.eventos'; payload = $original; payload_encoding = 'string' } | ConvertTo-Json -Depth 5
    $pub = Invoke-RestMethod -Method Post -Uri "$RabbitPanel/api/exchanges/%2F/amq.default/publish" -Headers $mqAuth `
        -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($cuerpo))
    Verificar ($pub.routed) "Reenvío $i publicado en notificaciones.eventos"
}
$vacia = Esperar { $q = Mq 'queues/%2F/notificaciones.eventos'; if ($q.messages -eq 0 -and $q.messages_unacknowledged -eq 0) { $q } } 30
Start-Sleep 3   # margen para un envío que (no) debería ocurrir
Verificar ($null -ne $vacia) 'Los dos reenvíos se consumieron'
Verificar (@(Notificaciones $rv.idReserva 'venta.boletos-emitidos').Count -eq 1) 'Sigue habiendo una sola notificación de esa venta'
Verificar ((CorreosCon $Buzon1 $codigo) -eq 1) "Sigue habiendo un solo correo con $codigo en el buzón"

# ------------------------------------------------------------------ anulación
Titulo 'Anulación de un boleto'
$b = $venta.boletos[0]
$an = Api POST "$Gateway/api/ventas/$($venta.idVenta)/anular" $adm @{ idBoletos = @($b.idBoleto); motivo = 'Prueba de extremo a extremo del correo' }
Verificar ($an.S -eq 200) "ADMIN anula $($b.codigo)"
$nAnu = EsperarEstado $rv.idReserva 'venta.boletos-anulados' 'ENVIADO'
Verificar ($null -ne $nAnu -and $nAnu.destinatario -eq $Buzon1) "Notificación de anulación ENVIADO: ""$($nAnu.asunto)"""
Verificar ([bool](Esperar { if ((CorreosCon $Buzon1 $codigo) -ge 2) { $true } } 30)) "El correo de anulación llegó (ya hay 2 correos con $codigo)"

# ------------------------------------------------------------------ compra en línea
Titulo "Compra en línea pagada con QR para $Buzon2"
$rq = Reservar $pas @(3) $Buzon2
$pago = Api POST "$Gateway/api/pagos" $pas @{ idReserva = $rq.idReserva }
if ($pago.S -eq 201 -and $pago.D.urlPasarela -like '*pasarela*') {
    $null = Api POST "$Gateway$(([Uri]$pago.D.urlPasarela).AbsolutePath)/pagar" $null $null "monto=$($pago.D.monto)"
    $nPago = EsperarEstado $rq.idReserva 'pago.confirmado' 'ENVIADO'
    Verificar ($null -ne $nPago -and $nPago.destinatario -eq $Buzon2) "Pago acreditado: notificación ENVIADO a $($nPago.destinatario) (""$($nPago.asunto)"")"
    $nWeb = EsperarEstado $rq.idReserva 'venta.boletos-emitidos' 'ENVIADO'
    Verificar ($null -ne $nWeb) "Boletos en línea: notificación ENVIADO (""$($nWeb.asunto)"")"
    Verificar ([bool](Esperar { if ((CorreosDelEvento $Buzon2 $nPago.idEvento) -eq 1) { $true } } 30)) "El correo del pago está en la bandeja de $Buzon2"
} else {
    Write-Host "  (Se omite: la pasarela no es la SIMULADA o no se pudo crear el cobro: $($pago.S))" -ForegroundColor Yellow
}

# ------------------------------------------------------------------ falla del servidor de correo
Titulo 'El servidor de correo se cae: la notificación espera y se reintenta'
Compose stop mailserver | Out-Null
try {
    $rf = Reservar $ven @(4) $Buzon1
    $vf = (Api POST "$Gateway/api/reservas/$($rf.idReserva)/confirmar" $ven $null).D
    $codF = $vf.boletos[0].codigo
    $pend = Esperar { $x = Notificaciones $rf.idReserva 'venta.boletos-emitidos' | Where-Object { $_.estado -eq 'PENDIENTE' -and $_.intentos -ge 1 }; if ($x) { $x } } 60
    Verificar ($null -ne $pend) "Con el servidor caído: PENDIENTE, $($pend.intentos) intento(s), próximo $($pend.proximoIntento)"
    Verificar ([bool]$pend.ultimoError) "Último error registrado: $($pend.ultimoError)"
} finally {
    Compose start mailserver | Out-Null
}
$enviada = EsperarEstado $rf.idReserva 'venta.boletos-emitidos' 'ENVIADO' 300
Verificar ($null -ne $enviada) "Al volver el servidor se envió sola tras $($enviada.intentos) intento(s)"
Verificar ([bool](Esperar { if ((CorreosCon $Buzon1 $codF) -eq 1) { $true } } 60)) "El correo con $codF llegó una sola vez"

# ------------------------------------------------------------------ cola
Titulo 'Cola de Notificaciones en RabbitMQ'
$q = Mq 'queues/%2F/notificaciones.eventos'
$dlq = Mq 'queues/%2F/notificaciones.eventos.dlq'
Verificar ($q.consumers -ge 1 -and $q.messages -eq 0) "notificaciones.eventos: $($q.consumers) consumidor(es), $($q.messages) mensaje(s) pendientes"
Verificar ($dlq.messages -eq 0) "notificaciones.eventos.dlq: $($dlq.messages) mensaje(s) muertos"
$enlaces = @(Mq 'exchanges/%2F/cosmos.eventos/bindings/source' | Where-Object { $_.destination -eq 'notificaciones.eventos' } | ForEach-Object routing_key)
Verificar (@('venta.boletos-emitidos', 'venta.boletos-anulados', 'pago.confirmado' | Where-Object { $enlaces -notcontains $_ }).Count -eq 0) "Enlaces: $($enlaces -join ', ')"

# ------------------------------------------------------------------ resultado
Pop-Location
Write-Host ''
if ($script:fallas -eq 0) { Write-Host "Correo: $($script:n) verificaciones correctas." -ForegroundColor Green; exit 0 }
Write-Host "Correo: $($script:fallas) de $($script:n) verificaciones fallaron." -ForegroundColor Red
exit 1
