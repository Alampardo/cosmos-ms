-- =====================================================================
--  Flota Cosmos - Microservicio de Pagos
--  Base de datos: db_cosmos_pagos
--  Motor: MySQL 8 / MariaDB 10.4+ (XAMPP)
--
--  La reserva vive en Ventas: aquí solo se guarda su id (sin FK). El monto
--  de cada pago se copia de Ventas al pedir el cobro; nunca lo manda el
--  cliente.
--
--  Pagos y Ventas no comparten transacción: se coordinan con el patrón
--  SAGA por coreografía (eventos en RabbitMQ, exchange cosmos.eventos).
-- =====================================================================

DROP DATABASE IF EXISTS db_cosmos_pagos;
CREATE DATABASE db_cosmos_pagos
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE db_cosmos_pagos;

-- ---------------------------------------------------------------------
-- pago: un cobro pedido a la pasarela para una reserva de Ventas
--   PENDIENTE  -> esperando que el cliente pague el QR
--   CONFIRMADO -> la pasarela confirmó el importe (se publicó pago.confirmado)
--   RECHAZADO  -> la pasarela lo rechazó, o pagó un monto distinto (pago.rechazado)
--   VENCIDO    -> la reserva expiró sin pago (puede acreditarse tarde: compensación)
--   DEVUELTO   -> se registraron devoluciones por el total acreditado
--   ERROR      -> no se pudo generar el cobro en la pasarela (se puede reintentar)
-- ---------------------------------------------------------------------
CREATE TABLE pago (
    id_pago             INT AUTO_INCREMENT PRIMARY KEY,
    id_reserva          INT            NOT NULL,       -- Ventas, sin FK
    id_usuario          INT            NOT NULL,       -- Seguridad, sin FK
    username            VARCHAR(50)    NOT NULL,
    monto               DECIMAL(10,2)  NOT NULL,       -- consultado a Ventas
    moneda              CHAR(3)        NOT NULL DEFAULT 'BOB',
    pasarela            VARCHAR(20)    NOT NULL,       -- SIMULADA | LIBELULA
    identificador       VARCHAR(40)    NOT NULL,       -- referencia única que enviamos a la pasarela
    id_transaccion      VARCHAR(100)   NULL,           -- id que devuelve la pasarela
    codigo_recaudacion  VARCHAR(100)   NULL,
    url_pasarela        VARCHAR(500)   NULL,
    qr                  TEXT           NULL,           -- URL de la imagen, o data:image/png;base64
    estado              VARCHAR(12)    NOT NULL DEFAULT 'PENDIENTE',
    motivo              VARCHAR(300)   NULL,
    monto_acreditado    DECIMAL(10,2)  NULL,           -- lo que la pasarela dice que se pagó
    fecha_creacion      DATETIME       NOT NULL,
    fecha_expiracion    DATETIME       NOT NULL,       -- = expiración de la reserva
    fecha_acreditacion  DATETIME       NULL,
    email_cliente       VARCHAR(150)   NULL,           -- contacto del comprador (aviso de pago acreditado)
    nombre_cliente      VARCHAR(201)   NULL,
    -- Una reserva tiene a lo sumo un pago vivo (pendiente o confirmado). Dos pedidos de cobro
    -- simultáneos de la misma reserva chocan aquí. Columna generada: NULL no participa del UNIQUE.
    reserva_activa      INT AS (IF(estado IN ('PENDIENTE', 'CONFIRMADO'), id_reserva, NULL)) STORED,
    CONSTRAINT uq_pago_identificador UNIQUE (identificador),
    CONSTRAINT uq_pago_reserva_activa UNIQUE (reserva_activa),
    CONSTRAINT ck_pago_estado CHECK (estado IN ('PENDIENTE','CONFIRMADO','RECHAZADO','VENCIDO','DEVUELTO','ERROR')),
    CONSTRAINT ck_pago_monto CHECK (monto > 0),
    INDEX ix_pago_reserva (id_reserva),
    INDEX ix_pago_usuario (id_usuario, fecha_creacion)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- devolucion: dinero a reintegrar al cliente (transacción compensatoria)
--   motivo VENTA_FALLIDA     -> el pago llegó cuando Ventas ya no podía emitir (venta.fallida)
--   motivo BOLETOS_ANULADOS  -> se anularon boletos pagados (venta.boletos-anulados)
--   motivo MONTO_INCORRECTO  -> la pasarela acreditó un importe distinto al cobrado
--   clave: idempotencia. El mismo evento recibido dos veces no registra dos devoluciones.
-- ---------------------------------------------------------------------
CREATE TABLE devolucion (
    id_devolucion       INT AUTO_INCREMENT PRIMARY KEY,
    id_pago             INT            NOT NULL,
    monto               DECIMAL(10,2)  NOT NULL,
    motivo              VARCHAR(20)    NOT NULL,
    detalle             VARCHAR(500)   NULL,
    clave               VARCHAR(120)   NOT NULL,
    id_evento           VARCHAR(36)      NULL,           -- evento que la originó
    estado              VARCHAR(10)    NOT NULL DEFAULT 'PENDIENTE',  -- PENDIENTE | PROCESADA
    fecha_registro      DATETIME       NOT NULL,
    fecha_proceso       DATETIME       NULL,
    id_usuario_proceso  INT            NULL,
    CONSTRAINT uq_devolucion_clave UNIQUE (clave),
    CONSTRAINT ck_devolucion_monto CHECK (monto > 0),
    CONSTRAINT ck_devolucion_motivo CHECK (motivo IN ('VENTA_FALLIDA','BOLETOS_ANULADOS','MONTO_INCORRECTO')),
    CONSTRAINT ck_devolucion_estado CHECK (estado IN ('PENDIENTE','PROCESADA')),
    CONSTRAINT fk_devolucion_pago FOREIGN KEY (id_pago) REFERENCES pago(id_pago)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- pasarela_simulada_transaccion: estado propio de la PASARELA SIMULADA.
-- Representa lo que guardaría una pasarela externa (Libélula) de su lado:
-- Pagos nunca lo lee directamente, solo a través de IPasarelaPago.
-- Con la pasarela real esta tabla no se usa.
-- ---------------------------------------------------------------------
CREATE TABLE pasarela_simulada_transaccion (
    id_transaccion    VARCHAR(40)    PRIMARY KEY,
    identificador     VARCHAR(40)    NOT NULL,
    descripcion       VARCHAR(300)   NOT NULL,
    monto             DECIMAL(10,2)  NOT NULL,
    moneda            CHAR(3)        NOT NULL,
    callback_url      VARCHAR(500)   NOT NULL,
    url_retorno       VARCHAR(500)   NULL,
    estado            VARCHAR(10)    NOT NULL DEFAULT 'PENDIENTE',  -- PENDIENTE | PAGADA | RECHAZADA
    monto_pagado      DECIMAL(10,2)  NULL,
    fecha_creacion    DATETIME       NOT NULL,
    fecha_resolucion  DATETIME       NULL,
    CONSTRAINT uq_pst_identificador UNIQUE (identificador),
    CONSTRAINT ck_pst_estado CHECK (estado IN ('PENDIENTE','PAGADA','RECHAZADA'))
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- mensaje_saliente: outbox de eventos (pago.confirmado, pago.rechazado).
-- Se inserta en la misma transacción que el cambio de estado del pago.
-- ---------------------------------------------------------------------
CREATE TABLE mensaje_saliente (
    id_mensaje      BIGINT AUTO_INCREMENT PRIMARY KEY,
    id_evento       VARCHAR(36)     NOT NULL,
    tipo            VARCHAR(60)   NOT NULL,
    contenido       LONGTEXT      NOT NULL,
    fecha_creacion  DATETIME(6)   NOT NULL,
    fecha_envio     DATETIME(6)   NULL,
    intentos        INT           NOT NULL DEFAULT 0,
    ultimo_error    VARCHAR(500)  NULL,
    CONSTRAINT uq_mensaje_evento UNIQUE (id_evento),
    INDEX ix_mensaje_pendiente (fecha_envio, id_mensaje)
) ENGINE = InnoDB;
