-- =====================================================================
--  Flota Cosmos - Catálogo: sucursales y paradas de ruta (2026-12-02)
--
--  Para bases YA creadas (XAMPP o el volumen de Docker). Una base nueva
--  ya trae esto desde db/db_cosmos_catalogo.sql. Se puede ejecutar más de
--  una vez: no duplica tablas ni datos.
--
--    Docker:  docker compose exec -T mariadb sh -c 'mariadb -uroot -p"$MARIADB_ROOT_PASSWORD" --default-character-set=utf8mb4' < db/migraciones/2026-12-02_sucursales_paradas.sql
--    XAMPP:   mysql -uroot --default-character-set=utf8mb4 < db/migraciones/2026-12-02_sucursales_paradas.sql
-- =====================================================================

USE db_cosmos_catalogo;

-- ---------------------------------------------------------------------
-- sucursal: terminal u oficina donde se vende en ventanilla. El usuario
-- de Seguridad guarda su NOMBRE (va en el JWT y Ventas lo copia en cada
-- venta), por eso el nombre no se cambia ni la sucursal se borra: se
-- desactiva.
-- ---------------------------------------------------------------------
CREATE TABLE IF NOT EXISTS sucursal (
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
CREATE TABLE IF NOT EXISTS ruta_parada (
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

-- Datos de prueba (aproximados): una sucursal por ciudad con terminal.
INSERT IGNORE INTO sucursal (nombre, id_ciudad)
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
