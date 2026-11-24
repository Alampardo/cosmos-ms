#!/bin/bash
# Se ejecuta UNA sola vez: la primera vez que arranca el contenedor con el volumen de datos vacío
# (/docker-entrypoint-initdb.d). Crea las cuatro bases con los mismos scripts de db/ que se usan en
# desarrollo con XAMPP.
#
# --default-character-set=utf8mb4: el cliente de MariaDB usa latin1 por defecto y los datos iniciales
# tienen tildes ("Potosí"); sin esto quedarían mal codificados.
set -eo pipefail  # igual que el entrypoint de la imagen: este archivo puede ejecutarse o "sourcearse"

for base in seguridad catalogo ventas pagos; do
  echo "cosmos: creando db_cosmos_${base}"
  mariadb --protocol=socket -uroot -p"${MARIADB_ROOT_PASSWORD}" --default-character-set=utf8mb4 \
    < "/cosmos/db/db_cosmos_${base}.sql"
done
