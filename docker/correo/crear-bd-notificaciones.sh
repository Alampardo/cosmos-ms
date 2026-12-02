#!/bin/bash
# Contenedor notificaciones-bd (perfil "correo"): prepara la base de Cosmos.Notificaciones y su usuario.
# A diferencia de docker/mariadb/ (que solo corre con el volumen vacío), este se ejecuta en CADA arranque
# del perfil, así también funciona sobre un volumen de MariaDB que ya existía. Todo es idempotente.
#
#  1. db/db_cosmos_notificaciones.sql   (CREATE ... IF NOT EXISTS)
#  2. db/migraciones/2026-12-02_notificaciones.sql   (email del comprador en Pagos, permiso NOTIFICACIONES_VER)
#  3. usuario cosmos_notificaciones con DML solo sobre su base, como los demás servicios
set -eo pipefail

if [ -z "${DB_CLAVE_NOTIFICACIONES}" ]; then
  echo "cosmos: falta DB_CLAVE_NOTIFICACIONES en .env (contraseña del usuario cosmos_notificaciones)" >&2
  exit 1
fi

sql() { mariadb -h mariadb -uroot -p"${MARIADB_ROOT_PASSWORD}" --default-character-set=utf8mb4 "$@"; }

echo "cosmos: db_cosmos_notificaciones"
sql < /cosmos/db/db_cosmos_notificaciones.sql
echo "cosmos: migración 2026-12-02_notificaciones"
sql < /cosmos/db/migraciones/2026-12-02_notificaciones.sql

echo "cosmos: usuario cosmos_notificaciones -> db_cosmos_notificaciones"
sql <<SQL
CREATE USER IF NOT EXISTS 'cosmos_notificaciones'@'%' IDENTIFIED BY '${DB_CLAVE_NOTIFICACIONES}';
ALTER USER 'cosmos_notificaciones'@'%' IDENTIFIED BY '${DB_CLAVE_NOTIFICACIONES}';
GRANT SELECT, INSERT, UPDATE, DELETE ON \`db_cosmos_notificaciones\`.* TO 'cosmos_notificaciones'@'%';
FLUSH PRIVILEGES;
SQL
echo "cosmos: base de notificaciones lista"
