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
| GET/POST | /api/roles | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/roles/{id} | SEGURIDAD_GESTIONAR |
| PUT | /api/roles/{id}/permisos | SEGURIDAD_GESTIONAR (reemplaza permisos) |
| GET/POST | /api/permisos | SEGURIDAD_GESTIONAR |
| GET/PUT/DELETE | /api/permisos/{id} | SEGURIDAD_GESTIONAR |

## Modelo de roles y permisos

`rol_permiso` define qué permisos tiene cada rol; `rol_permiso_usuario` guarda,
por usuario, una fila por cada (rol, permiso) asignado. Por eso:

- Asignar un rol a un usuario inserta una fila por cada permiso del rol.
- Agregar/quitar permisos a un rol se propaga a los usuarios que ya lo tienen.
- Un rol sin permisos no se puede asignar; un rol con usuarios no se puede borrar
  (se puede desactivar), y un permiso usado por algún rol tampoco.

## JWT

HS256, claims: `sub` (id_usuario), `email`, `username`, `nombre`, `role` (uno por rol)
y `permiso` (uno por código). `Jwt:Key`, `Issuer` y `Audience` deberán ser los mismos
en el API Gateway (Ocelot) para validar los tokens. **Cambie `Jwt:Key` antes de desplegar.**
