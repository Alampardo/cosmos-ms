import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { RecursoApi } from '../http/recurso-api';
import {
  AccesoUsuario, Permiso, PermisoGuardar, Rol, RolActualizar, RolCrear, Usuario, UsuarioActualizar, UsuarioCrear
} from '../models/seguridad';

/** Un servicio por recurso de Cosmos.Seguridad, siempre a través del gateway. */

@Injectable({ providedIn: 'root' })
export class UsuariosService extends RecursoApi<Usuario, UsuarioCrear, UsuarioActualizar> {
  constructor() { super('/api/usuarios'); }

  /** DELETE en Seguridad es una baja lógica (activo = false). */
  desactivar(id: number): Observable<void> {
    return this.eliminar(id);
  }

  /** Quita el bloqueo por intentos fallidos de inicio de sesión. */
  desbloquear(id: number): Observable<Usuario> {
    return this.http.post<Usuario>(this.url(`/${id}/desbloquear`), {});
  }

  cambiarPassword(id: number, nuevaPassword: string): Observable<void> {
    return this.http.put<void>(this.url(`/${id}/password`), { nuevaPassword });
  }

  asignarRoles(id: number, idRoles: number[]): Observable<Usuario> {
    return this.http.put<Usuario>(this.url(`/${id}/roles`), { idRoles });
  }

  /** Estado (concedido / revocado) de cada permiso de los roles del usuario. */
  accesos(id: number): Observable<AccesoUsuario[]> {
    return this.http.get<AccesoUsuario[]>(this.url(`/${id}/accesos`));
  }

  /** Revoca un permiso suelto al usuario sin tocar el rol ni a los demás usuarios del rol. */
  revocar(id: number, idRol: number, idPermiso: number): Observable<AccesoUsuario[]> {
    return this.http.post<AccesoUsuario[]>(this.url(`/${id}/accesos/revocar`), { idRol, idPermiso });
  }

  conceder(id: number, idRol: number, idPermiso: number): Observable<AccesoUsuario[]> {
    return this.http.post<AccesoUsuario[]>(this.url(`/${id}/accesos/conceder`), { idRol, idPermiso });
  }
}

@Injectable({ providedIn: 'root' })
export class RolesService extends RecursoApi<Rol, RolCrear, RolActualizar> {
  constructor() { super('/api/roles'); }

  asignarPermisos(id: number, idPermisos: number[]): Observable<Rol> {
    return this.http.put<Rol>(this.url(`/${id}/permisos`), { idPermisos });
  }
}

@Injectable({ providedIn: 'root' })
export class PermisosService extends RecursoApi<Permiso, PermisoGuardar> {
  constructor() { super('/api/permisos'); }
}
