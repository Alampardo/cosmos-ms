-- =====================================================================
--  Flota Cosmos - Microservicio de Ventas
--  Base de datos: db_cosmos_ventas
--  Motor: MySQL 8 / MariaDB 10.4+ (XAMPP)
--
--  Lo que viene de Catálogo (horario, ruta, bus, tipo de servicio, tarifa)
--  se guarda como identificador SIN clave foránea, junto con una copia de
--  los datos necesarios (snapshot). Después de programado, un viaje no
--  depende de Catálogo.
--
--  Control de concurrencia (dos barreras):
--   1. En el código: transacción + SELECT ... FOR UPDATE sobre las filas de
--      viaje_asiento antes de cambiar su estado.
--   2. En el motor: índice único uq_boleto_asiento_vigente, que impide dos
--      boletos VIGENTES para el mismo asiento del mismo viaje. Como MySQL no
--      tiene índices parciales, se usa una columna generada que vale NULL
--      cuando el boleto no está vigente (los NULL no chocan en un UNIQUE).
--      Además, venta.id_reserva es UNIQUE: una reserva no genera dos ventas.
-- =====================================================================

DROP DATABASE IF EXISTS db_cosmos_ventas;
CREATE DATABASE db_cosmos_ventas
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE db_cosmos_ventas;

-- ---------------------------------------------------------------------
-- viaje: una salida concreta (horario + bus + fecha)
-- ---------------------------------------------------------------------
CREATE TABLE viaje (
    id_viaje             INT AUTO_INCREMENT PRIMARY KEY,
    -- Referencias a Catálogo (sin FK)
    id_horario           INT          NOT NULL,
    id_bus               INT          NOT NULL,
    id_ruta              INT          NOT NULL,
    id_ciudad_origen     INT          NOT NULL,
    id_ciudad_destino    INT          NOT NULL,
    id_tipo_servicio     INT          NOT NULL,
    -- Copia de los datos de Catálogo al momento de programar
    origen               VARCHAR(80)  NOT NULL,
    destino              VARCHAR(80)  NOT NULL,
    tipo_servicio        VARCHAR(30)  NOT NULL,
    bus_numero_interno   VARCHAR(10)  NOT NULL,
    bus_placa            VARCHAR(10)  NOT NULL,
    -- Datos propios del viaje
    fecha_salida         DATE         NOT NULL,
    fecha_hora_salida    DATETIME     NOT NULL,
    fecha_hora_llegada   DATETIME     NOT NULL,
    estado               VARCHAR(12)  NOT NULL DEFAULT 'PROGRAMADO',
    id_usuario_programo  INT          NOT NULL,
    fecha_creacion       DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT uq_viaje_horario_fecha UNIQUE (id_horario, fecha_salida),
    CONSTRAINT ck_viaje_estado CHECK (estado IN ('PROGRAMADO', 'EN_CURSO', 'FINALIZADO', 'CANCELADO')),
    CONSTRAINT ck_viaje_horas  CHECK (fecha_hora_llegada > fecha_hora_salida),
    INDEX ix_viaje_busqueda (id_ciudad_origen, id_ciudad_destino, fecha_salida),
    INDEX ix_viaje_bus (id_bus, fecha_hora_salida)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- cliente: quien compra / pasajero: quien viaja
-- ---------------------------------------------------------------------
CREATE TABLE cliente (
    id_cliente      INT AUTO_INCREMENT PRIMARY KEY,
    documento       VARCHAR(20)   NOT NULL,          -- CI o NIT
    nombres         VARCHAR(100)  NOT NULL,
    apellidos       VARCHAR(100)  NOT NULL,
    telefono        VARCHAR(20)   NULL,
    email           VARCHAR(150)  NULL,
    fecha_nacimiento DATE         NULL,             -- opcional; la edad se calcula al consultar
    fecha_registro  DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT uq_cliente_documento UNIQUE (documento)
) ENGINE = InnoDB;

CREATE TABLE pasajero (
    id_pasajero       INT AUTO_INCREMENT PRIMARY KEY,
    documento         VARCHAR(20)   NOT NULL,        -- CI o pasaporte
    nombres           VARCHAR(100)  NOT NULL,
    apellidos         VARCHAR(100)  NOT NULL,
    fecha_nacimiento  DATE          NULL,
    telefono          VARCHAR(20)   NULL,
    CONSTRAINT uq_pasajero_documento UNIQUE (documento)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- reserva: bloqueo temporal de asientos mientras se concreta el pago
-- ---------------------------------------------------------------------
CREATE TABLE reserva (
    id_reserva      INT AUTO_INCREMENT PRIMARY KEY,
    id_viaje        INT            NOT NULL,
    id_cliente      INT            NOT NULL,
    id_usuario      INT            NOT NULL,         -- quien reservó (Seguridad, sin FK)
    username        VARCHAR(50)    NOT NULL,
    sucursal        VARCHAR(80)    NULL,             -- del usuario que reservó (claim del JWT); NULL = en línea
    fecha_creacion  DATETIME       NOT NULL,
    expira_en       DATETIME       NOT NULL,
    total           DECIMAL(10,2)  NOT NULL,
    estado          VARCHAR(10)    NOT NULL DEFAULT 'PENDIENTE',
    CONSTRAINT ck_reserva_estado CHECK (estado IN ('PENDIENTE', 'CONFIRMADA', 'EXPIRADA', 'CANCELADA')),
    CONSTRAINT fk_reserva_viaje   FOREIGN KEY (id_viaje)   REFERENCES viaje(id_viaje),
    CONSTRAINT fk_reserva_cliente FOREIGN KEY (id_cliente) REFERENCES cliente(id_cliente),
    INDEX ix_reserva_vencimiento (estado, expira_en)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- viaje_asiento: copia del plano del bus + estado del asiento en el viaje
-- ---------------------------------------------------------------------
CREATE TABLE viaje_asiento (
    id_viaje_asiento  INT AUTO_INCREMENT PRIMARY KEY,
    id_viaje          INT          NOT NULL,
    numero            SMALLINT     NOT NULL,
    piso              TINYINT      NOT NULL,
    fila              TINYINT      NOT NULL,
    columna           TINYINT      NOT NULL,
    ubicacion         VARCHAR(10)  NOT NULL,         -- VENTANA | PASILLO
    estado            VARCHAR(10)  NOT NULL DEFAULT 'LIBRE',
    id_reserva        INT          NULL,             -- reserva que lo bloquea o lo vendió
    CONSTRAINT uq_viaje_asiento UNIQUE (id_viaje, numero),
    CONSTRAINT ck_viaje_asiento_estado CHECK (estado IN ('LIBRE', 'RESERVADO', 'VENDIDO')),
    CONSTRAINT ck_viaje_asiento_ubicacion CHECK (ubicacion IN ('VENTANA', 'PASILLO')),
    CONSTRAINT fk_va_viaje   FOREIGN KEY (id_viaje)   REFERENCES viaje(id_viaje) ON DELETE CASCADE,
    CONSTRAINT fk_va_reserva FOREIGN KEY (id_reserva) REFERENCES reserva(id_reserva) ON DELETE SET NULL
) ENGINE = InnoDB;

-- Detalle de la reserva: asiento, pasajero y precio cotizado
CREATE TABLE reserva_asiento (
    id_reserva_asiento  INT AUTO_INCREMENT PRIMARY KEY,
    id_reserva          INT            NOT NULL,
    id_viaje_asiento    INT            NOT NULL,
    numero_asiento      SMALLINT       NOT NULL,
    id_pasajero         INT            NOT NULL,
    precio              DECIMAL(10,2)  NOT NULL,
    id_tarifa           INT            NOT NULL,     -- Catálogo, sin FK
    CONSTRAINT uq_reserva_asiento UNIQUE (id_reserva, id_viaje_asiento),
    CONSTRAINT fk_ra_reserva  FOREIGN KEY (id_reserva)       REFERENCES reserva(id_reserva) ON DELETE CASCADE,
    CONSTRAINT fk_ra_asiento  FOREIGN KEY (id_viaje_asiento) REFERENCES viaje_asiento(id_viaje_asiento),
    CONSTRAINT fk_ra_pasajero FOREIGN KEY (id_pasajero)      REFERENCES pasajero(id_pasajero)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- venta (cabecera) y boleto (líneas)
-- ---------------------------------------------------------------------
CREATE TABLE venta (
    id_venta             INT AUTO_INCREMENT PRIMARY KEY,
    id_reserva           INT            NOT NULL,
    id_viaje             INT            NOT NULL,
    id_cliente           INT            NOT NULL,
    id_usuario_vendedor  INT            NOT NULL,    -- Seguridad, sin FK
    username_vendedor    VARCHAR(50)    NOT NULL,
    sucursal             VARCHAR(80)    NULL,        -- copiada de la reserva (reporte por sucursal)
    fecha                DATETIME       NOT NULL,
    total                DECIMAL(10,2)  NOT NULL,
    origen_confirmacion  VARCHAR(10)    NOT NULL,    -- DIRECTA | PAGOS
    id_pago              INT            NULL,        -- Pagos, sin FK. NULL en la venta directa (ventanilla)
    estado               VARCHAR(10)    NOT NULL DEFAULT 'CONFIRMADA',
    CONSTRAINT uq_venta_reserva UNIQUE (id_reserva),
    CONSTRAINT uq_venta_pago UNIQUE (id_pago),       -- un pago emite a lo sumo una venta
    CONSTRAINT ck_venta_pago CHECK ((origen_confirmacion = 'PAGOS') = (id_pago IS NOT NULL)),
    CONSTRAINT ck_venta_estado CHECK (estado IN ('CONFIRMADA', 'ANULADA')),
    CONSTRAINT ck_venta_origen CHECK (origen_confirmacion IN ('DIRECTA', 'PAGOS')),
    CONSTRAINT fk_venta_reserva FOREIGN KEY (id_reserva) REFERENCES reserva(id_reserva),
    CONSTRAINT fk_venta_viaje   FOREIGN KEY (id_viaje)   REFERENCES viaje(id_viaje),
    CONSTRAINT fk_venta_cliente FOREIGN KEY (id_cliente) REFERENCES cliente(id_cliente)
) ENGINE = InnoDB;

CREATE TABLE boleto (
    id_boleto         INT AUTO_INCREMENT PRIMARY KEY,
    codigo            VARCHAR(20)    NOT NULL,
    id_venta          INT            NOT NULL,
    id_viaje          INT            NOT NULL,
    id_viaje_asiento  INT            NOT NULL,
    numero_asiento    SMALLINT       NOT NULL,
    id_pasajero       INT            NOT NULL,
    precio            DECIMAL(10,2)  NOT NULL,       -- copiado de la tarifa: no cambia si cambia la tarifa
    id_tarifa         INT            NOT NULL,       -- Catálogo, sin FK
    estado            VARCHAR(12)    NOT NULL DEFAULT 'VIGENTE',   -- VIGENTE | ANULADO | REPROGRAMADO
    fecha_anulacion   DATETIME       NULL,
    id_usuario_anulo  INT            NULL,           -- Seguridad, sin FK
    motivo_anulacion  VARCHAR(200)   NULL,
    -- Reprogramación (HU32): el boleto original pasa a REPROGRAMADO y se emite uno nuevo en el otro viaje,
    -- en la misma venta, que apunta al original con id_boleto_origen.
    fecha_reprogramacion   DATETIME      NULL,
    id_usuario_reprogramo  INT           NULL,     -- Seguridad, sin FK
    motivo_reprogramacion  VARCHAR(200)  NULL,
    id_boleto_origen       INT           NULL,
    -- Barrera 2: solo los boletos vigentes participan del índice único.
    -- Un asiento anulado puede volver a venderse: el boleto ANULADO queda con NULL.
    numero_vigente    SMALLINT AS (IF(estado = 'VIGENTE', numero_asiento, NULL)) STORED,
    CONSTRAINT uq_boleto_codigo UNIQUE (codigo),
    CONSTRAINT uq_boleto_asiento_vigente UNIQUE (id_viaje, numero_vigente),
    CONSTRAINT ck_boleto_estado CHECK (estado IN ('VIGENTE', 'ANULADO', 'REPROGRAMADO')),
    -- Un boleto se reprograma una sola vez (dos reprogramaciones simultáneas: la segunda falla).
    CONSTRAINT uq_boleto_origen UNIQUE (id_boleto_origen),
    CONSTRAINT fk_boleto_origen FOREIGN KEY (id_boleto_origen) REFERENCES boleto(id_boleto),
    CONSTRAINT ck_boleto_precio CHECK (precio > 0),
    CONSTRAINT fk_boleto_venta    FOREIGN KEY (id_venta)         REFERENCES venta(id_venta),
    CONSTRAINT fk_boleto_viaje    FOREIGN KEY (id_viaje)         REFERENCES viaje(id_viaje),
    CONSTRAINT fk_boleto_asiento  FOREIGN KEY (id_viaje_asiento) REFERENCES viaje_asiento(id_viaje_asiento),
    CONSTRAINT fk_boleto_pasajero FOREIGN KEY (id_pasajero)      REFERENCES pasajero(id_pasajero)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- mensaje_saliente: outbox de eventos (patrón Transactional Outbox)
-- Ventas publica venta.fallida y venta.boletos-anulados. El evento se
-- inserta en la MISMA transacción que el cambio de negocio y un proceso
-- en segundo plano lo publica en RabbitMQ (exchange cosmos.eventos).
-- ---------------------------------------------------------------------
CREATE TABLE mensaje_saliente (
    id_mensaje      BIGINT AUTO_INCREMENT PRIMARY KEY,
    id_evento       VARCHAR(36)     NOT NULL,          -- también es el MessageId de AMQP
    tipo            VARCHAR(60)   NOT NULL,          -- clave de enrutamiento
    contenido       LONGTEXT      NOT NULL,          -- sobre JSON completo
    fecha_creacion  DATETIME(6)   NOT NULL,
    fecha_envio     DATETIME(6)   NULL,              -- NULL = pendiente de publicar
    intentos        INT           NOT NULL DEFAULT 0,
    ultimo_error    VARCHAR(500)  NULL,
    CONSTRAINT uq_mensaje_evento UNIQUE (id_evento),
    INDEX ix_mensaje_pendiente (fecha_envio, id_mensaje)
) ENGINE = InnoDB;

-- Los viajes se programan por la API (POST /api/viajes), porque copian el
-- plano del bus desde Catálogo. Por eso este script no trae datos.
