-- =====================================================================
--  Flota Cosmos - Cosmos.Notificaciones (correos al comprador)
--
--  Base propia del servicio, como las demás. Idempotente (IF NOT EXISTS): en
--  Docker la ejecuta en cada arranque el contenedor notificaciones-bd del
--  perfil "correo", también sobre un volumen de MariaDB que ya existía.
--
--    XAMPP:  mysql -uroot --default-character-set=utf8mb4 < db/db_cosmos_notificaciones.sql
-- =====================================================================

CREATE DATABASE IF NOT EXISTS db_cosmos_notificaciones
  CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE db_cosmos_notificaciones;

-- ---------------------------------------------------------------------
-- notificacion: un correo por evento recibido. Es a la vez el registro
-- (historial con su estado) y la cola de envío: el correo se guarda
-- ANTES de enviarse, así una caída del servidor de correo no lo pierde.
--
--   PENDIENTE  todavía no se entregó (nuevo, o falló y espera reintento)
--   ENVIADO    el servidor de correo lo aceptó
--   OMITIDO    el comprador no dio correo: no hay a quién enviarlo
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS notificacion (
    id_notificacion      INT AUTO_INCREMENT PRIMARY KEY,
    -- Idempotencia: IdEvento del sobre. Un evento repetido (RabbitMQ entrega
    -- "al menos una vez") choca aquí y no genera un segundo correo.
    id_evento            VARCHAR(64)    NOT NULL,
    tipo_evento          VARCHAR(40)    NOT NULL,    -- venta.boletos-emitidos, ...
    id_reserva           INT            NULL,         -- Ventas, sin FK
    referencia           VARCHAR(60)    NULL,         -- "Venta 12", "Pago 25"
    destinatario         VARCHAR(150)   NULL,
    nombre_destinatario  VARCHAR(201)   NULL,
    asunto               VARCHAR(200)   NOT NULL,
    cuerpo_html          MEDIUMTEXT     NOT NULL,
    cuerpo_texto         TEXT           NOT NULL,
    estado               VARCHAR(10)    NOT NULL DEFAULT 'PENDIENTE',
    intentos             INT            NOT NULL DEFAULT 0,
    proximo_intento      DATETIME       NULL,         -- espera creciente entre reintentos
    ultimo_error         VARCHAR(500)   NULL,
    fecha_registro       DATETIME       NOT NULL,
    fecha_envio          DATETIME       NULL,
    message_id           VARCHAR(200)   NULL,
    CONSTRAINT uq_notificacion_evento UNIQUE (id_evento),
    CONSTRAINT ck_notificacion_estado CHECK (estado IN ('PENDIENTE','ENVIADO','OMITIDO')),
    INDEX ix_notificacion_envio (estado, proximo_intento),
    INDEX ix_notificacion_reserva (id_reserva),
    INDEX ix_notificacion_fecha (fecha_registro)
) ENGINE = InnoDB;
