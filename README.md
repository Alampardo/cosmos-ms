# Flota Cosmos – Venta de boletos (microservicios)

```
Cosmos.sln
db/
  db_cosmos_seguridad.sql      ← esquema + roles/permisos iniciales
  db_cosmos_catalogo.sql       ← esquema + datos de prueba (rutas, horarios, tarifas, buses)
src/
  Cosmos.Seguridad/            ← :5001  (MySQL, emite JWT, BCrypt)
  Cosmos.Catalogo/             ← :5002  (MySQL, valida el JWT de Seguridad)
    Controllers/  Services/(Interfaces)  Repositories/(Interfaces)
    Models/  DTOs/  Data/  Middleware/  Exceptions/
```

## Levantar los servicios

1. Encender MySQL en XAMPP (localhost:3306, root sin contraseña).
2. Crear las bases (cada script **borra y recrea** su base):
   ```
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_seguridad.sql
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_catalogo.sql
   ```
3. Ejecutar cada uno en su terminal:
   ```
   dotnet run --project src/Cosmos.Seguridad
   dotnet run --project src/Cosmos.Catalogo
   ```
   Swagger: http://localhost:5001/swagger y http://localhost:5002/swagger
   · Salud: `/health` en cada puerto.

Al arrancar Seguridad, si la tabla `usuario` está vacía se crea el admin
(`admin` / `Admin123*`, configurable en `appsettings.json` → `SeedAdmin`).
Para usar Catálogo, obtenga un token con `POST :5001/api/auth/login` y envíelo
como `Authorization: Bearer <token>`.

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
cada microservicio que valide tokens (hoy Catálogo; luego el API Gateway).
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
- **Bus:** dentro del catálogo ninguna tabla referencia al bus (su plano es parte de
  él y se borra en cascada). Su uso real, en salidas y boletos, estará en otro servicio,
  así que la regla "no eliminar un bus en uso" queda pendiente de esa integración.

## Datos de prueba

Ciudades reales de la red (Santa Cruz de la Sierra, Cochabamba, La Paz, Potosí,
Trinidad, Yacuiba): 16 rutas (8 tramos de ida y vuelta), 27 horarios, tarifas NORMAL,
SEMICAMA y CAMA vigentes desde 2026-07-01 (más un histórico Santa Cruz↔Cochabamba de
2026-01-01 a 2026-06-30), y 3 buses: 101 CAMA doble piso 2+1 (42 asientos), 205 SEMICAMA
2+2 (44) y 310 NORMAL 2+2 (48).
**Distancias, tiempos, horarios y precios son aproximados**, no datos oficiales de
Flota Cosmos: reemplácelos antes de la presentación.
