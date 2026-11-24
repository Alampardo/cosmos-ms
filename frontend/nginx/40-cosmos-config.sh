#!/bin/sh
# Escribe la dirección PÚBLICA del gateway (la que usa el navegador) en config.json.
# La aplicación Angular lo lee al arrancar (src/environments/environment.ts).
set -eu

: "${COSMOS_API_URL:?Falta la variable COSMOS_API_URL (dirección pública del gateway, p. ej. http://localhost:5000)}"

printf '{\n  "apiUrl": "%s"\n}\n' "${COSMOS_API_URL%/}" > /usr/share/nginx/html/config.json
echo "cosmos: config.json -> apiUrl = ${COSMOS_API_URL%/}"
