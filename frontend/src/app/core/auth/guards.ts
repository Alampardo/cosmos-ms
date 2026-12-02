import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

/** Exige sesión iniciada; si no, va al login y vuelve después a la URL pedida. */
export const sesionGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.autenticado() || inject(Router).createUrlTree(['/login'], { queryParams: { volver: state.url } });
};

/**
 * Exige el permiso declarado en la ruta (data.permiso). Es el MISMO dato con el que se arma el menú
 * (ver layout/menu.ts), así una opción oculta tampoco se abre escribiendo la URL.
 * El backend vuelve a verificar el permiso en cada petición: esto es solo la capa de interfaz.
 */
export const permisoGuard: CanActivateFn = (route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.autenticado()) return router.createUrlTree(['/login'], { queryParams: { volver: state.url } });
  const permiso = route.data['permiso'] as string | undefined;
  return auth.tiene(permiso) || router.createUrlTree(['/sin-acceso'], { queryParams: { permiso } });
};

/** El login solo tiene sentido sin sesión (o con la de invitado, que se reemplaza al ingresar). */
export const invitadoGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return !auth.autenticado() || auth.esInvitado() || inject(Router).createUrlTree(['/']);
};
