-- =====================================================================
--  Flota Cosmos - Notificaciones por correo (2026-12-02)
--
--  Para bases YA creadas (XAMPP o el volumen de Docker). Una base nueva ya
--  trae esto desde db/. Se puede ejecutar más de una vez.
--
--  1. Pagos guarda el contacto del comprador al pedir el cobro (para el correo
--     de pago acreditado). SIN esta migración, Cosmos.Pagos no arranca sobre
--     una base vieja: ejecútela aunque no use el perfil "correo".
--  2. Seguridad: permiso NOTIFICACIONES_VER (historial de correos), para ADMIN.
--
--  La base db_cosmos_notificaciones va aparte (db/db_cosmos_notificaciones.sql).
--  Con Docker y el perfil "correo", el contenedor notificaciones-bd ejecuta los
--  dos archivos solo; a mano:
--
--    Docker:  Get-Content db\migraciones\2026-12-02_notificaciones.sql | docker compose exec -T mariadb sh -c 'mariadb -uroot -p"$MARIADB_ROOT_PASSWORD" --default-character-set=utf8mb4'
--    XAMPP:   mysql -uroot --default-character-set=utf8mb4 < db/migraciones/2026-12-02_notificaciones.sql
-- =====================================================================

ALTER TABLE db_cosmos_pagos.pago
    ADD COLUMN IF NOT EXISTS email_cliente  VARCHAR(150) NULL AFTER fecha_acreditacion,
    ADD COLUMN IF NOT EXISTS nombre_cliente VARCHAR(201) NULL AFTER email_cliente;

INSERT IGNORE INTO db_cosmos_seguridad.permiso (codigo, nombre, descripcion) VALUES
  ('NOTIFICACIONES_VER', 'Ver notificaciones', 'Historial de correos enviados a los compradores');

INSERT IGNORE INTO db_cosmos_seguridad.rol_permiso (id_rol, id_permiso)
SELECT r.id_rol, p.id_permiso
FROM db_cosmos_seguridad.rol r JOIN db_cosmos_seguridad.permiso p ON p.codigo = 'NOTIFICACIONES_VER'
WHERE r.nombre = 'ADMIN';

-- Los usuarios que ya tienen el rol ADMIN reciben el permiso nuevo (igual que hace Seguridad al
-- agregar un permiso a un rol: una fila en rol_permiso_usuario por cada usuario con ese rol).
INSERT IGNORE INTO db_cosmos_seguridad.rol_permiso_usuario (id_usuario, id_rol_permiso)
SELECT DISTINCT rpu.id_usuario, nuevo.id_rol_permiso
FROM db_cosmos_seguridad.rol_permiso_usuario rpu
JOIN db_cosmos_seguridad.rol_permiso rp    ON rp.id_rol_permiso = rpu.id_rol_permiso
JOIN db_cosmos_seguridad.rol r             ON r.id_rol = rp.id_rol AND r.nombre = 'ADMIN'
JOIN db_cosmos_seguridad.rol_permiso nuevo ON nuevo.id_rol = r.id_rol
JOIN db_cosmos_seguridad.permiso p         ON p.id_permiso = nuevo.id_permiso AND p.codigo = 'NOTIFICACIONES_VER';
