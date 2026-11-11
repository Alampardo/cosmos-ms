# Flota Cosmos – Venta de boletos (microservicios)

```
Cosmos.sln
db/
  db_cosmos_seguridad.sql      ← esquema + roles/permisos iniciales
src/
  Cosmos.Seguridad/            ← :5001  (MySQL, JWT, BCrypt)
    Controllers/  Services/(Interfaces)  Repositories/(Interfaces)
    Models/  DTOs/  Data/  Middleware/  Exceptions/
```

## Levantar Seguridad

1. Encender MySQL en XAMPP (localhost:3306, root sin contraseña).
2. Crear la base (**borra y recrea** `db_cosmos_seguridad`):
   ```
   C:\xampp\mysql\bin\mysql.exe -uroot < db\db_cosmos_seguridad.sql
   ```
3. Ejecutar:
   ```
   dotnet run --project src/Cosmos.Seguridad
   ```
   Swagger: http://localhost:5001/swagger · Salud: http://localhost:5001/health

Al arrancar, si la tabla `usuario` está vacía se crea el admin
(`admin` / `Admin123*`, configurable en `appsettings.json` → `SeedAdmin`).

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
y `permiso` (uno por código). `Jwt:Key`, `Issuer` y `Audience` deberán ser los mismos
en el API Gateway (Ocelot) para validar los tokens. **Cambie `Jwt:Key` antes de desplegar.**
