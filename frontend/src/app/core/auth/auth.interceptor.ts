import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { API_URL } from '../../../environments/environment';
import { AuthService } from './auth.service';

/**
 * Agrega el JWT a cada petición al gateway. Si el gateway (o un servicio) responde 401, el token ya
 * no sirve (vencido, inválido): se cierra la sesión y se vuelve al login.
 * Un 403 NO cierra la sesión: el token es válido pero falta un permiso; lo muestra la pantalla.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const alGateway = req.url.startsWith(API_URL);
  const esLogin = req.url === `${API_URL}/api/auth/login`;

  const token = alGateway && !esLogin ? auth.token() : null;
  const peticion = token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(peticion).pipe(
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401 && alGateway && !esLogin) auth.cerrarSesion('expirada');
      return throwError(() => error);
    })
  );
};
