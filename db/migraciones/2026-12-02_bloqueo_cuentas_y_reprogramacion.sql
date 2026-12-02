-- =====================================================================
--  Migración del 2 de diciembre de 2026 para bases YA CREADAS.
--  Las instalaciones nuevas no la necesitan: db/db_cosmos_seguridad.sql y db/db_cosmos_ventas.sql ya
--  traen estos cambios. Se puede ejecutar más de una vez.
--
--  Con Docker (como root, que es quien puede cambiar el esquema):
--    Get-Content db\migraciones\2026-12-02_bloqueo_cuentas_y_reprogramacion.sql |
--      docker compose exec -T mariadb mariadb -uroot -p"<MARIADB_ROOT_PASSWORD>"
--  Con XAMPP:
--    C:\xampp\mysql\bin\mysql.exe -uroot < db\migraciones\2026-12-02_bloqueo_cuentas_y_reprogramacion.sql
-- =====================================================================

-- HU08: bloqueo de la cuenta tras intentos fallidos de inicio de sesión.
USE db_cosmos_seguridad;
ALTER TABLE usuario
    ADD COLUMN IF NOT EXISTS intentos_fallidos INT NOT NULL DEFAULT 0 AFTER ultimo_acceso,
    ADD COLUMN IF NOT EXISTS bloqueado_hasta DATETIME NULL AFTER intentos_fallidos;

-- HU32: reprogramación de boletos.
USE db_cosmos_ventas;
ALTER TABLE boleto
    ADD COLUMN IF NOT EXISTS fecha_reprogramacion  DATETIME     NULL AFTER motivo_anulacion,
    ADD COLUMN IF NOT EXISTS id_usuario_reprogramo INT          NULL AFTER fecha_reprogramacion,
    ADD COLUMN IF NOT EXISTS motivo_reprogramacion VARCHAR(200) NULL AFTER id_usuario_reprogramo,
    ADD COLUMN IF NOT EXISTS id_boleto_origen      INT          NULL AFTER motivo_reprogramacion;

ALTER TABLE boleto MODIFY COLUMN estado VARCHAR(12) NOT NULL DEFAULT 'VIGENTE';

ALTER TABLE boleto DROP CONSTRAINT IF EXISTS ck_boleto_estado;
ALTER TABLE boleto ADD CONSTRAINT ck_boleto_estado CHECK (estado IN ('VIGENTE', 'ANULADO', 'REPROGRAMADO'));

-- Primero la FK (usa el índice único) y después el índice; luego se vuelven a crear en el orden inverso.
ALTER TABLE boleto DROP FOREIGN KEY IF EXISTS fk_boleto_origen;
ALTER TABLE boleto DROP INDEX IF EXISTS uq_boleto_origen;
ALTER TABLE boleto ADD CONSTRAINT uq_boleto_origen UNIQUE (id_boleto_origen);
ALTER TABLE boleto ADD CONSTRAINT fk_boleto_origen FOREIGN KEY (id_boleto_origen) REFERENCES boleto(id_boleto);
