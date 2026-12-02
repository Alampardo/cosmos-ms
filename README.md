# Flota Cosmos – Venta de boletos (microservicios)

```
Cosmos.sln
db/
  db_cosmos_seguridad.sql      ← esquema + roles/permisos iniciales
  db_cosmos_catalogo.sql       ← esquema + datos de prueba (rutas, horarios, tarifas, buses)
  db_cosmos_ventas.sql         ← esquema (sin datos: los viajes se programan por la API)
  db_cosmos_pagos.sql          ← pagos, devoluciones, pasarela simulada y outbox
  migraciones/                 ← cambios de esquema para bases YA creadas (ver "Migraciones")
src/
  Cosmos.Gateway/              ← :5000  (Ocelot: única entrada para el frontend, valida el JWT)
  Cosmos.Seguridad/            ← :5001  (MySQL, emite JWT, BCrypt)
  Cosmos.Catalogo/             ← :5002  (MySQL, valida el JWT de Seguridad)
  Cosmos.Ventas/               ← :5003  (MySQL, consume Catálogo por HTTP y eventos de Pagos)
  Cosmos.Pagos/                ← :5004  (MySQL, pasarela de pago, consulta el monto a Ventas)
  Cosmos.Reportes/             ← :5005  (MongoDB, modelo de lectura CQRS alimentado por eventos)
    Controllers/  Services/(Interfaces)  Repositories/(Interfaces)
    Models/  DTOs/  Data/  Middleware/  Exceptions/  (Ventas y Pagos además: Clients/)
  Cosmos.Mensajeria/           ← librería: contratos de eventos, RabbitMQ y outbox (Ventas, Pagos, Reportes)
frontend/                      ← Angular 19 (:4200), habla SOLO con el gateway :5000
tests/
  Cosmos.Seguridad.Tests/      ← bloqueo de cuentas por intentos fallidos, contra MySQL real
  Cosmos.Ventas.Tests/         ← concurrencia, reprogramación, clientes y eventos del SAGA, contra MySQL real
  Cosmos.Pagos.Tests/          ← cobro, verificación, compensación y Libélula (con su API simulada)
  Cosmos.Reportes.Tests/       ← idempotencia y totales de los reportes, contra MongoDB real
scripts/
  e2e-saga.ps1                 ← prueba de punta a punta del SAGA con RabbitMQ real (por el gateway)
  e2e-reportes.ps1             ← emite boletos y verifica que aparecen en los reportes (por el gateway)
docker/mariadb/                ← inicialización del contenedor de MariaDB (bases + usuarios)
docker/mongodb/                ← inicialización del contenedor de MongoDB (usuario de Reportes)
docker-compose.yml, .env.example
```

Se puede correr **con Docker** (todo con un comando) o **sin Docker** (para desarrollar, con XAMPP).

## Migraciones

Los scripts de `db/` crean cada base desde cero y ya traen todos los cambios. Si la base **ya existe** (con
datos que se quieren conservar), aplicar en orden los archivos de `db/migraciones/`. Cada uno se puede
ejecutar más de una vez:

| Archivo | Cambio |
|---|---|
| `2026-12-02_bloqueo_cuentas_y_reprogramacion.sql` | `usuario.intentos_fallidos` y `bloqueado_hasta` (HU08); en `boleto`, el estado REPROGRAMADO y los datos de la reprogramación (HU32) |
| `2026-12-02_sucursales_paradas.sql` | Catálogo: tablas `sucursal` y `ruta_parada`, con datos de prueba (ver *Bases ya creadas: migración del 2026-12-02*) |
| `2026-12-02_gestion_clientes.sql` | Seguridad: permiso `CLIENTES_GESTIONAR`, sumado a ADMIN y VENDEDOR y concedido a los usuarios que ya tienen esos roles; Ventas: `cliente.fecha_nacimiento` (opcional) |

```powershell
# Docker (como root: los usuarios de los servicios no pueden cambiar el esquema). Repetir con cada archivo.
Get-Content db\migraciones\2026-12-02_bloqueo_cuentas_y_reprogramacion.sql -Raw |
  docker compose exec -T mariadb sh -c 'mariadb -uroot -p"$MARIADB_ROOT_PASSWORD" --default-character-set=utf8mb4'
# XAMPP
Get-Content db\migraciones\2026-12-02_bloqueo_cuentas_y_reprogramacion.sql -Raw |
  C:\xampp\mysql\bin\mysql.exe -uroot --default-character-set=utf8mb4
```

Después de aplicarlas:
- **Sucursal del admin.** Un usuario creado antes de las sucursales no tiene una y no puede cobrar en
  efectivo: asignársela en Seguridad > Usuarios (el admin, por ejemplo, `Terminal Santa Cruz`).
- **Permisos nuevos.** Cada usuario debe cerrar sesión y volver a entrar para que su token traiga
  `CLIENTES_GESTIONAR` y su sucursal.
- **Bases creadas con la ciudad "Santa Cruz".** Los datos de prueba de `sucursales_paradas` buscan la
  ciudad por el nombre `Santa Cruz de la Sierra`. Si en la base se llama `Santa Cruz`, no se cargan la
  terminal ni las paradas de esa ciudad; se puede ejecutar el script reemplazando el nombre:
  `(Get-Content db\migraciones\2026-12-02_sucursales_paradas.sql -Raw) -replace "'Santa Cruz de la Sierra'", "'Santa Cruz'" | docker compose exec -T mariadb sh -c '...'`.

## Con Docker

Requisitos (Windows): **WSL2** (`wsl --install` en PowerShell como administrador y reiniciar; la
virtualización debe estar activa en la BIOS) y **Docker Desktop** con el motor WSL2. Comprobar con
`docker run hello-world`. Toda la pila ocupa unos 2–3 GB de memoria.

```
copy .env.example .env          (solo la primera vez; en un servidor, cambiar TODAS las claves)
docker compose up -d --build
```

La primera compilación descarga las imágenes base y tarda unos minutos (la siguiente usa la caché).
**Si Docker Desktop se cierra durante la compilación** (le pasó a esta máquina con 15 GB: `docker
compose build` compila las seis imágenes a la vez y WSL2 usa por defecto la mitad de la memoria),
compílelas de a una y después levante:
```powershell
foreach ($s in 'seguridad','catalogo','ventas','pagos','gateway','frontend') { docker compose build $s }
docker compose up -d
```

### Perfil `reportes` (Cosmos.Reportes + MongoDB)

Cosmos.Reportes y su MongoDB son opcionales: arrancan solo con el perfil `reportes`. Sin el perfil, el
resto del sistema funciona igual y los eventos para Reportes se acumulan en su cola de RabbitMQ.

```powershell
docker compose --profile reportes build reportes      # la primera vez
docker compose --profile reportes up -d
```

- Agrega dos contenedores: **`mongodb`** (MongoDB 7, volumen `mongodb-datos`) y **`reportes`** (8080
  interno, detrás del gateway en `/api/reportes`). El gateway ya conoce el destino `reportes:8080`.
- **Usuarios propios.** `MONGO_USUARIO` / `MONGO_CLAVE` es el administrador (pruebas e inspección). La
  primera vez, `docker/mongodb/01-usuario-reportes.js` crea `cosmos_reportes` (clave
  `REPORTES_MONGO_CLAVE`) con `readWrite` **solo sobre la base `cosmos_reportes`**; es el usuario del servicio.
- **Verificación de salud** (`ping` en MongoDB, `/health` en el servicio): `reportes` espera a que
  MongoDB y RabbitMQ estén sanos. `TZ=America/La_Paz`, como el resto.
- MongoDB se publica solo en `127.0.0.1:27018` (`COSMOS_PUERTO_MONGO`), para pruebas e inspección:
  `mongosh "mongodb://cosmos:<MONGO_CLAVE>@127.0.0.1:27018/?authSource=admin"`.
- **Si se levanta después del resto:** al conectarse, Reportes consume todo lo que esperaba en su cola
  (Ventas y Pagos la declaran desde su primer arranque). Lo ocurrido *antes* de que existiera esa cola
  no se reconstruye, porque Reportes no lee las bases de otros servicios.
- Para detenerlo: `docker compose --profile reportes down` (con `-v` borra también el modelo de lectura).
  **Un `docker compose down` sin el perfil no detiene `reportes` ni `mongodb`.**

| Qué | Dónde |
|---|---|
| Frontend | http://localhost:8080 (admin / `ADMIN_CLAVE` del .env) |
| Gateway (única API pública) | http://localhost:5000 |
| Panel de RabbitMQ | http://127.0.0.1:15673 (`RABBITMQ_USUARIO` / `RABBITMQ_CLAVE`) |
| MariaDB (solo para pruebas e inspección) | 127.0.0.1:3307, root / `MARIADB_ROOT_PASSWORD` |
| MongoDB (perfil `reportes`, pruebas e inspección) | 127.0.0.1:27018, `MONGO_USUARIO` / `MONGO_CLAVE` |

`docker compose ps` muestra el estado de salud de cada contenedor; `docker compose logs -f ventas`, los
registros de un servicio; `docker compose down` los detiene (los datos quedan en los volúmenes) y
`docker compose down -v` borra también los datos (el próximo arranque vuelve a crear las bases).

**Qué hay en cada contenedor**

- Los cuatro microservicios y el gateway: Dockerfile de **dos etapas** (compila con la imagen del SDK
  de .NET 9 y ejecuta sobre la imagen de runtime de ASP.NET, sin SDK), usuario sin privilegios,
  escuchan en el 8080 interno y tienen verificación de salud (`GET /health`).
- El frontend: compila con Node y lo sirve **Nginx** (rutas de la SPA a `index.html`).
- **MariaDB 10.11** (el mismo motor que XAMPP, con versión con soporte; 10.4 ya no lo tiene),
  **RabbitMQ 4.1** con el panel de administración y, con el perfil `reportes`, **MongoDB 7**
  para Cosmos.Reportes (ver arriba).

**Red y puertos.** Todos los contenedores están en la red `cosmos` y se llaman por el nombre del
servicio (`mariadb`, `rabbitmq`, `ventas`…). **Solo el gateway (5000) y el frontend (8080) publican
puertos**: los microservicios no son accesibles desde fuera. MariaDB y el panel de RabbitMQ se publican
únicamente en `127.0.0.1` y en puertos distintos de los de XAMPP (3306) y de un RabbitMQ local (15672).
Con Docker levantado no se pueden correr a la vez los servicios locales: los dos usan el 5000.

**Arranque ordenado.** Cada contenedor tiene verificación de salud. Los microservicios esperan a que su
base (y RabbitMQ, en Ventas y Pagos) esté sana; el gateway espera a los cuatro microservicios y el
frontend al gateway. La primera vez, MariaDB ejecuta `docker/mariadb/*.sh` con el volumen vacío: crea
las cuatro bases con los mismos scripts de `db/` (forzando utf8mb4, porque el cliente de MariaDB usa
latin1 por defecto y los datos tienen tildes) y un usuario por servicio.

**Una base por servicio con un solo MariaDB.** Un solo contenedor (no cuatro instancias) con las cuatro
bases, pero cada servicio entra con su propio usuario (`cosmos_ventas`…) que solo tiene `SELECT, INSERT,
UPDATE, DELETE` sobre **su** base: Ventas no puede leer la base de Pagos. El esquema lo crean los scripts
como root; los servicios no tienen permiso para modificarlo.

**Configuración: todo por variables de entorno.** Nada de direcciones en el código: cadenas de conexión
(`ConnectionStrings__Ventas`), RabbitMQ (`RabbitMq__Uri`), direcciones entre servicios
(`Servicios__Catalogo`), destinos del gateway (`Servicios__ventas=ventas:8080`; en `ocelot.json` los
destinos se escriben por nombre lógico y el gateway los resuelve al arrancar), la clave JWT, la pasarela.
Los `appsettings.json` conservan los valores de desarrollo (localhost), así que **sin Docker todo sigue
igual**; en Docker las variables los reemplazan.

**Direcciones internas y públicas.** Algunas direcciones las usa un servicio dentro de la red y otras el
**navegador**, que no conoce los nombres de los contenedores:

| Para qué | Quién la usa | Valor en Docker |
|---|---|---|
| Destinos del gateway, Ventas → Catálogo, Pagos → Ventas | servicios | `http://catalogo:8080/`… |
| Aviso de pago de la pasarela (callback) | Pagos | `http://gateway:8080/api/pasarela/callback` |
| API del frontend (`config.json`) | navegador | `COSMOS_URL_PUBLICA_GATEWAY` (http://localhost:5000) |
| Enlace al simulador de pago y contenido del QR | navegador | `COSMOS_URL_PUBLICA_GATEWAY` |
| Origen permitido por CORS en el gateway | navegador | `COSMOS_URL_PUBLICA_FRONTEND` (http://localhost:8080) |

**Frontend: la misma imagen en cualquier entorno.** Angular compila el código a archivos estáticos, que
no pueden leer variables de entorno. Por eso la dirección del gateway no se compila: la aplicación la
lee al arrancar de `/config.json`, y el contenedor de Nginx escribe ese archivo con `COSMOS_API_URL`. En
un servidor basta cambiar `COSMOS_URL_PUBLICA_GATEWAY` y `COSMOS_URL_PUBLICA_FRONTEND` en el `.env`.

**Por qué la zona horaria (`TZ=America/La_Paz` en todos los contenedores, MariaDB incluido).** Los
contenedores corren en UTC por defecto, pero el sistema trabaja con la hora local de Bolivia (UTC-4):
el código usa `DateTime.Now` para decidir si un viaje ya salió, cuándo vence una reserva (15 minutos) o
si un pago llegó tarde, y la base usa `NOW()` en las consultas de vencimiento. Las horas de salida de los
horarios ("08:00") también son hora local. Sin la variable, un contenedor creería que son 4 horas más
tarde: rechazaría como "en el pasado" un viaje de hoy a las 10:00 programado a las 7:00, y la base y los
servicios no coincidirían en qué reservas vencieron. Con `TZ` igual en todos (.NET y MariaDB la toman
del sistema operativo del contenedor), las horas coinciden con las de desarrollo en Windows.

**Pruebas con Docker**

- Punta a punta del SAGA contra el RabbitMQ del contenedor (escenario de pago tardío con reservas de
  1 minuto):
  ```powershell
  $env:RESERVAS_MINUTOS_EXPIRACION = 1; $env:RESERVAS_INTERVALO_LIMPIEZA_SEGUNDOS = 5
  docker compose up -d ventas          # recrea solo Ventas con reservas de 1 minuto
  .\scripts\e2e-saga.ps1
  ```
  Los valores por defecto del script son los de `.env.example`; si los cambió, pase `-RabbitClave`,
  `-AdminClave`, etc. Para volver a 15 minutos: abrir otra terminal (sin esas variables) y
  `docker compose up -d ventas`.
- Pruebas automáticas contra el MariaDB y el MongoDB de los contenedores. Usan los administradores para
  crear y borrar sus bases de prueba; MongoDB necesita el perfil `reportes`:
  ```powershell
  $env:COSMOS_TEST_MYSQL = "Server=127.0.0.1;Port=3307;User=root;Password=<MARIADB_ROOT_PASSWORD>;"
  $env:COSMOS_TEST_MONGO = "mongodb://cosmos:<MONGO_CLAVE>@127.0.0.1:27018/?authSource=admin"   # valor por defecto
  dotnet test
  ```
- Extremo a extremo de Reportes (con el perfil `reportes` levantado): `.\scripts\e2e-reportes.ps1`

**Resultado de la prueba en Docker** (Docker Desktop 29.9 con WSL2, motor con 16 CPU y 7,9 GB):

- **Imágenes:** los servicios .NET pesan unos 350 MB (runtime de ASP.NET + curl + la aplicación, sin
  SDK) y el frontend con Nginx 75 MB.
- **Arranque:** `docker compose up -d` deja los 8 contenedores sanos en unos 25 s y en orden: MariaDB y
  RabbitMQ, después los servicios, el gateway y por último el frontend.
- **MariaDB:**
  - El primer arranque creó las cuatro bases y los cuatro usuarios, y las tildes llegaron bien ("Potosí").
  - `cosmos_ventas` no puede leer `db_cosmos_pagos` (`SELECT command denied`) ni crear tablas en su base.
- **Aislamiento de red:** desde el anfitrión los microservicios no responden; solo el gateway (5000)
  y el frontend (8080). Dentro de la red, el gateway llega a `http://ventas:8080`.
- **Hora:** en todos los contenedores es UTC-4 y coincide con la de Windows; `NOW()` de MariaDB también.
- **SAGA (`scripts/e2e-saga.ps1`) contra el RabbitMQ del contenedor:** 28/28 verificaciones (pago
  exitoso, rechazado, tardío con devolución, anulación y evento duplicado; colas y `.dlq` vacías).
- **Recorrido en el navegador contra el frontend de Nginx (http://localhost:8080):** 35/35 pasos.
  Incluye login, programar viaje, reservar, pagar en el simulador, boletos con QR, rechazo, vencimiento
  con pago tardío, ventanilla y consultas. El navegador solo contactó `localhost:8080` y `localhost:5000`.
- **Persistencia:** `docker compose down` y `up` conservan usuarios, viajes, ventas, boletos y devoluciones.
- **Pruebas automáticas contra el MariaDB 10.11 del contenedor:** 41/41.

## Sin Docker (desarrollo)

1. Encender MySQL en XAMPP (localhost:3306, root sin contraseña) y **RabbitMQ**
   (localhost:5672, `guest`/`guest`; consola web en http://localhost:15672 con el plugin
   `rabbitmq_management`). Se instala con el instalador de rabbitmq.com (requiere Erlang) o
   con Docker: `docker run -d -p 5672:5672 -p 15672:15672 rabbitmq:4-management`.
   Los servicios arrancan aunque RabbitMQ no esté: los eventos esperan en el outbox.
2. Crear las bases (cada script **borra y recrea** su base):
   ```
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_seguridad.sql
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_catalogo.sql
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_ventas.sql
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_pagos.sql
   ```
3. Ejecutar cada uno en su terminal:
   ```
   dotnet run --project src/Cosmos.Seguridad
   dotnet run --project src/Cosmos.Catalogo
   dotnet run --project src/Cosmos.Ventas
   dotnet run --project src/Cosmos.Pagos
   dotnet run --project src/Cosmos.Gateway
   dotnet run --project src/Cosmos.Reportes     # opcional: necesita MongoDB (ver abajo)
   ```
   El frontend usa **solo http://localhost:5000** (ver *Cosmos.Gateway* más abajo).
   Swagger (para desarrollo, directo a cada servicio): http://localhost:5001/swagger,
   :5002, :5003, :5004 y :5005 · Salud: `/health` en cada puerto, incluido el 5000.

   **Reportes sin Docker.** Usa `ConnectionStrings:Reportes` de su `appsettings.json`, que apunta al
   MongoDB del contenedor (`127.0.0.1:27018`, usuario `cosmos_reportes`). Lo más simple es levantar solo
   ese contenedor: `docker compose --profile reportes up -d mongodb`. Con un MongoDB instalado, cambie
   la cadena (p. ej. `mongodb://localhost:27017`).
4. Frontend (Node 20+; la primera vez `npm install`):
   ```
   cd frontend
   npm start          # http://localhost:4200
   ```
5. Pruebas (con MySQL encendido; no necesitan los servicios levantados ni RabbitMQ):
   ```
   dotnet test
   ```
6. Punta a punta del SAGA (los cinco procesos + RabbitMQ local; para el escenario de pago tardío,
   arrancar Ventas con `Reservas__MinutosExpiracion=1`):
   ```
   powershell -File scripts\e2e-saga.ps1 -RabbitPanel http://localhost:15672 -RabbitUsuario guest -RabbitClave guest
   ```

Al arrancar Seguridad, si la tabla `usuario` está vacía se crea el admin
(`admin` / `Admin123*`, configurable en `appsettings.json` → `SeedAdmin`).
Obtenga un token con `POST :5000/api/auth/login` y envíelo como
`Authorization: Bearer <token>` en el resto de las llamadas al 5000.

---

# Frontend (Angular 19, `frontend/`)

Dos partes: la administración (catálogo y seguridad) y el flujo completo de venta.

- **Solo el gateway.** La única dirección del backend es `configuracion.apiUrl` en
  `src/environments/environment.ts`, que se lee al arrancar de `/config.json` (en desarrollo,
  `public/config.json` con `http://localhost:5000`; en Docker lo escribe Nginx). Ningún componente arma
  URLs: los servicios usan `api('/api/...')`.
- **Sesión.** El login (`POST /api/auth/login`) guarda el JWT en `localStorage`. Un interceptor lo
  agrega a cada petición al gateway; si llega un **401** (token vencido o alterado) cierra la sesión
  y vuelve al login con el aviso "Su sesión expiró". La sesión también se cierra sola cuando vence el
  token. Un 403 no cierra la sesión: se muestra el mensaje.
- **Menú y guards por permiso, nunca por rol.** Cada pantalla se declara una vez en `app.routes.ts`
  con el permiso que exige (`data.permiso`) y cómo aparece en el menú (`data.menu`). El menú lateral
  filtra esa lista con el claim `permiso` del token, y `permisoGuard` usa el mismo dato: una opción
  oculta tampoco se abre escribiendo la URL (va a `/sin-acceso`). Si a un usuario le conceden
  CATALOGO_GESTIONAR, ve Catálogo aunque su rol se llame VENDEDOR. El backend vuelve a verificar
  cada permiso: el menú es comodidad, no seguridad.
- **Un servicio por recurso** (`core/services`): `CiudadesService`, `RutasService`, `BusesService`,
  `UsuariosService`… heredan el CRUD tipado de `RecursoApi<T, TCrear, TActualizar>` y agregan sus
  operaciones (plano del bus, roles del usuario, conceder / revocar accesos). Los componentes no usan
  HttpClient.
- **Errores del backend.** `mensajeDeError` muestra el `detail` que escribió el servicio (p. ej.
  "El tipo de servicio 'NORMAL' está en uso (1 bus(es), 18 tarifa(s))."), o los errores de
  validación por campo. Sin conexión: "No se pudo conectar con el servidor…".
- **Pantallas.** Catálogo: ciudades, rutas, horarios, tarifas, tipos de servicio, buses y editor del
  plano de asientos (grilla por piso, plantillas 2+2 / 2+1, renumerar, aviso de números repetidos).
  Seguridad: usuarios (con cambio de contraseña y roles), roles (con sus permisos), permisos, y la
  pantalla de **permisos sueltos** de un usuario (conceder / revocar en `rol_permiso_usuario`).
  Los listados tienen búsqueda (sin distinguir tildes) y paginación del lado del cliente, porque los
  endpoints devuelven la colección completa. Los formularios validan antes de enviar.
- **Reportes** (`/reportes`, permiso REPORTES_VER, sección Operación).
  - Cuatro pestañas: ventas por sucursal y vendedor, ocupación por ruta, ingresos por período y boletos
    anulados y reprogramados.
  - Filtros desde / hasta, por defecto el mes en curso. El primero agrega una sucursal opcional (con
    sugerencias) y el tercero la agrupación por día, semana o mes.
  - Tabla con fila de **Total**, y **Exportar CSV** con las mismas columnas que se ven en pantalla.
  - El CSV está pensado para Excel en español: BOM UTF-8, separador `;` y coma decimal.
- **Sucursal del usuario.** En el formulario de usuario la sucursal se elige de una lista (las activas
  de Catálogo > Sucursales). Es obligatoria si los roles elegidos dan `VENTAS_EFECTIVO`; para un pasajero
  es opcional. El listado la muestra junto al nombre, y la venta en ventanilla dice en qué sucursal
  se está cobrando (si el usuario no tiene, lo avisa y no deja confirmar el cobro).
- **Paradas de ruta.** El formulario de rutas tiene un editor de *paradas de paso* (localidad y minutos
  desde la salida). El listado de rutas y la búsqueda de viajes muestran "Pasa por …"; la búsqueda
  agrega la hora estimada de paso de cada parada.
- **Diseño propio** (`src/styles.scss`, sin librerías de UI). En pantallas angostas el menú pasa a
  panel deslizable y las tablas se muestran como tarjetas.

## Compra sin cuenta (invitado)

La pantalla de ingreso muestra a la derecha las **próximas salidas** (en el celular, debajo del
formulario). Al tocar una, el visitante pasa directo al plano de asientos de esa salida sin iniciar
sesión, y sigue el recorrido normal: pasajeros → pago con QR → boletos.

- `GET /api/salidas?cantidad=12` (Ventas, **público**): viajes programados con salida futura, los más
  próximos primero, con precio y asientos libres. Máximo 20. Para el precio, Ventas consulta
  `/api/tarifas/vigente` de Catálogo, que ahora acepta pedidos sin token *dentro de la red de Docker*;
  el gateway sigue pidiendo token para esa ruta.
- `POST /api/auth/invitado` (Seguridad, **público**): devuelve un JWT de **30 minutos**
  (`Jwt:InvitadoMinutos`) con `sub` **negativo y aleatorio** (no existe en la tabla `usuario`),
  `role` = `INVITADO` y solo `VENTAS_CREAR` y `PAGOS_REGISTRAR`. Ventas y Pagos ya comparan el dueño de
  cada reserva y pago con `sub`, así que un invitado solo ve lo suyo y no puede cobrar en efectivo,
  programar viajes ni ver ventas ajenas.
- **Límites contra el bloqueo de asientos:**
  - Seguridad da hasta **10 tokens de invitado por IP cada 10 minutos** (`Invitados:TokensPorIp`,
    `Invitados:VentanaMinutos`); después responde **429**. El gateway le pasa la IP del cliente en
    `X-Forwarded-For`.
  - Ventas: hasta **4 asientos** por reserva (`Reservas:MaxAsientosInvitado`), **una reserva pendiente
    a la vez** (409) y **correo del comprador obligatorio** (400). La reserva vence a los 15 minutos
    como cualquier otra.
- En la interfaz, la barra superior dice *Compra sin cuenta* y el botón *Iniciar sesión* cierra la
  sesión de invitado y vuelve al ingreso. El menú solo ofrece Inicio, Comprar pasajes y Mis boletos.

## Flujo de venta

| Pantalla | Ruta | Permiso |
|---|---|---|
| Programar viaje y listado de viajes (filtros por fecha, ruta y estado) | `/operacion/viajes` | VIAJES_PROGRAMAR |
| Buscar viaje → plano de asientos → datos de pasajeros → pago con QR → resultado | `/comprar/...` | VENTAS_CREAR (pago: PAGOS_REGISTRAR) |
| El mismo recorrido, cobrando en efectivo (sin QR, confirma directo) | `/ventanilla/...` | VENTAS_EFECTIVO |
| Mis boletos (historial del usuario) | `/consultas/mis-boletos` | VENTAS_CREAR |
| Ventas, detalle de una venta y anulación de boletos con motivo | `/consultas/ventas` | VENTAS_VER (anular: VENTAS_ANULAR) |

1. **Programar viaje.** Se elige ruta → horario (sus días de operación) → fecha → unidad. Al guardar
   se informa cuántos asientos quedaron habilitados (la copia del plano del bus).
2. **Buscar viaje.** Origen, destino y fecha; cada resultado muestra salida, llegada, duración, tipo
   de servicio, tarifa y asientos libres. La búsqueda vive en la URL (al volver del plano se conserva)
   y se **pagina en el backend**.
3. **Plano de asientos** (`plano-bus.component`). Dibuja el bus real: carrocería con frente y volante,
   y cada asiento en su **fila y columna** exactas de una grilla CSS (las celdas vacías son el
   pasillo). Los dos pisos se ven lado a lado en escritorio y como pestañas en el celular. Colores:
   libre, su selección, reservado y vendido, con leyenda y contadores; la ventana se marca con una
   franja. Solo los libres se pueden tocar (los demás son botones deshabilitados). Al elegir se ve
   cada asiento con su precio y el total (en el celular, en una barra fija abajo). Hasta 10 asientos.
   El plano se refresca solo cada 15 s y, si otro toma un asiento elegido, se quita y se avisa.
4. **Datos de los pasajeros.** Comprador por un lado (quien paga) y un formulario por asiento (quien
   viaja). "El comprador también viaja" copia sus datos al primer asiento. Valida que un documento no
   ocupe dos asientos.
5. **Reserva y pago.** Al reservar empieza la cuenta regresiva, calculada con los `segundosRestantes`
   del servidor (no con el reloj del navegador). La pantalla de pago muestra el QR, el monto, la
   referencia y el tiempo restante, y un enlace que abre el **simulador de pago en otra ventana**.
   Consulta el pago **cada 3 s** y se actualiza sola. El polling se detiene cuando el pago se
   resuelve, cuando la cuenta llega a 0 (con una última verificación por si se pagó al final) y al
   salir de la pantalla. Al confirmarse espera a que Ventas emita los boletos (evento asíncrono).
6. **Resultado.** Confirmado: los boletos con su código de verificación y su **QR**, descargables
   como PNG (dibujados en un canvas) o imprimibles / guardables como PDF. Rechazado: el motivo y que
   los asientos quedaron libres. Vencido: aviso y vuelta a la búsqueda; si el pago llegó tarde, se
   informa la devolución.
7. **Ventanilla.** El vendedor hace el mismo recorrido; en lugar del QR, la pantalla de cobro muestra
   el total y "Cobré en efectivo: confirmar la venta".
8. **Consultas.** Historial de boletos del usuario y listado de ventas, ambos **paginados en el
   backend**; detalle de la venta con sus boletos; anulación de los boletos elegidos con su motivo (si
   la venta se pagó con QR, Pagos registra la devolución con ese motivo).

Prueba del flujo en navegador (Edge sin ventana, los cinco servicios + RabbitMQ, reservas de 1
minuto): 35 pasos con tres usuarios.
- **Menús y acceso:** cada usuario ve solo sus opciones, y la pasajera que escribe `/ventanilla` a mano
  termina en `/sin-acceso`.
- **Programar:** "42 asientos habilitados", y el listado de viajes se pide paginado al backend.
- **Compra en celular (390 px):** búsqueda con tarifa y libres, plano sin scroll horizontal, selección
  con total, formularios por asiento y pago con la cuenta regresiva corriendo. En el simulador, en otra
  pestaña, se marca pagado; el pago se consultó cada **3,0 s** medidos, y la pantalla pasó sola a los
  2 boletos con QR. Después del resultado, **0 consultas** más, y el boleto se descargó como PNG.
- **Pago rechazado:** muestra el motivo y el asiento vuelve a quedar libre.
- **Reserva vencida:** al llegar a 00:00 la pantalla pasa sola a "La reserva expiró" y el polling se
  detiene. Si después se paga tarde, la pantalla informa la devolución de Bs 120.
- **Ventanilla:** cobro en efectivo con 2 boletos, sin QR.
- **Consultas:** "Mis boletos" paginado en el backend, ventas del admin (una con QR y otra en efectivo),
  y anulación que exige motivo. Pagos registró la devolución con ese motivo.
- **Red:** el navegador solo contactó `localhost:4200` y `localhost:5000`.

Prueba de la administración en navegador: 33 pasos, entre ellos login fallido
con el mensaje del backend, redirección a la URL pedida, menú del ADMIN, búsqueda y paginación,
validaciones, errores 409 del backend, alta de bus y de su plano, un usuario con rol CATALOGADOR que
ve solo Catálogo, la revocación de su permiso (deja de ver Catálogo y la URL lo manda a
`/sin-acceso`), un token con la firma alterada que termina en el login, la vista de celular sin
scroll horizontal, y que el navegador solo contacta `localhost:4200` y `localhost:5000`.

---

# Cosmos.Gateway (:5000)

API Gateway con Ocelot 24.1. Es la única puerta de entrada: el frontend Angular
nunca habla directamente con los microservicios.

| Prefijo | Servicio |
|---|---|
| /api/auth, /api/usuarios, /api/roles, /api/permisos | Seguridad :5001 |
| /api/departamentos, /api/ciudades, /api/rutas, /api/horarios, /api/tipos-servicio, /api/tarifas, /api/buses | Catálogo :5002 |
| /api/viajes, /api/reservas, /api/ventas, /api/boletos | Ventas :5003 |
| /api/pagos, /api/devoluciones | Pagos :5004 |
| /api/pasarela/callback, /pasarela-simulada/{id} (**públicas**, sin JWT) | Pagos :5004 |
| /api/reportes | Reportes :5005 (perfil `reportes` en Docker) |

- **Rutas** (`ocelot.json`): dos por recurso, `/api/<recurso>` (colección) y
  `/api/<recurso>/{id}` (elemento). Como `{id}` es el último segmento, también
  cubre las subrutas (`/api/buses/3/plano`, `/api/reservas/7/confirmar`…). El
  query string se reenvía (los reportes usan `?desde=&hasta=…`).
- **Autenticación, no autorización.** El gateway valida firma, emisor, audiencia
  y vencimiento del JWT (misma `Jwt:Key` que Seguridad) y responde **401** si el
  token falta, es inválido o está vencido. Rutas públicas: `POST /api/auth/login`, el
  callback de la pasarela (lo llama un servidor externo) y la pantalla de la pasarela simulada.
  Los permisos los sigue verificando cada microservicio (un VENDEDOR con token
  válido recibe 403 de Ventas al programar un viaje), así un servicio queda
  protegido aunque se le llame sin pasar por el gateway.
- **Token**: la cabecera `Authorization` se reenvía intacta al servicio de destino.
- **CORS**: solo en el gateway, para `http://localhost:4200`, cualquier método y
  cabecera. Los microservicios ya no habilitan CORS: el navegador no les habla, y
  si gateway y servicio agregaran `Access-Control-Allow-Origin` la cabecera saldría
  duplicada y el navegador rechazaría la respuesta.
- Ventas sigue llamando a Catálogo directamente (:5002): es una llamada entre
  servicios, no del frontend.

---

# Cosmos.Seguridad (:5001)

## Endpoints

| Método | Ruta | Acceso |
|---|---|---|
| POST | /api/auth/login | público (`usuario` = username o email) |
| GET | /api/auth/me | cualquier token válido |
| GET/POST | /api/usuarios | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/usuarios/{id} | SEGURIDAD_GESTIONAR (DELETE = baja lógica) |
| PUT | /api/usuarios/{id}/password | SEGURIDAD_GESTIONAR |
| PUT | /api/usuarios/{id}/roles | SEGURIDAD_GESTIONAR (reemplaza roles) |
| GET | /api/usuarios/{id}/accesos | SEGURIDAD_GESTIONAR (estado de cada permiso de sus roles) |
| POST | /api/usuarios/{id}/accesos/revocar | SEGURIDAD_GESTIONAR, body `{idRol, idPermiso}` |
| POST | /api/usuarios/{id}/accesos/conceder | SEGURIDAD_GESTIONAR, body `{idRol, idPermiso}` |
| POST | /api/usuarios/{id}/desbloquear | SEGURIDAD_GESTIONAR (quita el bloqueo por intentos fallidos) |
| GET/POST | /api/roles | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/roles/{id} | SEGURIDAD_GESTIONAR |
| PUT | /api/roles/{id}/permisos | SEGURIDAD_GESTIONAR (reemplaza permisos) |
| GET/POST | /api/permisos | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/permisos/{id} | SEGURIDAD_GESTIONAR |

## Bloqueo por intentos fallidos (HU08)

- Tras **3 intentos fallidos seguidos** la cuenta queda bloqueada **15 minutos**
  (`BloqueoCuenta:IntentosMaximos` y `BloqueoCuenta:MinutosBloqueo`). El tercer intento y cualquier
  inicio de sesión durante el bloqueo, incluso con la clave correcta, responden **423** con la hora en
  que vence.
- Un inicio de sesión correcto reinicia el contador. Un usuario inexistente recibe el mismo 401 que una
  clave incorrecta (no revela qué usuarios existen).
- El listado de usuarios trae `bloqueadoHasta`; la pantalla de usuarios muestra "Bloqueado hasta HH:mm"
  y el botón para desbloquear (`POST /api/usuarios/{id}/desbloquear`).

## Roles iniciales (uno por actor)

| Rol | Actor | Permisos |
|---|---|---|
| ADMIN | Administrador | todos (incluye PAGOS_GESTIONAR: pagos ajenos y devoluciones) |
| VENDEDOR | Encargado de Venta | CATALOGO_VER, VENTAS_CREAR, VENTAS_VER, VENTAS_EFECTIVO, PAGOS_REGISTRAR |
| DESPACHADOR | Encargado de Despachar | CATALOGO_VER, MANIFIESTO_VER, ABORDAJE_VERIFICAR |
| PASAJERO | Pasajero | CATALOGO_VER, VENTAS_CREAR, PAGOS_REGISTRAR |

## Modelo de roles y permisos

`rol_permiso` define qué permisos tiene cada rol; `rol_permiso_usuario` guarda,
por usuario, una fila por cada (rol, permiso) con su estado `concedido`. Por eso:

- Asignar un rol a un usuario inserta una fila por cada permiso del rol, concedida.
- **Revocar** un permiso a un usuario pone `concedido = 0` solo en su fila: el rol y
  los demás usuarios con ese rol no cambian. **Conceder** lo vuelve a 1. Ambas son
  idempotentes. La fila no se borra, así el usuario conserva el rol aunque se le
  revoquen todos sus permisos.
- Permisos efectivos (los del JWT) = filas concedidas de roles activos. Si un permiso
  llega por dos roles, revocarlo en uno no lo quita: hay que revocarlo en ambos.
- Reasignar roles conserva las revocaciones de los roles que se mantienen.
- Agregar un permiso a un rol lo concede a todos sus usuarios; quitarlo borra sus filas.
- Un administrador no puede revocarse a sí mismo SEGURIDAD_GESTIONAR.
- Los cambios se reflejan en el **próximo login**: un JWT ya emitido conserva sus
  permisos hasta que expira (`Jwt:ExpiraMinutos`).
- Un rol sin permisos no se puede asignar; un rol con usuarios no se puede borrar
  (se puede desactivar), y un permiso usado por algún rol tampoco.

## JWT

HS256, claims: `sub` (id_usuario), `email`, `username`, `nombre`, `role` (uno por rol),
`permiso` (uno por código) y `sucursal` (solo si el usuario tiene una).

**Sucursal.** `usuario.sucursal` (hasta 80 caracteres) es la terminal donde vende un usuario
de ventanilla.
- Es el **nombre** de una sucursal del catálogo (`GET /api/sucursales`). Seguridad guarda el nombre y no
  el id porque viaja en el token y Ventas lo copia en cada venta; por eso en Catálogo el nombre de una
  sucursal no se cambia y no se borra (se desactiva).
- Se carga al crear o editar el usuario y viaja en el claim `sucursal`.
- **Sin sucursal no se cobra en efectivo:** `POST /api/reservas/{id}/confirmar` responde 400 si el token no
  trae sucursal. El efectivo entra en una caja concreta, y el reporte por sucursal lo necesita. El admin
  que se crea al arrancar recibe `Terminal Santa Cruz` (configurable con `SeedAdmin:Sucursal`).
- Ventas la copia en la reserva y en la venta. Así el reporte agrupa por la sucursal *del momento de la
  venta*, aunque después el vendedor cambie de terminal.
- Las ventas sin sucursal (compras en línea) se informan como "En línea". `Jwt:Key`, `Issuer` y `Audience` deben ser idénticos en
el gateway y en cada microservicio que valide tokens (Catálogo, Ventas).
**Cambie `Jwt:Key` antes de desplegar, en todos los `appsettings.json` a la vez.**

---

# Cosmos.Catalogo (:5002)

Todas las rutas exigen un JWT válido. Las consultas (GET) quedan abiertas a cualquier
usuario autenticado; las escrituras (POST/PUT/DELETE) exigen `CATALOGO_GESTIONAR`.

| Recurso | Rutas | Filtros GET |
|---|---|---|
| Departamentos | /api/departamentos, /{id} | |
| Ciudades | /api/ciudades, /{id} | `idDepartamento` |
| Rutas | /api/rutas, /{id} | `idOrigen`, `idDestino` |
| Horarios | /api/horarios, /{id} | `idRuta` |
| Tipos de servicio | /api/tipos-servicio, /{id} | |
| Tarifas | /api/tarifas, /{id} | `idRuta`, `idTipoServicio` |
| Buses | /api/buses, /{id} | `idTipoServicio` |
| Plano de un bus | PUT /api/buses/{id}/plano (crea o reemplaza) | |

## Endpoints para Ventas

| Método | Ruta | Devuelve |
|---|---|---|
| GET | /api/tarifas/vigente?idRuta=&idTipoServicio=&fecha= | La tarifa cuyo período contiene `fecha` (yyyy-MM-dd, por defecto hoy). 404 si no hay o la ruta está inactiva. |
| GET | /api/buses/{id}/plano | Bus, su tipo de servicio, pisos y todos los asientos (número, piso, fila, columna, VENTANA/PASILLO). |

Precio de un asiento = tarifa vigente de (ruta, **tipo de servicio del bus**).
El asiento no tiene tipo ni precio propio, porque cada bus tiene un solo tipo.

## Reglas

- Una ruta no puede tener la misma ciudad de origen y destino (400; además, CHECK en la base).
- Los viajes son interdepartamentales: origen y destino deben estar en departamentos
  distintos (400). El formulario de rutas solo ofrece como destino ciudades de otro
  departamento que todavía no tengan ruta desde el origen elegido.
- Un tramo origen→destino es único; ida y vuelta son dos rutas.
- **Paradas de paso** (`ruta_parada`): informativas, se vende de punta a punta. Cada una tiene nombre y
  minutos desde la salida; se ordenan por los minutos (`orden` lo asigna el servicio). Hasta 15 por
  ruta, nombres sin repetir (sin distinguir mayúsculas), distintos del origen y el destino, y minutos
  distintos entre 1 y el tiempo de la ruta menos uno (400). Si se acorta el viaje y una parada queda
  fuera, también 400. Van dentro de la ruta: `GET /api/rutas` las devuelve y `PUT` las reemplaza; si el
  `PUT` no trae `paradas`, se conservan (para clientes que no las conocen).
- **Sucursales** (`/api/sucursales`): terminal u oficina de venta, con ciudad y dirección opcional.
  Cualquier usuario autenticado las lista (`?soloActivas=true` para las asignables); crear y editar
  exige `CATALOGO_GESTIONAR`. El nombre es único y **no se cambia** (400): los usuarios y las ventas
  guardan el nombre. No hay `DELETE`: se desactivan. Una ciudad con sucursales no se puede borrar (409).
- No se puede eliminar (409): un departamento con ciudades, una ciudad usada por rutas,
  una ruta con horarios o tarifas (desactívela con `activo: false`), ni un tipo de servicio
  usado por buses o tarifas.
- Los períodos de tarifa de una misma ruta y tipo no pueden solaparse. Para cambiar un
  precio, cierre la vigencia de la tarifa actual (`vigenteHasta`) y cree la nueva.
- Horario: `dias` usa LUN, MAR, MIE, JUE, VIE, SAB, DOM. Si la llegada es menor que la
  salida, se entiende que el bus llega al día siguiente (`llegaDiaSiguiente`).
- Plano: los asientos que conservan número y posición mantienen su `idAsiento`. Un
  asiento que cambia de posición se reemplaza. Ventas debería guardar (idBus, número de
  asiento) y no depender solo del `idAsiento`.
- **Bus: la baja es siempre lógica.** `DELETE /api/buses/{id}` solo lo marca inactivo
  (`activo = false`) y conserva su plano; nunca se elimina la fila. Se reactiva con PUT
  `activo: true`. Catálogo **no** consulta a Ventas si el bus está en uso: eso invertiría la
  dependencia (Ventas → Catálogo) y acoplaría los servicios en círculo. En su lugar, Ventas no
  acepta buses inactivos para viajes nuevos, y los viajes ya programados no se ven afectados
  porque copiaron el plano al crearse. Como la fila del bus sigue existiendo, su tipo de
  servicio sigue "en uso" y no puede borrarse.

## Bases ya creadas: migración del 2026-12-02

Las tablas `sucursal` y `ruta_parada` están en `db/db_cosmos_catalogo.sql` para bases nuevas. Para una
base que ya existe (XAMPP o el volumen de Docker), sin perder datos:

```powershell
# Docker
Get-Content db\migraciones\2026-12-02_sucursales_paradas.sql | docker compose exec -T mariadb sh -c 'mariadb -uroot -p"$MARIADB_ROOT_PASSWORD" --default-character-set=utf8mb4'
# XAMPP
Get-Content db\migraciones\2026-12-02_sucursales_paradas.sql | mysql -uroot --default-character-set=utf8mb4
```

Se puede ejecutar más de una vez: no duplica tablas ni datos. Carga una sucursal por ciudad
(`Terminal Santa Cruz`, `Terminal Cochabamba`, …) y paradas aproximadas en algunas rutas.
Después, asigne una sucursal a cada vendedor en Seguridad > Usuarios y que vuelva a iniciar sesión.

## Datos de prueba

Ciudades reales de la red (Santa Cruz de la Sierra, Cochabamba, La Paz, Potosí,
Trinidad, Yacuiba): 16 rutas (8 tramos de ida y vuelta), 27 horarios, tarifas NORMAL,
SEMICAMA y CAMA vigentes desde 2026-07-01 (más un histórico Santa Cruz↔Cochabamba de
2026-01-01 a 2026-06-30), y 3 buses: 101 CAMA doble piso 2+1 (42 asientos), 205 SEMICAMA
2+2 (44) y 310 NORMAL 2+2 (48).
**Distancias, tiempos, horarios y precios son aproximados**, no datos oficiales de
Flota Cosmos: reemplácelos antes de la presentación.

---

# Cosmos.Ventas (:5003)

| Método | Ruta | Acceso |
|---|---|---|
| POST | /api/viajes `{idHorario, idBus, fechaSalida}` | VIAJES_PROGRAMAR |
| GET | /api/viajes?idOrigen=&idDestino=&fecha=&pagina=&tamano= | autenticado. Viajes PROGRAMADOS con salida futura, con la **tarifa vigente** y los asientos libres. **Paginado en la base** |
| GET | /api/viajes/gestion?desde=&hasta=&idRuta=&estado=&pagina=&tamano= | VIAJES_PROGRAMAR. Todos los viajes, paginados en la base |
| GET | /api/viajes/{id} | autenticado (con la tarifa vigente) |
| GET | /api/viajes/{id}/asientos | autenticado (piso, fila, columna, ubicación y estado LIBRE / RESERVADO / VENDIDO de cada asiento) |
| POST | /api/reservas `{idViaje, cliente, asientos:[{numero, pasajero}]}` | VENTAS_CREAR |
| GET | /api/reservas/{id} | quien reservó, o VENTAS_VER. Incluye `segundosRestantes` (reloj del servidor); si ya venció, la marca EXPIRADA en ese momento |
| DELETE | /api/reservas/{id} (cancelar) | quien reservó, o VENTAS_ANULAR |
| POST | /api/reservas/{id}/confirmar | **VENTAS_EFECTIVO** (venta en ventanilla, cobro en efectivo) |
| GET | /api/ventas?desde=&hasta=&estado=&q=&pagina=&tamano= | las propias; con VENTAS_VER, todas. `q`: documento o nombre del cliente, o código de boleto. **Paginado en la base** |
| GET | /api/ventas/{id} | quien vendió, o VENTAS_VER. Cada boleto trae su **QR** (código de verificación) |
| POST | /api/ventas/{id}/anular `{motivo, idBoletos?}` | VENTAS_ANULAR. El **motivo** es obligatorio y queda en cada boleto (sin idBoletos: todos los vigentes) |
| GET | /api/boletos?estado=&proximos=&pagina=&tamano= | historial de boletos de las compras del usuario. **Paginado en la base** |
| POST | /api/boletos/{id}/reprogramar `{idViaje, numeroAsiento, motivo}` | VENTAS_ANULAR. Traslada el boleto a otro viaje (ver *Reprogramación*) |
| GET | /api/clientes?q=&documento=&pagina=&tamano= | CLIENTES_GESTIONAR. `q`: documento, nombre, teléfono o correo; `documento`: coincidencia exacta. Cada cliente con su resumen de compras. **Paginado en la base** |
| GET | /api/clientes/{id} | CLIENTES_GESTIONAR |
| POST / PUT | /api/clientes, /api/clientes/{id} `{documento, nombres, apellidos, telefono?, email?, fechaNacimiento?}` | CLIENTES_GESTIONAR (ver *Gestión de clientes*) |
| DELETE | /api/clientes/{id} | CLIENTES_GESTIONAR. Solo si no tiene reservas ni compras (si no, 409) |

`GET /api/ventas` acepta además `idCliente` (las compras de un cliente, para su ficha).

Permisos (los emite Cosmos.Seguridad): `VIAJES_PROGRAMAR` programar viajes, `VENTAS_CREAR`
vender boletos, `VENTAS_VER` ver ventas y reservas ajenas, `VENTAS_ANULAR` anular boletos y
cancelar reservas ajenas, `VENTAS_EFECTIVO` cobrar en ventanilla y confirmar sin pasar por Pagos
(antes se decidía por el nombre del rol), `CLIENTES_GESTIONAR` gestionar clientes. En los datos iniciales
solo ADMIN tiene `VIAJES_PROGRAMAR` y `VENTAS_ANULAR`; ADMIN y VENDEDOR tienen `VENTAS_EFECTIVO` y
`CLIENTES_GESTIONAR`. Se pueden asignar a otros roles desde Seguridad.

**Gestión de clientes.** El cliente es quien compra (puede no viajar). Al reservar, Ventas ya lo registra o
actualiza por su documento; la pantalla **Venta > Clientes** sirve para buscarlo, corregir sus datos,
registrarlo antes de su primera compra y ver sus compras.
- El documento (CI o NIT, 4 a 20 letras, números o guiones) es único y se guarda en mayúsculas; el correo, en
  minúsculas. Si dos altas del mismo documento llegan a la vez, el índice único deja pasar una y la otra
  recibe 409.
- Corregir el documento no rompe la historia: las ventas apuntan al cliente por su id.
- **Quién actualiza al cliente al reservar.** Con `CLIENTES_GESTIONAR` (vendedor, admin), la reserva reemplaza
  el nombre y el contacto del cliente registrado con ese documento. Sin el permiso (invitado o pasajero), lo
  registrado manda: solo se completan teléfono o correo vacíos. Así nadie que reserve con un CI ajeno cambia
  el nombre o el correo de otra persona, adonde Notificaciones envía sus boletos y anulaciones.
- **Fecha de nacimiento y edad.** La fecha es opcional (no futura, hasta 120 años). La edad no se guarda,
  porque cambia con el tiempo: Ventas la calcula al consultar (`edad` en la ficha) y resta un año si todavía
  no llegó el cumpleaños. La reserva no envía la fecha, así que comprar no la borra. Para exigirla (por
  ejemplo, edad mínima del comprador) basta una validación en `ClienteService` y el campo obligatorio en la
  pantalla.
- Un cliente con reservas o compras no se elimina (409), para no perder su historia.
- En la venta, con `CLIENTES_GESTIONAR`, al escribir el CI o NIT de un cliente ya registrado se completan
  sus datos vacíos. Un pasajero no tiene el permiso: no puede consultar los datos de otros compradores.

Las listas que crecen sin límite (búsqueda de viajes, ventas, boletos) se paginan en la base
(`COUNT` + `OFFSET/LIMIT`) y responden `{items, total, pagina, tamano, paginas}`; el tamaño máximo es
50. Los catálogos, que son chicos, devuelven la colección completa.

**Anulación:** solo antes de la salida del viaje. Bloquea la venta y luego los asientos
(`FOR UPDATE`), pasa los boletos a ANULADO (con fecha y usuario) y devuelve sus asientos a LIBRE.
La venta queda ANULADA cuando ya no le quedan boletos vigentes. El boleto anulado sale del índice
único (su `numero_vigente` pasa a NULL), así que el asiento puede volver a venderse. En la misma transacción
se publica `venta.boletos-anulados`:
- si la venta se cobró por Pagos (`idPago`), Pagos registra la devolución de esos boletos (ver *SAGA*);
- si fue en efectivo (`idPago` nulo), el dinero se devuelve en caja y Pagos ignora el evento, que igual
  sirve a Reportes.

**Eventos para Reportes.** Además de los del SAGA, Ventas publica por el mismo outbox:
- `viaje.programado`, al programar un viaje, con su capacidad;
- `venta.boletos-emitidos`, al emitir una venta (en efectivo o por pago), con el canal, el vendedor, la
  sucursal, el cliente, el viaje y cada boleto.

**Reprogramación (HU32):** traslada un boleto VIGENTE a otro viaje **de la misma ruta y del mismo tipo de
servicio** (así el precio no cambia: no hay cobro ni devolución y Pagos no interviene).
- Ambos viajes deben estar PROGRAMADOS y sin salir; el asiento nuevo, LIBRE; el pasajero no puede tener
  ya un boleto vigente en el viaje nuevo. Exige motivo (5 a 200 caracteres).
- El boleto original pasa a **REPROGRAMADO** (fecha, usuario y motivo), sale del índice único y libera su
  asiento. Se emite un boleto **nuevo** en la misma venta, con nuevo código y QR, que apunta al original
  (`id_boleto_origen`).
- Bloquea la venta y luego los dos asientos en una sola consulta ordenada por id, como la anulación.
  `uq_boleto_origen` impide reprogramar dos veces el mismo boleto, aunque lleguen dos pedidos a la vez.
- Se anula el boleto nuevo, no el reprogramado (409). En la misma transacción se publica
  `venta.boleto-reprogramado` para Reportes.
- En el detalle de la venta (`/consultas/ventas/{id}`), con VENTAS_ANULAR: elegir boleto, fecha, viaje
  (solo los de la misma ruta y tipo) y asiento libre.

## Relación con Catálogo

Ventas llama a Catálogo con un cliente tipado de **HttpClientFactory** (`Clients/CatalogoClient.cs`),
reenviando el JWT del usuario. Si Catálogo no responde, Ventas devuelve 503.

- **Al programar** un viaje: lee horario, ruta, bus y plano, valida (horario y ruta activos,
  el horario opera ese día, el bus no está en otro viaje que se cruce, no existe ya el viaje de
  ese horario y fecha) y **copia** cada asiento a `viaje_asiento`. Después el viaje no vuelve a
  consultar Catálogo: su plano, búsqueda y venta funcionan aunque Catálogo esté caído.
- **Al reservar**: pide la tarifa vigente de (ruta, tipo de servicio del bus) a la fecha de hoy y
  guarda el precio en `reserva_asiento`. La confirmación lo copia a `boleto.precio`. Se cotiza
  al reservar y no al confirmar para que el monto que Pagos cobre sea exactamente el del boleto.

## Flujo de venta

1. **Reservar** (`POST /api/reservas`): bloquea los asientos 15 minutos (`Reservas:MinutosExpiracion`).
   El cliente (quien compra) y los pasajeros (quienes viajan) pueden ser personas distintas.
   Un pasajero no puede tener dos asientos en el mismo viaje.
2. **Confirmar** (`IConfirmacionVentaService`): crea la venta y un boleto por asiento. Es
   independiente de HTTP y tiene dos entradas sobre la misma lógica:
   - `ConfirmarAsync`: `POST /api/reservas/{id}/confirmar`, venta en ventanilla (origen `DIRECTA`).
     Un PASAJERO no puede usarla: debe pagar por Pagos.
   - `ConfirmarPorPagoAsync`: la llama el consumidor de `pago.confirmado` (origen `PAGOS`, guarda
     `venta.id_pago`). Si la venta ya no puede emitirse, registra `venta.fallida` (ver *SAGA*).

   Es **idempotente**: confirmar dos veces la misma reserva, o recibir dos veces el mismo
   `pago.confirmado`, devuelve la misma venta sin duplicar boletos.

## Control de concurrencia

**Barrera 1 (código):** reservar y confirmar abren una transacción y bloquean las filas de
`viaje_asiento` con `SELECT ... FOR UPDATE` antes de cambiar su estado. Si dos vendedores piden el
mismo asiento a la vez, el segundo espera al COMMIT del primero, lee el asiento ya RESERVADO y recibe
409. Los asientos se bloquean ordenados (por número o id) y siempre después de la reserva, para que
dos operaciones no se interbloqueen.

**Barrera 2 (motor):** `boleto` tiene la columna generada
`numero_vigente = IF(estado = 'VIGENTE', numero_asiento, NULL)` y el índice
`UNIQUE (id_viaje, numero_vigente)`. MySQL no tiene índices parciales; como los NULL no chocan en un
UNIQUE, solo los boletos vigentes compiten. Aunque un error de código o un script se saltara la
barrera 1, el motor rechaza el segundo boleto vigente del asiento. `venta.id_reserva` también es UNIQUE.

## Expiración de reservas

- `ExpiracionReservasWorker` (BackgroundService) corre cada 30 s (`Reservas:IntervaloLimpiezaSegundos`),
  marca EXPIRADAS las reservas vencidas y devuelve sus asientos a LIBRE.
- Si el proceso estuviera detenido: `GET /api/viajes/{id}/asientos` libera antes las vencidas de ese
  viaje, la búsqueda cuenta como libres los asientos de reservas vencidas, una reserva nueva puede
  tomar un asiento cuya reserva venció, y confirmar una reserva vencida responde 409.

## Pruebas (`tests/Cosmos.Ventas.Tests`)

Levantan Ventas en memoria (WebApplicationFactory) contra MySQL real, en la base
`db_cosmos_ventas_test` creada con el mismo script. Catálogo se reemplaza por un doble en memoria.

- 20 vendedores reservan el mismo asiento a la vez → exactamente 1 recibe 201 y 19 reciben 409.
- Reservas cruzadas (1,2) y (2,1) a la vez → una gana, ninguna termina en interbloqueo (500).
- 10 confirmaciones simultáneas de la misma reserva → una sola venta y un solo boleto.
- INSERT directo de un segundo boleto vigente → MySQL lo rechaza con `uq_boleto_asiento_vigente`.
- La tarifa cambia entre la reserva y la confirmación → el boleto conserva el precio cotizado.
- Reserva vencida → el asiento aparece LIBRE, la reserva queda EXPIRADA y otro puede reservarlo.
- Un PASAJERO no puede confirmar sin pagar → 403.
- Anular libera el asiento y permite venderlo otra vez (boletos ANULADO + VIGENTE del mismo asiento).
- Programar viajes exige VIAJES_PROGRAMAR; CATALOGO_GESTIONAR ya no alcanza → 403.
- Bus dado de baja en Catálogo → no se aceptan viajes nuevos con él; sus viajes ya programados siguen vendiendo.

Si se quita el `FOR UPDATE`, la primera prueba falla: dos vendedores obtienen el mismo asiento.

Eventos del SAGA (`EventosPagoTests`; los manejadores se invocan igual que desde el consumidor):

- `pago.confirmado` emite la venta (origen PAGOS); el mismo evento tres veces → 1 venta, sin boletos de más.
- 10 entregas simultáneas del mismo `pago.confirmado` → una sola venta.
- `pago.confirmado` de una reserva expirada → sin venta, reserva EXPIRADA, asientos libres y `venta.fallida` en el outbox.
- Monto distinto del total, o reserva ya vendida en ventanilla → `venta.fallida` (se devuelve el pago sobrante).
- `pago.rechazado` → reserva CANCELADA y asientos libres; repetido, no falla.
- Anular boletos → `venta.boletos-anulados` con su importe y el pago; en una venta de ventanilla, con `idPago` nulo.
- Confirmar una venta → `venta.boletos-emitidos` con canal, vendedor, sucursal, datos del viaje y cada boleto.
- Programar un viaje → `viaje.programado` con su capacidad.

Consultas (`ConsultasTests`):

- La búsqueda de viajes pagina en la base (páginas sin repetir, tamaño limitado a 50) e incluye la tarifa vigente.
- `/api/viajes/gestion` exige VIAJES_PROGRAMAR y filtra por fecha y estado.
- Cada vendedor ve sus ventas; con VENTAS_VER se ven todas (búsqueda por código de boleto).
- El historial de boletos es del usuario y se pagina.
- Anular sin motivo → 400 con "Indique el motivo de la anulación."; el motivo queda en cada boleto.
- La venta trae el QR de cada boleto; la reserva informa sus segundos restantes.
- Consultar una reserva vencida la marca EXPIRADA aunque el proceso en segundo plano no haya pasado.
- Confirmar en ventanilla exige VENTAS_EFECTIVO, no el nombre del rol (un rol "CAJERO" con el permiso puede).

Gestión de clientes (`ClientesTests`):

- Alta (documento en mayúsculas, correo en minúsculas), búsqueda por texto y por documento exacto, edición;
  documento repetido al crear o al editar → 409; documento inválido → 400.
- La ficha resume las compras (cantidad, total, última); `/api/ventas?idCliente=` lista las suyas; un cliente con
  compras no se elimina (409) y uno sin compras sí.
- Sin `CLIENTES_GESTIONAR` → 403, aunque el rol se llame VENDEDOR; un PASAJERO tampoco entra.
- La edad se calcula desde la fecha de nacimiento (29 si cumple 30 mañana); fecha futura o de más de 120 años → 400;
  reservar con el mismo documento no borra la fecha.
- 8 altas simultáneas del mismo documento → 1 cliente (201) y 7 conflictos (409).

---

# Cosmos.Pagos (:5004)

| Método | Ruta | Acceso |
|---|---|---|
| POST | /api/pagos `{idReserva}` | PAGOS_REGISTRAR. Devuelve el QR (201); si la reserva ya tenía un cobro pendiente, ese mismo (200) |
| GET | /api/pagos/{id} | dueño o PAGOS_GESTIONAR. Consulta periódica del frontend: si el pago todavía espera, verifica con la pasarela |
| GET | /api/pagos?idReserva=&estado= | los propios; con PAGOS_GESTIONAR, todos |
| GET | /api/devoluciones?estado=&idPago=, /api/devoluciones/{id} | PAGOS_GESTIONAR |
| POST | /api/devoluciones/{id}/procesar | PAGOS_GESTIONAR (el dinero ya se reintegró) |
| GET/POST | /api/pasarela/callback?transaction_id=&identificador= | **público**: aviso de la pasarela |
| GET/POST | /pasarela-simulada/{idTransaccion}, .../pagar, .../rechazar | **público**: pantalla de la pasarela simulada |

**Estados del pago:**

| Estado | Significado | Evento |
|---|---|---|
| PENDIENTE | esperando que se pague el QR | — |
| CONFIRMADO | la pasarela acreditó el monto cobrado | `pago.confirmado` |
| RECHAZADO | la pasarela lo rechazó, o acreditó otro monto | `pago.rechazado` |
| VENCIDO | la reserva expiró sin pago (todavía puede acreditarse tarde) | — (Ventas libera sola) |
| DEVUELTO | se registraron devoluciones por todo lo acreditado | — |
| ERROR | no se pudo generar el cobro; se puede volver a pedir | — |

## La pasarela

`IPasarelaPago` tiene dos operaciones: **generar un cobro** y **verificar su estado**. Controladores y
servicios solo conocen la interfaz; la implementación se elige con **`Pasarela:Proveedor`**:

| `Pasarela:Proveedor` | Qué usa | Para qué |
|---|---|---|
| `Simulada` (**por defecto**) | `PasarelaSimulada`, dentro de Pagos | Desarrollo, demostración, pruebas automáticas y e2e: no necesita internet ni credenciales |
| `Libelula` | `PasarelaLibelula`, la API de Libélula | Cobros reales (ambiente de testing o de producción de Libélula) |

**`PasarelaSimulada`.**
- Guarda sus transacciones en `pasarela_simulada_transaccion`, como lo haría una pasarela externa de su lado.
- Genera un **QR real** (QRCoder, PNG) con la URL de pago, la referencia y el monto.
- Su pantalla (`/pasarela-simulada/{id}`, por el gateway) dice "Pasarela SIMULADA" y permite marcar el
  pago como **exitoso** (opcionalmente por otro monto) o **rechazado**. Al hacerlo avisa al callback
  igual que Libélula.

**`PasarelaLibelula`**, según la guía de integración de Libélula (v2.7):
- **Registrar la deuda:** `POST {BaseUrl}rest/deuda/registrar` con:
  - `appkey`;
  - `identificador`: la referencia del cobro, `CSM-PAG-…`;
  - `callback_url`, `url_retorno` y `moneda: "BOB"`;
  - los datos del cliente;
  - `lineas_detalle_deuda`: una línea por asiento con `concepto` (ruta, salida y asiento), `cantidad`,
    `costo_unitario` y `descuento_unitario`.
- **Lo que se guarda en el pago:** de la respuesta, `id_transaccion`, `url_pasarela_pagos`,
  `qr_simple_url` y `codigo_recaudacion`.
- **El QR:** la pantalla de pago muestra el **`qr_simple_url` de Libélula**, no un QR generado
  localmente. El enlace "Pagar con tarjeta u otro medio" abre `url_pasarela_pagos`. Con Libélula no
  aparece nada que diga "simulador", y la pantalla `/pasarela-simulada` responde 404.
- **El aviso (callback):** Libélula hace un `GET` al `callback_url` agregando `?transaction_id=…`. Como
  la guía no manda el identificador, Pagos lo incluye en el `callback_url` al registrar la deuda
  (`…/api/pasarela/callback?identificador=CSM-PAG-…`). Así llegan los dos.
  En producción (probado el 25/11/2026 con un pago real) Libélula manda en `transaction_id` **el
  identificador de la deuda** (`CSM-PAG-…`), no el `id_transaccion` que devolvió al registrarla. Pagos
  acepta cualquiera de los dos.
- **La verificación:** usa **CONSULTAR PAGOS** (`POST rest/deuda/consultar_pagos`, con `appkey`,
  `fecha_inicial` y `fecha_final`), el servicio de consulta que documenta la guía. Pide los pagos desde
  un día antes del registro hasta mañana y busca el que tenga **ese identificador y ese
  `id_transaccion`**. Si no está, el pago sigue pendiente.

### Configurar Libélula

1. **La appkey** la entrega Libélula. Se lee **solo** de la variable de entorno **`LIBELULA_APPKEY`**: no
   está en ningún `appsettings.json` ni en ningún archivo del repositorio, y `.env` está en `.gitignore`.
   Si el proveedor es `Libelula` y falta la variable, Pagos no arranca.
   - Con Docker, en el `.env`:
     ```
     PASARELA_PROVEEDOR=Libelula
     LIBELULA_APPKEY=<la appkey de Libélula>
     PASARELA_CALLBACK_URL=https://<dirección pública>/api/pasarela/callback
     ```
     y `docker compose up -d pagos`. `docker-compose.yml` toma `LIBELULA_APPKEY` del entorno; no la escribe.
   - Sin Docker (PowerShell, en la terminal donde se arranca Pagos):
     ```powershell
     $env:LIBELULA_APPKEY = "<la appkey>"
     $env:Pasarela__Proveedor = "Libelula"
     $env:Pasarela__CallbackUrl = "https://<dirección pública>/api/pasarela/callback"
     dotnet run --project src/Cosmos.Pagos
     ```
2. **La URL base** es configurable (`Pasarela:Libelula:BaseUrl`; en Docker, `LIBELULA_URL_BASE`). Por
   defecto apunta al **ambiente de testing** de Libélula, `http://www.todotix.com:10888/`; producción es
   `https://api.todotix.com/`.
3. **El callback necesita una URL pública.** Libélula avisa desde internet, así que `localhost` o
   `http://gateway:8080` no le sirven:
   - en un servidor, la dirección pública del gateway (`https://api.flotacosmos.bo/api/pasarela/callback`);
   - en desarrollo, un túnel hacia el gateway, por ejemplo `ngrok http 5000` o
     `cloudflared tunnel --url http://localhost:5000`, y usar la URL `https://…` que entrega.

   Si la dirección no es pública, Pagos lo advierte al arrancar. El pago igual se acredita cuando la
   pantalla de pago consulta el estado (cada 3 s), porque esa consulta también verifica con Libélula. Lo
   que se pierde es el aviso cuando el cliente cierra la pantalla antes.
4. **Volver al simulador:** `PASARELA_PROVEEDOR=Simulada`, o borrar la variable, y
   `docker compose up -d pagos`. Las pruebas automáticas y los e2e usan siempre el simulador.

### El callback no se cree

`GET|POST /api/pasarela/callback?identificador=…&transaction_id=…` es público y cualquiera puede llamarlo.
1. El **identificador** tiene que ser un cobro de Pagos. Si no vino, se busca el cobro por la
   transacción.
2. El **`transaction_id`** tiene que ser de ese cobro: el que devolvió la pasarela al registrarlo o
   el propio identificador, que es lo que manda Libélula.
3. Si el cobro **ya está resuelto** (aviso repetido), no se hace nada y se responde su estado.
4. Recién entonces se **consulta a la pasarela**. Solo se acredita si informa el pago de esa
   transacción **por el mismo monto**. Si informa otro monto, el pago queda RECHAZADO (Ventas libera
   los asientos) y se registra la devolución `MONTO_INCORRECTO`.

Un aviso que falla 1 o 2 se registra en el log (`Aviso de pasarela DESCARTADO (motivo): identificador,
transaction_id, remitente`) y se responde **200 con estado `DESCARTADO`**: reintentarlo no lo volvería
válido. Nunca acredita.

Con el pago acreditado, el resto no cambia: `pago.confirmado` sale por el outbox, Ventas emite los
boletos y Reportes los registra.

## Seguridad del cobro

- **El monto nunca viene del cliente.** El body es solo `{idReserva}`; un campo `monto` se ignora.
  Pagos pide la reserva a Ventas (`GET /api/reservas/{id}`) con HttpClientFactory, **reenviando el JWT**
  del usuario, así Ventas solo la entrega a su dueño o a quien tenga VENTAS_VER. Se cobra su `total`.
  Además se comprueba que la reserva esté PENDIENTE, que no venza en menos de 30 s y que la suma de las
  líneas coincida con el total.
- **No se confía en el aviso de pago.** El callback es público y cualquiera podría llamarlo. Solo sirve
  para identificar el pago: Pagos vuelve a preguntar a la pasarela si la transacción está acreditada y
  **por qué monto**. Si el monto acreditado no es el cobrado, el pago queda RECHAZADO y se registra la
  devolución de lo que haya entrado (`MONTO_INCORRECTO`).
- **Un pago, un evento.** El aviso y la consulta periódica pueden llegar a la vez. La verificación
  bloquea el pago (`SELECT ... FOR UPDATE`) y solo el primero cambia el estado y publica.
- **Un cobro por reserva.** `UNIQUE(reserva_activa)` sobre una columna generada, igual que en los
  boletos de Ventas: dos pedidos simultáneos de la misma reserva producen un solo pago y un solo QR.

## Pruebas (`tests/Cosmos.Pagos.Tests`)

Contra MySQL real (`db_cosmos_pagos_test`) y con la pasarela simulada real; Ventas se reemplaza por un
doble. El aviso que manda la pantalla simulada entra al mismo servidor de pruebas.

- El cliente manda `monto: 1` → se cobra el total que informa Ventas.
- Reserva ajena → 403; confirmada o vencida → 409; inexistente → 404; sin token → 401.
- 10 pedidos de cobro simultáneos de la misma reserva → 1 pago y 1 transacción en la pasarela.
- Aviso falso, con `transaction_id` inventado → el pago sigue PENDIENTE y no se publica nada.
- Pago exitoso + 10 avisos y consultas simultáneos → CONFIRMADO y **un solo** `pago.confirmado`.
- Rechazo → `pago.rechazado`. Monto acreditado distinto → RECHAZADO + devolución `MONTO_INCORRECTO`.
- Pago tardío: VENCIDO → se paga igual → CONFIRMADO → `venta.fallida` dos veces → **una** devolución, pago DEVUELTO.
- Anulaciones parciales → devoluciones parciales, idempotentes y que no superan lo acreditado.
- Anulación de una venta en efectivo (`idPago` nulo) → ninguna devolución.
- El publicador puede leer el outbox con EF.
- `PasarelaLibelula` con un HTTP falso: el JSON enviado respeta el contrato, el `callback_url` lleva el
  identificador y CONSULTAR PAGOS se interpreta bien (solo cuenta el pago con ese identificador y esa transacción).
- **Libélula de punta a punta, contra su API simulada en memoria** (`LibelulaCallbackTests`, sin red: la
  API falsa rechaza cualquier otro host). Pagos corre con `Pasarela:Proveedor = Libelula`:
  - **Registro exitoso:** se envían la referencia `CSM-PAG-…`, BOB, el callback con el identificador y un
    renglón por asiento. Se guardan `id_transaccion`, `url_pasarela_pagos`, `codigo_recaudacion` y
    `qr_simple_url`, que es el QR que recibe el frontend. `/pasarela-simulada` da 404.
  - **Callback válido:** antes del pago no acredita; después, consulta CONSULTAR PAGOS y acredita, con un
    `pago.confirmado` por el monto.
  - **Identificador inexistente** (o transacción ajena, o sin datos): DESCARTADO, sin consultar a
    Libélula y sin acreditar, aunque el cobro real esté pagado.
  - **Monto distinto:** RECHAZADO, `pago.rechazado` sin `pago.confirmado`, y devolución `MONTO_INCORRECTO`
    por lo que entró.
  - **Callback repetido:** 10 avisos simultáneos y uno más después, y se acredita una sola vez.

**Resultado con la integración de Libélula** (Docker, proveedor por defecto `Simulada`):
- Pruebas automáticas: **55/55** (Pagos 23, Ventas 27, Reportes 5).
- SAGA (`e2e-saga.ps1`): **28/28**. El aviso falso ahora responde `DESCARTADO`.
- Reportes (`e2e-reportes.ps1`): **21/21**.
- Recorrido de venta en el navegador: **35/35**.

Contra la API real de Libélula no se probó, porque hace falta una appkey.

---

# SAGA por coreografía (Ventas ↔ Pagos)

## El problema

Ventas y Pagos tienen bases separadas y no pueden compartir una transacción. "Emitir los boletos solo
si el pago se acredita, y liberar los asientos si no" es una transacción distribuida. Se resuelve con
un **SAGA por coreografía**: cada servicio hace su transacción local y publica un evento, y el otro
reacciona. No hay orquestador central. Cuando un paso posterior no puede completarse, se ejecuta una
**transacción compensatoria** (la devolución) en lugar de deshacer lo anterior.

## Topología en RabbitMQ

```
                         exchange topic "cosmos.eventos" (durable)
 Pagos  ── pago.confirmado ─────────┐
        ── pago.rechazado ──────────┼──► cola "ventas.eventos-pagos" (durable) ──► Ventas
                                    │
 Ventas ── venta.fallida ───────────┼──► cola "pagos.eventos-ventas" (durable) ──► Pagos
        ── venta.boletos-anulados ──┘

 Mensaje que falla 3 veces ──► exchange "cosmos.eventos.dlx" ──► <cola>.dlq (mensajes muertos)
```

| Evento | Publica | Consume | Datos | Efecto |
|---|---|---|---|---|
| `pago.confirmado` | Pagos | Ventas | idReserva, idPago, monto | Emite la venta y los boletos |
| `pago.rechazado` | Pagos | Ventas | idReserva, idPago, motivo | Cancela la reserva y libera los asientos |
| `venta.fallida` | Ventas | Pagos | idReserva, idPago, monto, motivo | **Compensación**: devolución de todo el pago |
| `venta.boletos-anulados` | Ventas | Pagos | idVenta, idPago, boletos, montoDevolver | Devolución del importe de esos boletos |

Cada mensaje es un sobre JSON `{idEvento, tipo, fecha, origen, datos}`. `idEvento` viaja también como
`MessageId` de AMQP, y los mensajes son persistentes. Los contratos y la topología están en
`src/Cosmos.Mensajeria`, que comparten ambos servicios. **Cada servicio declara la topología completa
al conectarse**, así que un evento publicado antes de que arranque el otro servicio igual queda en su cola.

## Flujo completo

```
Frontend          Gateway :5000      Ventas :5003                Pagos :5004               Pasarela
 │ POST /api/reservas ───────────► reserva PENDIENTE (asientos RESERVADOS 15 min)
 │ POST /api/pagos {idReserva} ─────────────────────────────► GET /api/reservas/{id} (monto)
 │                                                            pago PENDIENTE ──── generar cobro ──►│
 │ ◄──────────────────────────────────────────────── QR ───── │                                    │
 │ GET /api/pagos/{id} cada pocos segundos ─────────────────► verificar estado ───────────────────►│
 │                                                            │                  el cliente paga ──│
 │                                                            │ ◄──── aviso (callback público) ────│
 │                                                            │ verificar ────────────────────────►│ "pagado, Bs 240"
 │                                                            CONFIRMADO + outbox
 │                                 consume pago.confirmado ◄─ publica pago.confirmado
 │                                 venta + boletos (idempotente)
 │ GET /api/pagos/{id} → CONFIRMADO;  GET /api/reservas/{id} → CONFIRMADA + idVenta → boletos
```

1. **Reserva**: el pasajero reserva en Ventas; los asientos quedan RESERVADOS 15 minutos.
2. **Cobro**: pide el cobro a Pagos, que consulta el monto a Ventas, registra el pago y devuelve el QR.
3. **Consulta periódica**: el frontend llama a `GET /api/pagos/{id}`. Mientras el pago esté pendiente,
   Pagos verifica con la pasarela, por si el aviso se perdiera.
4. **Acreditación**: con el aviso o con la consulta, Pagos verifica con la pasarela, pasa el pago a
   CONFIRMADO y publica `pago.confirmado`. Ventas lo consume y emite la venta y los boletos.
5. **Rechazo o vencimiento**: si la pasarela rechaza, `pago.rechazado` hace que Ventas cancele la reserva
   y libere los asientos. Si nadie paga, la reserva expira en Ventas por su proceso propio, sin evento,
   y los asientos quedan libres; el pago pasa a VENCIDO.

## La compensación

- **Pago que llega tarde.** El cliente paga el QR cuando la reserva ya expiró. El dinero entró, así que
  Pagos confirma y publica `pago.confirmado`: decidir si todavía se puede vender le corresponde a Ventas.
  Ventas encuentra la reserva EXPIRADA (o cancelada, ya vendida por otro medio, o con otro monto), no
  emite y publica **`venta.fallida`** en la misma transacción. Pagos la consume y registra una
  **devolución** por todo lo acreditado: el pago queda DEVUELTO y la devolución, PENDIENTE de procesar.
- **Anulación de un boleto pagado.** Ventas anula y publica `venta.boletos-anulados` en la misma
  transacción. Pagos registra la devolución de esos boletos (parcial); cuando se devolvió todo, el pago
  queda DEVUELTO.

## Garantías

- **Transactional Outbox.** La lógica de negocio nunca publica directo a RabbitMQ. El evento se inserta
  en `mensaje_saliente` en la **misma transacción** que el cambio (pago confirmado, venta fallida,
  anulación). Un proceso en segundo plano (`PublicadorOutbox`) lo publica con *publisher confirms* y lo
  marca enviado. Si la transacción se revierte, el evento no existe. Si se confirma, se publicará aunque
  RabbitMQ esté caído en ese momento (reintenta cada 5 s).
- **Al menos una vez, con consumidores idempotentes.** Si el proceso muere entre publicar y marcar, el
  evento sale dos veces. El consumidor confirma (*ack*) recién después de procesar, así que un mensaje
  también puede reentregarse. Por eso cada consumidor es idempotente por claves de negocio:
  - la confirmación, por reserva (`venta.id_reserva` y `venta.id_pago` son UNIQUE);
  - la cancelación, solo si la reserva sigue PENDIENTE;
  - la devolución, por `devolucion.clave` UNIQUE (`VENTA_FALLIDA:<idPago>`, `BOLETOS_ANULADOS:<ids>`).
- **Mensajes que no se pueden procesar.** Tras 3 intentos con espera creciente, el mensaje va a
  `<cola>.dlq` en lugar de bloquear la cola. Un mensaje ilegible va directo.
- **Tope de devoluciones.** Nunca se devuelve más de lo acreditado: el pago se bloquea al registrar cada
  devolución.

## Prueba de punta a punta

Con los cinco procesos levantados (Seguridad, Catálogo, Ventas, Pagos y Gateway), RabbitMQ 4.4.0
(Erlang/OTP 28) y MySQL. Todas las llamadas entran por el gateway (:5000). Para no esperar 15 minutos,
Ventas se arrancó con reservas de 1 minuto (`Reservas__MinutosExpiracion=1`,
`Reservas__IntervaloLimpiezaSegundos=5`). Una pasajera reserva y paga con la pasarela simulada.

**Topología.** Al conectarse, los servicios declararon el exchange `cosmos.eventos` (topic, durable),
las colas `ventas.eventos-pagos` y `pagos.eventos-ventas` (durables, un consumidor cada una), sus
`.dlq` y los cuatro enlaces de la tabla de eventos.

**Escenario 1: pago exitoso que emite los boletos.**
1. Reserva de los asientos 1 y 2, Bs 240.
2. `POST /api/pagos` con `{idReserva, monto: 1}` → 201, pago de **Bs 240** (el monto lo dicta Ventas) y QR.
3. Pedir el cobro otra vez → 200, el mismo pago y el mismo QR.
4. Un aviso falso al callback público, con un `transaction_id` inventado → el pago sigue PENDIENTE.
5. El cliente paga en la pantalla de la pasarela → la pasarela avisa al callback.
6. La consulta periódica muestra CONFIRMADO, acreditado Bs 240.
7. Ventas consume `pago.confirmado` y emite la venta en **0,6 s**: reserva CONFIRMADA, venta de
   origen PAGOS con 2 boletos de Bs 120.

**Escenario 2: pago rechazado que libera los asientos.**
1. Reserva de los asientos 3 y 4: quedan 38 libres.
2. El banco rechaza en la pasarela → pago RECHAZADO.
3. Ventas consume `pago.rechazado` → reserva CANCELADA y **vuelven a quedar 40 libres**.
4. Pagar ese cobro después no cambia nada: la pasarela ya lo cerró.

**Escenario 3: pago que llega tarde y genera la devolución.**
1. Reserva de los asientos 5 y 6 y pedido de cobro, sin pagar.
2. A los 62 s Ventas expira la reserva y libera los asientos; el pago pasa a VENCIDO.
3. El cliente paga el QR tarde. Pagos lo confirma y publica `pago.confirmado`.
4. Ventas no puede emitir ("La reserva 3 está EXPIRADA y no puede confirmarse.") y publica `venta.fallida`.
5. Pagos registra la **devolución de Bs 240** (`VENTA_FALLIDA`, PENDIENTE) y el pago queda **DEVUELTO**.
   Toda la cadena tarda 0,6 s. La reserva no tiene venta.

**Anulación de un boleto pagado.**
1. El ADMIN anula uno de los dos boletos del escenario 1.
2. Ventas publica `venta.boletos-anulados`. En 0,1 s Pagos registra la devolución de **Bs 120**
   (`BOLETOS_ANULADOS`): el pago queda CONFIRMADO con Bs 120 devueltos de 240.
3. La pasajera no puede ver devoluciones (403); el ADMIN la marca PROCESADA.

**Entrega duplicada.** Se publicó a mano en `cosmos.eventos`, desde el panel de RabbitMQ, un segundo
`pago.confirmado` del pago 1 con otro `idEvento`. Ventas lo procesó sin cambios: la misma venta, los
mismos 2 boletos y ningún `venta.fallida`.

**Estado final.**
- Las cuatro colas, incluidas las `.dlq`, quedaron con 0 mensajes.
- `mensaje_saliente` no tiene eventos pendientes en ninguna de las dos bases.
- Pagos tiene exactamente dos devoluciones: `VENTA_FALLIDA:3` y `BOLETOS_ANULADOS:1`.

---

# Cosmos.Reportes (:5005)

Reportes parametrizados sobre un **modelo de lectura propio en MongoDB**, construido con los eventos
que ya publican Ventas y Pagos (patrón **CQRS**). El servicio **no consulta las bases de los otros
servicios** ni los llama por HTTP: todo lo que sabe le llegó por RabbitMQ. Para levantarlo, ver
*Perfil `reportes`* en *Con Docker*.

| Método | Ruta | Parámetros |
|---|---|---|
| GET | /api/reportes/ventas-por-vendedor | `desde`, `hasta` (obligatorios, `yyyy-MM-dd`), `sucursal` (opcional) |
| GET | /api/reportes/ocupacion-por-ruta | `desde`, `hasta` |
| GET | /api/reportes/ingresos | `desde`, `hasta`, `agrupacion` = `dia` (por defecto) \| `semana` \| `mes` |
| GET | /api/reportes/anulados-reprogramados | `desde`, `hasta` |

- Todos exigen el permiso **REPORTES_VER**, que ya existía en Seguridad y lo tiene ADMIN; se puede
  asignar a otro rol desde la pantalla de roles.
- Sin token: 401. Sin el permiso: 403.
- El rango es inclusivo, por día local, de 366 días como máximo. Si falta, está invertido o es más
  largo: 400 con el motivo. Una agrupación desconocida también da 400.
- Si MongoDB no responde: 503 "La base de reportes no está disponible en este momento."
- Cada respuesta trae `rango`, `filas` y `totales` (la suma de las filas).

## Los cuatro reportes

**1. Ventas por sucursal y vendedor.**
- Toma los boletos **vendidos** en el rango (por fecha de venta) y los agrupa por sucursal y vendedor.
- Columnas: ventas, boletos y monto emitidos; de ellos, los que después se anularon y su monto; y el neto.
- La sucursal es la del vendedor al momento de la venta (ver *Sucursal* en Seguridad). Las compras en
  línea salen como "En línea".

**2. Ocupación por ruta.**
- Toma los viajes con **salida** en el rango y los agrupa por ruta.
- Columnas: viajes, asientos ofrecidos (la capacidad de cada viaje), asientos vendidos (boletos
  vigentes), porcentaje de ocupación (con un decimal) e ingresos de esos boletos.
- La capacidad llega con `viaje.programado`. Un viaje programado antes de que existiera la cola de
  Reportes no la tiene: queda fuera del porcentaje y se informa en `viajesSinCapacidad`.

**3. Ingresos por período.**
- Una fila por día, semana ISO ("Semana 48 (23/11 – 29/11/2026)") o mes ("Noviembre 2026"). El
  primer y el último período se recortan al rango.
- Lo emitido se cuenta por fecha de venta, separado en ventanilla y en línea.
- Lo anulado se descuenta **en la fecha de la anulación**, y el neto es emitido menos anulado.
- Aparte van los **pagos acreditados** por la pasarela en el período. Pueden superar lo vendido en
  línea, porque incluyen los pagos tardíos que después se devolvieron (compensación del SAGA).

**4. Anulados y reprogramados (HU44).**
- Cada boleto anulado o reprogramado en el rango (por la fecha de la operación): código, ruta, salida,
  asiento, cliente, vendedor, precio, **motivo**, **responsable** y, en un reprogramado, el boleto nuevo.
- Totales: cantidad y monto anulado, y cantidad de reprogramados. Un reprogramado no descuenta dinero.
- Las anulaciones anteriores al 2 de diciembre de 2026 no tienen responsable (el evento no lo guardaba
  en el modelo de lectura); aparecen con "—".

**Boletos reprogramados en los demás reportes.** El boleto nuevo copia la fecha de venta, el canal, el
vendedor y el precio del original, y el original deja de contarse como venta: la venta se cuenta **una
sola vez**. La ocupación pasa al viaje nuevo.

## Eventos y modelo de lectura

Reportes se suscribe con su propia cola durable `reportes.eventos` (y su `reportes.eventos.dlq`):

| Evento | Publica | Qué hace Reportes |
|---|---|---|
| `viaje.programado` (nuevo) | Ventas, al programar | Guarda el viaje con ruta, salida, servicio, bus y **capacidad** |
| `venta.boletos-emitidos` (nuevo) | Ventas, al emitir (efectivo o pago) | Inserta un documento por boleto, desnormalizado |
| `venta.boletos-anulados` | Ventas, al anular (ahora **toda** venta) | Marca los boletos ANULADO con fecha, motivo y responsable |
| `pago.confirmado` | Pagos | Guarda el pago con monto y fecha de acreditación |
| `venta.boleto-reprogramado` | Ventas, al reprogramar | Marca el original REPROGRAMADO e inserta el boleto nuevo en el otro viaje |

Colecciones de la base `cosmos_reportes`, **desnormalizadas** para que cada reporte sea una sola lectura,
sin "joins":
- **`boletos`**: cada boleto con su venta, canal, sucursal, vendedor, cliente, ruta, salida, precio y estado.
- **`viajes`**: ruta, salida y capacidad.
- **`pagos`**.
- **`eventos_procesados`**.

Los índices (fecha de venta, fecha de anulación, viaje, salida y acreditación) se crean al arrancar.

Ventas no emite los boletos y Reportes los cuenta por separado: el evento de emisión lleva todo lo que
el reporte necesita (nombre del vendedor, sucursal, origen y destino, servicio). Por eso Reportes no
tiene que preguntarle nada a nadie.

## Idempotencia

RabbitMQ entrega **al menos una vez**, así que el mismo evento puede llegar dos veces. Hay dos defensas:

1. **Por id de evento.** Cada sobre trae `idEvento` (el `MessageId` de AMQP). Antes de aplicar un
   evento, Reportes busca ese id en `eventos_procesados`. Si está, confirma el mensaje y no hace nada; si
   no, aplica el evento y registra el id (`_id` único, así que dos registros simultáneos no duplican).
2. **Por clave natural**, para el caso en que el proceso muera entre aplicar y registrar. Cada boleto se
   guarda con `_id` = id del boleto: una segunda inserción falla por clave duplicada y se ignora. Lo mismo
   vale para el pago (`_id` = id del pago) y el viaje (*upsert*). La anulación solo cambia boletos VIGENTES.
   Así, un evento reaplicado, o el mismo evento reenviado con otro `idEvento` (el outbox lo reenvía si se
   cae antes de marcarlo), deja los datos igual. Un boleto anulado tampoco "revive" si su emisión llega
   otra vez.

**Orden.** Ventas publica en el orden del outbox y Reportes consume su cola con un solo consumidor, así
que la emisión llega antes que su anulación. Si una anulación encontrara boletos que todavía no están,
se registra una advertencia en el log.

## Pruebas (`tests/Cosmos.Reportes.Tests`)

Usan MongoDB real (el del perfil `reportes`, o `COSMOS_TEST_MONGO`), con una base nueva por fábrica que
se borra al terminar. Los manejadores se invocan igual que desde el consumidor (mismo DI, mismo sobre
serializado).

- **El mismo evento consumido dos veces no duplica.** El mismo `venta.boletos-emitidos` se aplica tres
  veces: igual, reentregado con el mismo id, y reenviado con otro id. Quedan 2 boletos y un solo
  registro del evento. La anulación repetida descuenta una vez, y la emisión repetida no revive el
  boleto anulado.
- **Los totales coinciden con los boletos emitidos.** El escenario tiene:
  - un viaje de 40 asientos;
  - dos ventas en ventanilla, en dos sucursales y con vendedores distintos;
  - una compra en línea con su pago;
  - una anulación.

  Los tres reportes se comparan con la suma de lo emitido (Bs 510, 4 boletos, Bs 120 anulados, 7,5 % de
  ocupación, ventanilla Bs 390, en línea Bs 120, pagos Bs 120). Las filas suman el total.
- Una venta de un viaje sin `viaje.programado` igual aparece, y su viaje se cuenta en `viajesSinCapacidad`.
- 401 sin token, 403 sin REPORTES_VER, y 400 por rango invertido, de más de 366 días, sin rango o con
  una agrupación desconocida.
- Los períodos por día, semana y mes cubren el rango y se recortan en los bordes.

**Extremo a extremo** (`scripts/e2e-reportes.ps1`, con el perfil levantado, todo por el gateway):
1. Prepara un vendedor con sucursal y programa un viaje.
2. Toma una "foto" de los tres reportes.
3. Vende 2 boletos en efectivo y 1 en línea, pagado en la pasarela simulada.
4. Espera a que los reportes reflejen exactamente esas ventas y verifica la anulación de un boleto.
5. Verifica que `reportes.eventos` queda vacía, con su consumidor, y que su `.dlq` no tiene mensajes.

## Resultado de la prueba (Docker, perfil `reportes`)

- `docker compose --profile reportes up -d` dejó los **10 contenedores sanos** en unos 30 s. La imagen
  de Reportes pesa 358 MB, como los demás servicios .NET.
- MongoDB creó el usuario `cosmos_reportes` con `readWrite` solo sobre su base, y su hora es UTC-4.
- **`scripts/e2e-reportes.ps1`: 21/21**, dos veces seguidas sobre los mismos datos.
  - Los boletos aparecieron en los tres reportes con los montos exactos (efectivo Bs 240 en
    "Terminal E2E Reportes", en línea Bs 120, pago acreditado Bs 120).
  - La anulación descontó Bs 120 y el asiento.
  - El vendedor sin el permiso recibió 403.
  - La cola quedó vacía y sin mensajes muertos.
- **SAGA (`scripts/e2e-saga.ps1`) con Reportes escuchando: 28/28.** Las anulaciones en efectivo, que
  ahora también se publican, no generan devoluciones ni mensajes muertos en Pagos.
- **Pantalla de reportes en el navegador** (Edge, contra http://localhost:8080): 21/21.
  - El vendedor no ve el menú ni abre `/reportes` por URL.
  - Funcionan los tres reportes, el filtro por sucursal con sugerencias y la fila Total igual a la suma.
  - El CSV tiene BOM, `;`, coma decimal y la fila Total.
  - Un rango invertido se avisa antes de consultar.
  - En celular, sin desplazamiento horizontal.
  - La sucursal aparece en el listado y en el formulario de usuarios.
- **Pruebas automáticas contra el MariaDB y el MongoDB de los contenedores: 49/49** (Ventas 27, Pagos 17,
  Reportes 5).
