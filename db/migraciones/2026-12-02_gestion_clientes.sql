-- =====================================================================
--  Flota Cosmos - Gestión de clientes (2026-12-02): permiso CLIENTES_GESTIONAR en Seguridad
--  y fecha de nacimiento del cliente en Ventas
--
--  Para bases YA CREADAS (XAMPP o el volumen de Docker). Una base nueva ya
--  lo trae desde db/db_cosmos_seguridad.sql y db/db_cosmos_ventas.sql. Se puede ejecutar más de una
--  vez: no duplica filas.
--
--  Agrega el permiso, lo suma a los roles ADMIN y VENDEDOR y se lo concede
--  a los usuarios que ya tienen esos roles (igual que hace Seguridad al
--  agregar un permiso a un rol desde la pantalla de Roles). Los usuarios
--  deben volver a iniciar sesión para que el permiso llegue en su token.
--
--    Docker:  Get-Content db\migraciones\2026-12-02_gestion_clientes.sql | docker compose exec -T mariadb sh -c 'mariadb -uroot -p"$MARIADB_ROOT_PASSWORD" --default-character-set=utf8mb4'
--    XAMPP:   Get-Content db\migraciones\2026-12-02_gestion_clientes.sql | mysql -uroot --default-character-set=utf8mb4
-- =====================================================================

USE db_cosmos_seguridad;

INSERT IGNORE INTO permiso (codigo, nombre, descripcion) VALUES
  ('CLIENTES_GESTIONAR', 'Gestionar clientes', 'Buscar, registrar y corregir clientes y eliminar los que no compraron');

INSERT IGNORE INTO rol_permiso (id_rol, id_permiso)
SELECT r.id_rol, p.id_permiso
FROM rol r JOIN permiso p ON p.codigo = 'CLIENTES_GESTIONAR'
WHERE r.nombre IN ('ADMIN', 'VENDEDOR');

-- Un usuario tiene un rol si tiene alguna fila de rol_permiso_usuario de ese rol.
INSERT IGNORE INTO rol_permiso_usuario (id_usuario, id_rol_permiso, concedido, fecha_asignacion)
SELECT DISTINCT rpu.id_usuario, nuevo.id_rol_permiso, 1, NOW()
FROM rol_permiso nuevo
JOIN permiso p        ON p.id_permiso = nuevo.id_permiso AND p.codigo = 'CLIENTES_GESTIONAR'
JOIN rol_permiso rp   ON rp.id_rol = nuevo.id_rol
JOIN rol_permiso_usuario rpu ON rpu.id_rol_permiso = rp.id_rol_permiso;

-- Ventas: fecha de nacimiento del cliente (opcional). La edad no se guarda: se calcula al consultar.
USE db_cosmos_ventas;
ALTER TABLE cliente ADD COLUMN IF NOT EXISTS fecha_nacimiento DATE NULL AFTER email;
