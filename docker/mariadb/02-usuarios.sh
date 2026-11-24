#!/bin/bash
# Un usuario por microservicio, con permisos SOLO sobre su base: un solo contenedor de MariaDB, pero
# Ventas no puede leer ni escribir la base de Pagos (ni al revés). Es la separación "una base por
# servicio" a nivel de credenciales.
#
# Solo DML (SELECT, INSERT, UPDATE, DELETE): el esquema lo crean los scripts de db/ como root; los
# servicios no lo modifican. UPDATE también habilita SELECT ... FOR UPDATE (control de concurrencia).
# Las contraseñas vienen de variables de entorno (archivo .env), no de este archivo.
set -eo pipefail  # igual que el entrypoint de la imagen: este archivo puede ejecutarse o "sourcearse"

crear() {
  local usuario="$1" clave="$2" base="$3"
  echo "cosmos: usuario ${usuario} -> ${base}"
  mariadb --protocol=socket -uroot -p"${MARIADB_ROOT_PASSWORD}" <<SQL
CREATE USER IF NOT EXISTS '${usuario}'@'%' IDENTIFIED BY '${clave}';
GRANT SELECT, INSERT, UPDATE, DELETE ON \`${base}\`.* TO '${usuario}'@'%';
SQL
}

crear cosmos_seguridad "${DB_CLAVE_SEGURIDAD}" db_cosmos_seguridad
crear cosmos_catalogo  "${DB_CLAVE_CATALOGO}"  db_cosmos_catalogo
crear cosmos_ventas    "${DB_CLAVE_VENTAS}"    db_cosmos_ventas
crear cosmos_pagos     "${DB_CLAVE_PAGOS}"     db_cosmos_pagos

mariadb --protocol=socket -uroot -p"${MARIADB_ROOT_PASSWORD}" -e "FLUSH PRIVILEGES;"
