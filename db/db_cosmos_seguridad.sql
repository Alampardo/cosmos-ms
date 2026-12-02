-- =====================================================================
--  Flota Cosmos - Microservicio de Seguridad
--  Base de datos: db_cosmos_seguridad
--  Motor: MySQL 8 / MariaDB 10.4+ (XAMPP)
--
--  Modelo de autorización:
--    usuario ──< rol_permiso_usuario >── rol_permiso >── rol
--                                                  └── permiso
--  Un usuario "tiene un rol" cuando posee filas en rol_permiso_usuario
--  que apuntan a los rol_permiso de ese rol. Sus permisos efectivos son
--  solo las filas con concedido = 1 (de roles activos).
--
--  NOTA: el usuario administrador NO se inserta aquí, porque su
--  contraseña debe guardarse como hash BCrypt. El servicio lo crea al
--  arrancar si no existe ningún usuario (ver Data/DbSeeder.cs).
-- =====================================================================

DROP DATABASE IF EXISTS db_cosmos_seguridad;
CREATE DATABASE db_cosmos_seguridad
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE db_cosmos_seguridad;

-- ---------------------------------------------------------------------
-- usuario
-- ---------------------------------------------------------------------
CREATE TABLE usuario (
    id_usuario       INT AUTO_INCREMENT PRIMARY KEY,
    nombre           VARCHAR(100)  NOT NULL,
    apellido         VARCHAR(100)  NOT NULL,
    ci               VARCHAR(20)   NULL,
    sucursal         VARCHAR(80)   NULL,          -- oficina donde vende (Reportes); NULL = sin sucursal
    email            VARCHAR(150)  NOT NULL,
    username         VARCHAR(50)   NOT NULL,
    password_hash    VARCHAR(100)  NOT NULL,          -- hash BCrypt (60 chars)
    activo           TINYINT(1)    NOT NULL DEFAULT 1,
    fecha_creacion   DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ultimo_acceso    DATETIME      NULL,
    -- Bloqueo por intentos fallidos (HU08): tras N fallos seguidos la cuenta queda bloqueada hasta bloqueado_hasta.
    intentos_fallidos INT          NOT NULL DEFAULT 0,
    bloqueado_hasta  DATETIME      NULL,
    CONSTRAINT uq_usuario_email    UNIQUE (email),
    CONSTRAINT uq_usuario_username UNIQUE (username),
    CONSTRAINT uq_usuario_ci       UNIQUE (ci)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- rol
-- ---------------------------------------------------------------------
CREATE TABLE rol (
    id_rol        INT AUTO_INCREMENT PRIMARY KEY,
    nombre        VARCHAR(50)   NOT NULL,
    descripcion   VARCHAR(255)  NULL,
    activo        TINYINT(1)    NOT NULL DEFAULT 1,
    CONSTRAINT uq_rol_nombre UNIQUE (nombre)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- permiso
-- ---------------------------------------------------------------------
CREATE TABLE permiso (
    id_permiso    INT AUTO_INCREMENT PRIMARY KEY,
    codigo        VARCHAR(80)   NOT NULL,             -- ej. VENTAS_CREAR
    nombre        VARCHAR(100)  NOT NULL,
    descripcion   VARCHAR(255)  NULL,
    CONSTRAINT uq_permiso_codigo UNIQUE (codigo)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- rol_permiso: qué permisos componen cada rol
-- ---------------------------------------------------------------------
CREATE TABLE rol_permiso (
    id_rol_permiso  INT AUTO_INCREMENT PRIMARY KEY,
    id_rol          INT NOT NULL,
    id_permiso      INT NOT NULL,
    CONSTRAINT uq_rol_permiso UNIQUE (id_rol, id_permiso),
    CONSTRAINT fk_rp_rol     FOREIGN KEY (id_rol)     REFERENCES rol(id_rol)         ON DELETE CASCADE,
    CONSTRAINT fk_rp_permiso FOREIGN KEY (id_permiso) REFERENCES permiso(id_permiso) ON DELETE CASCADE
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- rol_permiso_usuario: estado de cada (rol, permiso) para cada usuario
--   Al asignar un rol se crea una fila por cada permiso del rol con
--   concedido = 1. Un permiso puede revocarse a un usuario concreto
--   (concedido = 0) sin tocar el rol ni a los demás usuarios.
--   La fila no se borra al revocar: así el usuario conserva el rol
--   aunque se le revoquen todos sus permisos.
-- ---------------------------------------------------------------------
CREATE TABLE rol_permiso_usuario (
    id_rol_permiso_usuario  INT AUTO_INCREMENT PRIMARY KEY,
    id_usuario              INT        NOT NULL,
    id_rol_permiso          INT        NOT NULL,
    concedido               TINYINT(1) NOT NULL DEFAULT 1,
    fecha_asignacion        DATETIME   NOT NULL DEFAULT CURRENT_TIMESTAMP,
    fecha_revocacion        DATETIME   NULL,
    CONSTRAINT uq_rpu UNIQUE (id_usuario, id_rol_permiso),
    CONSTRAINT fk_rpu_usuario     FOREIGN KEY (id_usuario)     REFERENCES usuario(id_usuario)         ON DELETE CASCADE,
    CONSTRAINT fk_rpu_rol_permiso FOREIGN KEY (id_rol_permiso) REFERENCES rol_permiso(id_rol_permiso) ON DELETE CASCADE
) ENGINE = InnoDB;

-- =====================================================================
--  Datos iniciales
-- =====================================================================
-- Un rol por cada actor del sistema
INSERT INTO rol (nombre, descripcion) VALUES
  ('ADMIN',       'Administrador: gestiona seguridad, catálogo y reportes'),
  ('VENDEDOR',    'Encargado de Venta: vende boletos en la terminal'),
  ('DESPACHADOR', 'Encargado de Despachar: manifiesto de pasajeros y verificación de abordaje'),
  ('PASAJERO',    'Pasajero: compra boletos en línea');

INSERT INTO permiso (codigo, nombre, descripcion) VALUES
  ('SEGURIDAD_GESTIONAR', 'Gestionar seguridad',  'CRUD de usuarios, roles y permisos'),
  ('CATALOGO_VER',        'Ver catálogo',         'Consultar rutas, buses y horarios'),
  ('CATALOGO_GESTIONAR',  'Gestionar catálogo',   'CRUD de rutas, buses y horarios'),
  ('VIAJES_PROGRAMAR',    'Programar viajes',     'Programar salidas (horario + bus + fecha) en Ventas'),
  ('VENTAS_CREAR',        'Vender boletos',       'Reservar asientos y registrar la venta de boletos'),
  ('VENTAS_VER',          'Ver ventas',           'Consultar ventas y reservas de cualquier usuario'),
  ('VENTAS_ANULAR',       'Anular ventas',        'Anular boletos vendidos y cancelar reservas de otros usuarios'),
  ('VENTAS_EFECTIVO',     'Venta en ventanilla',  'Cobrar en efectivo y confirmar la venta sin pasar por Pagos'),
  ('CLIENTES_GESTIONAR',  'Gestionar clientes',   'Buscar, registrar y corregir clientes y eliminar los que no compraron'),
  ('PAGOS_REGISTRAR',     'Registrar pagos',      'Pedir el cobro (QR) de una reserva propia y consultar sus pagos'),
  ('PAGOS_GESTIONAR',     'Gestionar pagos',      'Ver los pagos de cualquier usuario y procesar devoluciones'),
  ('MANIFIESTO_VER',      'Ver manifiesto',       'Consultar e imprimir el manifiesto de pasajeros de una salida'),
  ('ABORDAJE_VERIFICAR',  'Verificar abordaje',   'Validar boletos y marcar a los pasajeros como abordados'),
  ('REPORTES_VER',        'Ver reportes',         'Consultar reportes y estadísticas'),
  ('NOTIFICACIONES_VER',  'Ver notificaciones',   'Historial de correos enviados a los compradores');

-- ADMIN: todos los permisos
INSERT INTO rol_permiso (id_rol, id_permiso)
SELECT r.id_rol, p.id_permiso FROM rol r CROSS JOIN permiso p WHERE r.nombre = 'ADMIN';

-- VENDEDOR
INSERT INTO rol_permiso (id_rol, id_permiso)
SELECT r.id_rol, p.id_permiso FROM rol r JOIN permiso p
  ON p.codigo IN ('CATALOGO_VER','VENTAS_CREAR','VENTAS_VER','VENTAS_EFECTIVO','CLIENTES_GESTIONAR','PAGOS_REGISTRAR')
WHERE r.nombre = 'VENDEDOR';

-- DESPACHADOR
INSERT INTO rol_permiso (id_rol, id_permiso)
SELECT r.id_rol, p.id_permiso FROM rol r JOIN permiso p
  ON p.codigo IN ('CATALOGO_VER','MANIFIESTO_VER','ABORDAJE_VERIFICAR')
WHERE r.nombre = 'DESPACHADOR';

-- PASAJERO
INSERT INTO rol_permiso (id_rol, id_permiso)
SELECT r.id_rol, p.id_permiso FROM rol r JOIN permiso p
  ON p.codigo IN ('CATALOGO_VER','VENTAS_CREAR','PAGOS_REGISTRAR')
WHERE r.nombre = 'PASAJERO';
