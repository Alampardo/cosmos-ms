; Zona directa de correotecnoweb.com. Al cambiar un registro, sumar 1 al número de serie.
$TTL 3600
@               IN  SOA   ns1.correotecnoweb.com. admin.correotecnoweb.com. (
                          2026120201 ; serie (AAAAMMDDnn)
                          3600       ; refresh
                          900        ; retry
                          604800     ; expire
                          300 )      ; TTL negativo

                IN  NS    ns1.correotecnoweb.com.
; El correo de @correotecnoweb.com lo recibe mail.correotecnoweb.com.
                IN  MX    10 mail.correotecnoweb.com.
; Solo mail puede enviar correo del dominio.
                IN  TXT   "v=spf1 mx -all"

ns1             IN  A     172.31.53.10
mail            IN  A     172.31.53.20
webmail         IN  A     172.31.53.30
notificaciones  IN  A     172.31.53.40
gateway         IN  A     172.31.53.50
frontend        IN  A     172.31.53.60

; Alias
smtp            IN  CNAME mail
imap            IN  CNAME mail
api             IN  CNAME gateway
www             IN  CNAME frontend
