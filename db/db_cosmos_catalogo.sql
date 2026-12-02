-- =====================================================================
--  Flota Cosmos - Microservicio de Catálogo
--  Base de datos: db_cosmos_catalogo
--  Motor: MySQL 8 / MariaDB 10.4+ (XAMPP)
--
--  Reglas reflejadas en el esquema:
--   * Una ruta no puede tener la misma ciudad como origen y destino.
--   * El precio depende de (ruta, tipo de servicio). Cada bus tiene un
--     único tipo de servicio, así que el asiento no lleva tipo ni precio.
--   * Las FK son RESTRICT: no se puede borrar una ciudad, ruta o tipo de
--     servicio mientras algo lo use (el servicio responde 409 antes).
--   * Un bus nunca se borra: la API solo lo marca inactivo (bus.activo = 0)
--     y conserva su plano. Ventas no lo ofrece para viajes nuevos.
-- =====================================================================

DROP DATABASE IF EXISTS db_cosmos_catalogo;
CREATE DATABASE db_cosmos_catalogo
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE db_cosmos_catalogo;

-- ---------------------------------------------------------------------
-- departamento / ciudad
-- ---------------------------------------------------------------------
CREATE TABLE departamento (
    id_departamento  INT AUTO_INCREMENT PRIMARY KEY,
    nombre           VARCHAR(50) NOT NULL,
    CONSTRAINT uq_departamento_nombre UNIQUE (nombre)
) ENGINE = InnoDB;

CREATE TABLE ciudad (
    id_ciudad        INT AUTO_INCREMENT PRIMARY KEY,
    id_departamento  INT          NOT NULL,
    nombre           VARCHAR(80)  NOT NULL,
    CONSTRAINT uq_ciudad UNIQUE (id_departamento, nombre),
    CONSTRAINT fk_ciudad_departamento FOREIGN KEY (id_departamento) REFERENCES departamento(id_departamento)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- ruta
-- ---------------------------------------------------------------------
CREATE TABLE ruta (
    id_ruta               INT AUTO_INCREMENT PRIMARY KEY,
    id_ciudad_origen      INT           NOT NULL,
    id_ciudad_destino     INT           NOT NULL,
    distancia_km          DECIMAL(7,1)  NOT NULL,
    tiempo_estimado_min   INT           NOT NULL,
    activo                TINYINT(1)    NOT NULL DEFAULT 1,
    CONSTRAINT uq_ruta UNIQUE (id_ciudad_origen, id_ciudad_destino),
    CONSTRAINT ck_ruta_ciudades_distintas CHECK (id_ciudad_origen <> id_ciudad_destino),
    CONSTRAINT ck_ruta_distancia CHECK (distancia_km > 0),
    CONSTRAINT ck_ruta_tiempo    CHECK (tiempo_estimado_min > 0),
    CONSTRAINT fk_ruta_origen  FOREIGN KEY (id_ciudad_origen)  REFERENCES ciudad(id_ciudad),
    CONSTRAINT fk_ruta_destino FOREIGN KEY (id_ciudad_destino) REFERENCES ciudad(id_ciudad)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- horario: salida regular de una ruta. Si hora_llegada < hora_salida,
-- el bus llega al día siguiente.
-- ---------------------------------------------------------------------
CREATE TABLE horario (
    id_horario    INT AUTO_INCREMENT PRIMARY KEY,
    id_ruta       INT         NOT NULL,
    hora_salida   TIME        NOT NULL,
    hora_llegada  TIME        NOT NULL,
    lunes         TINYINT(1)  NOT NULL DEFAULT 0,
    martes        TINYINT(1)  NOT NULL DEFAULT 0,
    miercoles     TINYINT(1)  NOT NULL DEFAULT 0,
    jueves        TINYINT(1)  NOT NULL DEFAULT 0,
    viernes       TINYINT(1)  NOT NULL DEFAULT 0,
    sabado        TINYINT(1)  NOT NULL DEFAULT 0,
    domingo       TINYINT(1)  NOT NULL DEFAULT 0,
    activo        TINYINT(1)  NOT NULL DEFAULT 1,
    CONSTRAINT uq_horario UNIQUE (id_ruta, hora_salida),
    CONSTRAINT ck_horario_horas CHECK (hora_salida <> hora_llegada),
    CONSTRAINT ck_horario_dias  CHECK (lunes + martes + miercoles + jueves + viernes + sabado + domingo > 0),
    CONSTRAINT fk_horario_ruta FOREIGN KEY (id_ruta) REFERENCES ruta(id_ruta)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- tipo_servicio: NORMAL, SEMICAMA, CAMA
-- ---------------------------------------------------------------------
CREATE TABLE tipo_servicio (
    id_tipo_servicio  INT AUTO_INCREMENT PRIMARY KEY,
    nombre            VARCHAR(30)   NOT NULL,
    descripcion       VARCHAR(255)  NULL,
    CONSTRAINT uq_tipo_servicio_nombre UNIQUE (nombre)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- tarifa: precio por (ruta, tipo de servicio) con período de vigencia.
-- vigente_hasta NULL = sin fecha de fin. El servicio impide que se
-- solapen dos períodos de la misma ruta y tipo.
-- ---------------------------------------------------------------------
CREATE TABLE tarifa (
    id_tarifa         INT AUTO_INCREMENT PRIMARY KEY,
    id_ruta           INT            NOT NULL,
    id_tipo_servicio  INT            NOT NULL,
    precio            DECIMAL(10,2)  NOT NULL,
    vigente_desde     DATE           NOT NULL,
    vigente_hasta     DATE           NULL,
    CONSTRAINT ck_tarifa_precio   CHECK (precio > 0),
    CONSTRAINT ck_tarifa_vigencia CHECK (vigente_hasta IS NULL OR vigente_hasta >= vigente_desde),
    CONSTRAINT fk_tarifa_ruta FOREIGN KEY (id_ruta) REFERENCES ruta(id_ruta),
    CONSTRAINT fk_tarifa_tipo FOREIGN KEY (id_tipo_servicio) REFERENCES tipo_servicio(id_tipo_servicio),
    INDEX ix_tarifa_busqueda (id_ruta, id_tipo_servicio, vigente_desde)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- bus
-- ---------------------------------------------------------------------
CREATE TABLE bus (
    id_bus            INT AUTO_INCREMENT PRIMARY KEY,
    numero_interno    VARCHAR(10)  NOT NULL,
    placa             VARCHAR(10)  NOT NULL,
    marca             VARCHAR(50)  NOT NULL,
    modelo            VARCHAR(80)  NOT NULL,
    anio              SMALLINT     NOT NULL,
    id_tipo_servicio  INT          NOT NULL,
    activo            TINYINT(1)   NOT NULL DEFAULT 1,
    CONSTRAINT uq_bus_numero UNIQUE (numero_interno),
    CONSTRAINT uq_bus_placa  UNIQUE (placa),
    CONSTRAINT ck_bus_anio   CHECK (anio BETWEEN 1980 AND 2100),
    CONSTRAINT fk_bus_tipo FOREIGN KEY (id_tipo_servicio) REFERENCES tipo_servicio(id_tipo_servicio)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- plano_asientos (uno por bus) y asiento
-- ---------------------------------------------------------------------
CREATE TABLE plano_asientos (
    id_plano_asientos  INT AUTO_INCREMENT PRIMARY KEY,
    id_bus             INT           NOT NULL,
    descripcion        VARCHAR(100)  NULL,          -- ej. "Doble piso 2+1"
    cantidad_pisos     TINYINT       NOT NULL DEFAULT 1,
    CONSTRAINT uq_plano_bus UNIQUE (id_bus),
    CONSTRAINT ck_plano_pisos CHECK (cantidad_pisos BETWEEN 1 AND 2),
    CONSTRAINT fk_plano_bus FOREIGN KEY (id_bus) REFERENCES bus(id_bus) ON DELETE CASCADE
) ENGINE = InnoDB;

CREATE TABLE asiento (
    id_asiento         INT AUTO_INCREMENT PRIMARY KEY,
    id_plano_asientos  INT          NOT NULL,
    numero             SMALLINT     NOT NULL,
    piso               TINYINT      NOT NULL,
    fila               TINYINT      NOT NULL,
    columna            TINYINT      NOT NULL,
    ubicacion          VARCHAR(10)  NOT NULL,       -- VENTANA | PASILLO
    CONSTRAINT uq_asiento_numero   UNIQUE (id_plano_asientos, numero),
    CONSTRAINT uq_asiento_posicion UNIQUE (id_plano_asientos, piso, fila, columna),
    CONSTRAINT ck_asiento_ubicacion CHECK (ubicacion IN ('VENTANA', 'PASILLO')),
    CONSTRAINT ck_asiento_valores   CHECK (numero > 0 AND piso >= 1 AND fila >= 1 AND columna >= 1),
    CONSTRAINT fk_asiento_plano FOREIGN KEY (id_plano_asientos) REFERENCES plano_asientos(id_plano_asientos) ON DELETE CASCADE
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- sucursal: terminal u oficina donde se vende en ventanilla. El usuario
-- de Seguridad guarda su NOMBRE (va en el JWT y Ventas lo copia en cada
-- venta), por eso el nombre no se cambia ni la sucursal se borra: se
-- desactiva.
-- ---------------------------------------------------------------------
CREATE TABLE sucursal (
    id_sucursal  INT AUTO_INCREMENT PRIMARY KEY,
    nombre       VARCHAR(80)   NOT NULL,
    id_ciudad    INT           NOT NULL,
    direccion    VARCHAR(150)  NULL,
    activo       TINYINT(1)    NOT NULL DEFAULT 1,
    CONSTRAINT uq_sucursal_nombre UNIQUE (nombre),
    CONSTRAINT fk_sucursal_ciudad FOREIGN KEY (id_ciudad) REFERENCES ciudad(id_ciudad)
) ENGINE = InnoDB;

-- ---------------------------------------------------------------------
-- ruta_parada: paradas de paso, informativas (no se vende hasta ellas).
-- minutos_desde_origen ordena las paradas; el servicio exige que esté
-- entre 1 y el tiempo estimado de la ruta.
-- ---------------------------------------------------------------------
CREATE TABLE ruta_parada (
    id_ruta_parada        INT AUTO_INCREMENT PRIMARY KEY,
    id_ruta               INT          NOT NULL,
    orden                 TINYINT      NOT NULL,
    nombre                VARCHAR(80)  NOT NULL,
    minutos_desde_origen  INT          NOT NULL,
    CONSTRAINT uq_parada_orden  UNIQUE (id_ruta, orden),
    CONSTRAINT uq_parada_nombre UNIQUE (id_ruta, nombre),
    CONSTRAINT ck_parada_orden   CHECK (orden > 0),
    CONSTRAINT ck_parada_minutos CHECK (minutos_desde_origen > 0),
    CONSTRAINT fk_parada_ruta FOREIGN KEY (id_ruta) REFERENCES ruta(id_ruta) ON DELETE CASCADE
) ENGINE = InnoDB;

-- =====================================================================
--  DATOS DE PRUEBA
--  Ciudades y rutas reales de la red de Flota Cosmos. Distancias,
--  tiempos, horarios y precios son REFERENCIALES (aproximados) para
--  pruebas: reemplácelos por los datos oficiales de la empresa.
-- =====================================================================

INSERT INTO departamento (nombre) VALUES
  ('Beni'), ('Chuquisaca'), ('Cochabamba'), ('La Paz'), ('Oruro'),
  ('Pando'), ('Potosí'), ('Santa Cruz'), ('Tarija');

INSERT INTO ciudad (id_departamento, nombre)
SELECT d.id_departamento, c.nombre
FROM (SELECT 'Santa Cruz' dep, 'Santa Cruz de la Sierra' nombre
      UNION ALL SELECT 'Cochabamba', 'Cochabamba'
      UNION ALL SELECT 'La Paz',     'La Paz'
      UNION ALL SELECT 'Potosí',     'Potosí'
      UNION ALL SELECT 'Beni',       'Trinidad'
      UNION ALL SELECT 'Tarija',     'Yacuiba') c
JOIN departamento d ON d.nombre = c.dep;

-- Rutas: se cargan ida y vuelta con la misma distancia y tiempo.
CREATE TEMPORARY TABLE tmp_ruta (origen VARCHAR(80), destino VARCHAR(80), km DECIMAL(7,1), minutos INT);
INSERT INTO tmp_ruta VALUES
  ('Santa Cruz de la Sierra', 'Cochabamba', 475, 600),   -- ~10 h
  ('Santa Cruz de la Sierra', 'La Paz',     890, 1020),  -- ~17 h
  ('Santa Cruz de la Sierra', 'Trinidad',   550, 540),   -- ~9 h
  ('Santa Cruz de la Sierra', 'Yacuiba',    525, 510),   -- ~8 h 30
  ('Santa Cruz de la Sierra', 'Potosí',     790, 840),   -- ~14 h (vía Sucre)
  ('Cochabamba',              'La Paz',     380, 420),   -- ~7 h
  ('Cochabamba',              'Potosí',     520, 600),   -- ~10 h
  ('La Paz',                  'Potosí',     540, 540);   -- ~9 h

INSERT INTO ruta (id_ciudad_origen, id_ciudad_destino, distancia_km, tiempo_estimado_min)
SELECT o.id_ciudad, d.id_ciudad, t.km, t.minutos
FROM tmp_ruta t JOIN ciudad o ON o.nombre = t.origen JOIN ciudad d ON d.nombre = t.destino
UNION ALL
SELECT d.id_ciudad, o.id_ciudad, t.km, t.minutos
FROM tmp_ruta t JOIN ciudad o ON o.nombre = t.origen JOIN ciudad d ON d.nombre = t.destino;

-- Horarios. dias = 7 caracteres L M X J V S D (1 = opera).
-- La hora de llegada se calcula con el tiempo estimado de la ruta.
CREATE TEMPORARY TABLE tmp_horario (origen VARCHAR(80), destino VARCHAR(80), salida TIME, dias CHAR(7));
INSERT INTO tmp_horario VALUES
  ('Santa Cruz de la Sierra', 'Cochabamba', '08:00', '1111111'),
  ('Santa Cruz de la Sierra', 'Cochabamba', '19:30', '1111111'),
  ('Santa Cruz de la Sierra', 'Cochabamba', '21:00', '1111111'),
  ('Cochabamba', 'Santa Cruz de la Sierra', '08:30', '1111111'),
  ('Cochabamba', 'Santa Cruz de la Sierra', '19:00', '1111111'),
  ('Cochabamba', 'Santa Cruz de la Sierra', '20:30', '1111111'),
  ('Santa Cruz de la Sierra', 'La Paz',     '16:30', '1111111'),
  ('Santa Cruz de la Sierra', 'La Paz',     '18:30', '1111111'),
  ('La Paz', 'Santa Cruz de la Sierra',     '16:00', '1111111'),
  ('La Paz', 'Santa Cruz de la Sierra',     '18:00', '1111111'),
  ('Santa Cruz de la Sierra', 'Trinidad',   '20:00', '1111111'),
  ('Santa Cruz de la Sierra', 'Trinidad',   '21:30', '0000101'),  -- viernes y domingo
  ('Trinidad', 'Santa Cruz de la Sierra',   '20:00', '1111111'),
  ('Santa Cruz de la Sierra', 'Yacuiba',    '19:00', '1111111'),
  ('Santa Cruz de la Sierra', 'Yacuiba',    '20:30', '1111111'),
  ('Yacuiba', 'Santa Cruz de la Sierra',    '19:00', '1111111'),
  ('Yacuiba', 'Santa Cruz de la Sierra',    '20:30', '1111111'),
  ('Santa Cruz de la Sierra', 'Potosí',     '17:00', '1010100'),  -- lun, mié, vie
  ('Potosí', 'Santa Cruz de la Sierra',     '17:00', '0101010'),  -- mar, jue, sáb
  ('Cochabamba', 'La Paz',                  '07:30', '1111111'),
  ('Cochabamba', 'La Paz',                  '21:30', '1111111'),
  ('La Paz', 'Cochabamba',                  '07:00', '1111111'),
  ('La Paz', 'Cochabamba',                  '22:00', '1111111'),
  ('Cochabamba', 'Potosí',                  '19:30', '1111111'),
  ('Potosí', 'Cochabamba',                  '19:00', '1111111'),
  ('La Paz', 'Potosí',                      '20:30', '1111111'),
  ('Potosí', 'La Paz',                      '20:00', '1111111');

INSERT INTO horario (id_ruta, hora_salida, hora_llegada,
                     lunes, martes, miercoles, jueves, viernes, sabado, domingo)
SELECT r.id_ruta, h.salida,
       SEC_TO_TIME(MOD(TIME_TO_SEC(h.salida) + r.tiempo_estimado_min * 60, 86400)),
       SUBSTRING(h.dias,1,1) = '1', SUBSTRING(h.dias,2,1) = '1', SUBSTRING(h.dias,3,1) = '1',
       SUBSTRING(h.dias,4,1) = '1', SUBSTRING(h.dias,5,1) = '1', SUBSTRING(h.dias,6,1) = '1',
       SUBSTRING(h.dias,7,1) = '1'
FROM tmp_horario h
JOIN ciudad o ON o.nombre = h.origen
JOIN ciudad d ON d.nombre = h.destino
JOIN ruta r ON r.id_ciudad_origen = o.id_ciudad AND r.id_ciudad_destino = d.id_ciudad;

INSERT INTO tipo_servicio (nombre, descripcion) VALUES
  ('NORMAL',   'Asiento convencional, reclinación básica'),
  ('SEMICAMA', 'Reclinación aproximada de 140°, apoyapiernas'),
  ('CAMA',     'Reclinación aproximada de 160°, distribución 2+1');

-- Tarifas vigentes desde 2026-07-01, por km y tipo de servicio
-- (Bs/km aprox.: NORMAL 0.12, SEMICAMA 0.17, CAMA 0.25), redondeadas a 5 Bs.
INSERT INTO tarifa (id_ruta, id_tipo_servicio, precio, vigente_desde)
SELECT r.id_ruta, t.id_tipo_servicio,
       ROUND(r.distancia_km * CASE t.nombre WHEN 'NORMAL' THEN 0.12
                                            WHEN 'SEMICAMA' THEN 0.17
                                            ELSE 0.25 END / 5) * 5,
       '2026-07-01'
FROM ruta r CROSS JOIN tipo_servicio t;

-- Historial: tarifa anterior de Santa Cruz <-> Cochabamba (ya vencida),
-- para probar la consulta de tarifa vigente por fecha.
INSERT INTO tarifa (id_ruta, id_tipo_servicio, precio, vigente_desde, vigente_hasta)
SELECT t.id_ruta, t.id_tipo_servicio, ROUND(t.precio * 0.9 / 5) * 5, '2026-01-01', '2026-06-30'
FROM tarifa t
JOIN ruta r   ON r.id_ruta = t.id_ruta
JOIN ciudad o ON o.id_ciudad = r.id_ciudad_origen
JOIN ciudad d ON d.id_ciudad = r.id_ciudad_destino
WHERE (o.nombre, d.nombre) IN (('Santa Cruz de la Sierra','Cochabamba'), ('Cochabamba','Santa Cruz de la Sierra'));

-- ---------------------------------------------------------------------
-- Buses y planos
-- ---------------------------------------------------------------------
INSERT INTO bus (numero_interno, placa, marca, modelo, anio, id_tipo_servicio)
SELECT b.num, b.placa, b.marca, b.modelo, b.anio, t.id_tipo_servicio
FROM (SELECT '101' num, '4521-KTR' placa, 'Marcopolo' marca, 'Paradiso G7 1800 DD' modelo, 2022 anio, 'CAMA' tipo
      UNION ALL SELECT '205', '3876-LPN', 'Volvo',         'B420R Irizar i6', 2020, 'SEMICAMA'
      UNION ALL SELECT '310', '2954-HGD', 'Mercedes-Benz', 'O-500 RSD',       2018, 'NORMAL') b
JOIN tipo_servicio t ON t.nombre = b.tipo;

INSERT INTO plano_asientos (id_bus, descripcion, cantidad_pisos)
SELECT id_bus, CASE numero_interno WHEN '101' THEN 'Doble piso 2+1' ELSE 'Un piso 2+2' END,
       CASE numero_interno WHEN '101' THEN 2 ELSE 1 END
FROM bus;

-- Auxiliares para generar las filas y columnas
CREATE TEMPORARY TABLE tmp_num (n TINYINT);
INSERT INTO tmp_num VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12);

CREATE TEMPORARY TABLE tmp_columna (distribucion VARCHAR(5), col TINYINT, ubicacion VARCHAR(10));
INSERT INTO tmp_columna VALUES
  ('2+1', 1, 'VENTANA'), ('2+1', 2, 'PASILLO'), ('2+1', 3, 'VENTANA'),
  ('2+2', 1, 'VENTANA'), ('2+2', 2, 'PASILLO'), ('2+2', 3, 'PASILLO'), ('2+2', 4, 'VENTANA');

-- Bus 101 (CAMA, 2+1): piso 1 = 4 filas (asientos 1-12), piso 2 = 10 filas (13-42)
INSERT INTO asiento (id_plano_asientos, numero, piso, fila, columna, ubicacion)
SELECT p.id_plano_asientos, (f.n - 1) * 3 + c.col, 1, f.n, c.col, c.ubicacion
FROM plano_asientos p JOIN bus b ON b.id_bus = p.id_bus
CROSS JOIN tmp_num f JOIN tmp_columna c ON c.distribucion = '2+1'
WHERE b.numero_interno = '101' AND f.n <= 4;

INSERT INTO asiento (id_plano_asientos, numero, piso, fila, columna, ubicacion)
SELECT p.id_plano_asientos, 12 + (f.n - 1) * 3 + c.col, 2, f.n, c.col, c.ubicacion
FROM plano_asientos p JOIN bus b ON b.id_bus = p.id_bus
CROSS JOIN tmp_num f JOIN tmp_columna c ON c.distribucion = '2+1'
WHERE b.numero_interno = '101' AND f.n <= 10;

-- Bus 205 (SEMICAMA, 2+2): 11 filas = 44 asientos
INSERT INTO asiento (id_plano_asientos, numero, piso, fila, columna, ubicacion)
SELECT p.id_plano_asientos, (f.n - 1) * 4 + c.col, 1, f.n, c.col, c.ubicacion
FROM plano_asientos p JOIN bus b ON b.id_bus = p.id_bus
CROSS JOIN tmp_num f JOIN tmp_columna c ON c.distribucion = '2+2'
WHERE b.numero_interno = '205' AND f.n <= 11;

-- Bus 310 (NORMAL, 2+2): 12 filas = 48 asientos
INSERT INTO asiento (id_plano_asientos, numero, piso, fila, columna, ubicacion)
SELECT p.id_plano_asientos, (f.n - 1) * 4 + c.col, 1, f.n, c.col, c.ubicacion
FROM plano_asientos p JOIN bus b ON b.id_bus = p.id_bus
CROSS JOIN tmp_num f JOIN tmp_columna c ON c.distribucion = '2+2'
WHERE b.numero_interno = '310' AND f.n <= 12;

-- Datos de prueba (aproximados): una sucursal por ciudad con terminal.
INSERT INTO sucursal (nombre, id_ciudad)
SELECT s.nombre, c.id_ciudad
FROM (SELECT 'Terminal Santa Cruz' nombre, 'Santa Cruz de la Sierra' ciudad
      UNION ALL SELECT 'Terminal Cochabamba', 'Cochabamba'
      UNION ALL SELECT 'Terminal La Paz',     'La Paz'
      UNION ALL SELECT 'Terminal Potosí',     'Potosí'
      UNION ALL SELECT 'Terminal Trinidad',   'Trinidad'
      UNION ALL SELECT 'Terminal Yacuiba',    'Yacuiba') s
JOIN ciudad c ON c.nombre = s.ciudad;

-- Paradas de prueba (aproximadas) de la ida; la vuelta pasa por las mismas
-- en orden inverso. Solo se cargan en rutas que todavía no tienen paradas.
CREATE TEMPORARY TABLE tmp_parada (origen VARCHAR(80), destino VARCHAR(80), orden TINYINT, total TINYINT, nombre VARCHAR(80), minutos INT);
INSERT INTO tmp_parada VALUES
  ('Santa Cruz de la Sierra', 'Cochabamba', 1, 3, 'Yapacaní',     150),
  ('Santa Cruz de la Sierra', 'Cochabamba', 2, 3, 'Bulo Bulo',    270),
  ('Santa Cruz de la Sierra', 'Cochabamba', 3, 3, 'Villa Tunari', 390),
  ('Santa Cruz de la Sierra', 'Trinidad',   1, 2, 'Montero',       60),
  ('Santa Cruz de la Sierra', 'Trinidad',   2, 2, 'San Ramón',    210),
  ('Santa Cruz de la Sierra', 'Yacuiba',    1, 2, 'Camiri',       300),
  ('Santa Cruz de la Sierra', 'Yacuiba',    2, 2, 'Villamontes',  420),
  ('Santa Cruz de la Sierra', 'Potosí',     1, 1, 'Sucre',        600),
  ('Cochabamba',              'La Paz',     1, 2, 'Caracollo',    240),
  ('Cochabamba',              'La Paz',     2, 2, 'Patacamaya',   300);

-- Ida.
INSERT INTO ruta_parada (id_ruta, orden, nombre, minutos_desde_origen)
SELECT r.id_ruta, t.orden, t.nombre, t.minutos
FROM tmp_parada t
JOIN ciudad o ON o.nombre = t.origen JOIN ciudad d ON d.nombre = t.destino
JOIN ruta r ON r.id_ciudad_origen = o.id_ciudad AND r.id_ciudad_destino = d.id_ciudad
WHERE NOT EXISTS (SELECT 1 FROM ruta_parada p WHERE p.id_ruta = r.id_ruta);

-- Vuelta: mismas paradas en orden inverso.
INSERT INTO ruta_parada (id_ruta, orden, nombre, minutos_desde_origen)
SELECT r.id_ruta, t.total - t.orden + 1, t.nombre, r.tiempo_estimado_min - t.minutos
FROM tmp_parada t
JOIN ciudad o ON o.nombre = t.origen JOIN ciudad d ON d.nombre = t.destino
JOIN ruta r ON r.id_ciudad_origen = d.id_ciudad AND r.id_ciudad_destino = o.id_ciudad
WHERE NOT EXISTS (SELECT 1 FROM ruta_parada p WHERE p.id_ruta = r.id_ruta);

DROP TEMPORARY TABLE tmp_parada;

DROP TEMPORARY TABLE tmp_ruta, tmp_horario, tmp_num, tmp_columna;
