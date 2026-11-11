# Flota Cosmos – Venta de boletos (microservicios)

```
Cosmos.sln
db/
  db_cosmos_seguridad.sql      ← esquema + roles/permisos iniciales
  db_cosmos_catalogo.sql       ← esquema + datos de prueba (rutas, horarios, tarifas, buses)
  db_cosmos_ventas.sql         ← esquema (sin datos: los viajes se programan por la API)
src/
  Cosmos.Gateway/              ← :5000  (Ocelot: única entrada para el frontend, valida el JWT)
  Cosmos.Seguridad/            ← :5001  (MySQL, emite JWT, BCrypt)
  Cosmos.Catalogo/             ← :5002  (MySQL, valida el JWT de Seguridad)
  Cosmos.Ventas/               ← :5003  (MySQL, consume Catálogo por HTTP)
    Controllers/  Services/(Interfaces)  Repositories/(Interfaces)
    Models/  DTOs/  Data/  Middleware/  Exceptions/  (Ventas además: Clients/)
tests/
  Cosmos.Ventas.Tests/         ← pruebas de concurrencia contra MySQL real
```

## Levantar los servicios

1. Encender MySQL en XAMPP (localhost:3306, root sin contraseña).
2. Crear las bases (cada script **borra y recrea** su base):
   ```
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_seguridad.sql
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_catalogo.sql
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_ventas.sql
   ```
3. Ejecutar cada uno en su terminal:
   ```
   dotnet run --project src/Cosmos.Seguridad
   dotnet run --project src/Cosmos.Catalogo
   dotnet run --project src/Cosmos.Ventas
   dotnet run --project src/Cosmos.Gateway
   ```
   El frontend usa **solo http://localhost:5000** (ver *Cosmos.Gateway* más abajo).
   Swagger (para desarrollo, directo a cada servicio): http://localhost:5001/swagger,
   :5002/swagger y :5003/swagger · Salud: `/health` en cada puerto, incluido el 5000.
4. Pruebas de concurrencia (con MySQL encendido; no necesitan los servicios levantados):
   ```
   dotnet test
   ```

Al arrancar Seguridad, si la tabla `usuario` está vacía se crea el admin
(`admin` / `Admin123*`, configurable en `appsettings.json` → `SeedAdmin`).
Obtenga un token con `POST :5000/api/auth/login` y envíelo como
`Authorization: Bearer <token>` en el resto de las llamadas al 5000.

---

# Cosmos.Gateway (:5000)

API Gateway con Ocelot 24.1. Es la única puerta de entrada: el frontend Angular
nunca habla directamente con los microservicios.

| Prefijo | Servicio |
|---|---|
| /api/auth, /api/usuarios, /api/roles, /api/permisos | Seguridad :5001 |
| /api/departamentos, /api/ciudades, /api/rutas, /api/horarios, /api/tipos-servicio, /api/tarifas, /api/buses | Catálogo :5002 |
| /api/viajes, /api/reservas, /api/ventas | Ventas :5003 |
| (pendiente) Pagos | :5004 |
| (pendiente) Reportes | :5005 |

- **Rutas** (`ocelot.json`): dos por recurso, `/api/<recurso>` (colección) y
  `/api/<recurso>/{id}` (elemento). Como `{id}` es el último segmento, también
  cubre las subrutas (`/api/buses/3/plano`, `/api/reservas/7/confirmar`…). El
  query string se reenvía. Al final del archivo hay un comentario que indica
  dónde agregar Pagos y Reportes.
- **Autenticación, no autorización.** El gateway valida firma, emisor, audiencia
  y vencimiento del JWT (misma `Jwt:Key` que Seguridad) y responde **401** si el
  token falta, es inválido o está vencido. Única ruta pública: `POST /api/auth/login`.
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
| GET/POST | /api/roles | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/roles/{id} | SEGURIDAD_GESTIONAR |
| PUT | /api/roles/{id}/permisos | SEGURIDAD_GESTIONAR (reemplaza permisos) |
| GET/POST | /api/permisos | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/permisos/{id} | SEGURIDAD_GESTIONAR |

## Roles iniciales (uno por actor)

| Rol | Actor | Permisos |
|---|---|---|
| ADMIN | Administrador | todos |
| VENDEDOR | Encargado de Venta | CATALOGO_VER, VENTAS_CREAR, VENTAS_VER, PAGOS_REGISTRAR |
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

HS256, claims: `sub` (id_usuario), `email`, `username`, `nombre`, `role` (uno por rol)
y `permiso` (uno por código). `Jwt:Key`, `Issuer` y `Audience` deben ser idénticos en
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
- Un tramo origen→destino es único; ida y vuelta son dos rutas.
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
| GET | /api/viajes?idOrigen=&idDestino=&fecha= | autenticado (viajes PROGRAMADOS con salida futura) |
| GET | /api/viajes/{id} | autenticado |
| GET | /api/viajes/{id}/asientos | autenticado (estado LIBRE / RESERVADO / VENDIDO de cada asiento) |
| POST | /api/reservas `{idViaje, cliente, asientos:[{numero, pasajero}]}` | VENTAS_CREAR |
| GET | /api/reservas/{id} | quien reservó, o VENTAS_VER |
| DELETE | /api/reservas/{id} (cancelar) | quien reservó, o VENTAS_ANULAR |
| POST | /api/reservas/{id}/confirmar | VENTAS_CREAR + rol ADMIN o VENDEDOR |
| GET | /api/ventas/{id} | quien vendió, o VENTAS_VER |
| POST | /api/ventas/{id}/anular `{idBoletos?}` | VENTAS_ANULAR (sin body: todos los boletos vigentes) |

Permisos (los emite Cosmos.Seguridad): `VIAJES_PROGRAMAR` programar viajes, `VENTAS_CREAR`
vender boletos, `VENTAS_VER` ver ventas y reservas ajenas, `VENTAS_ANULAR` anular boletos y
cancelar reservas ajenas. En los datos iniciales solo ADMIN tiene `VIAJES_PROGRAMAR` y
`VENTAS_ANULAR`; se pueden asignar a otros roles desde Seguridad.

**Anulación:** solo antes de la salida del viaje. Bloquea la venta y luego los asientos
(`FOR UPDATE`), pasa los boletos a ANULADO (con fecha y usuario) y devuelve sus asientos a LIBRE.
La venta queda ANULADA cuando ya no le quedan boletos vigentes. El boleto anulado sale del índice
único (su `numero_vigente` pasa a NULL), así que el asiento puede volver a venderse. La devolución
del dinero será responsabilidad de Pagos.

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
2. **Confirmar** (`IConfirmacionVentaService.ConfirmarAsync`): crea la venta y un boleto por asiento.
   Es independiente de HTTP: hoy la llama `POST /api/reservas/{id}/confirmar` (origen `DIRECTA`,
   venta en ventanilla) y más adelante la llamará Pagos (origen `PAGOS`). Es **idempotente**:
   confirmar dos veces la misma reserva devuelve la misma venta, así un reintento de Pagos no
   duplica boletos. Un PASAJERO no puede usar la confirmación directa (debe pasar por Pagos).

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
