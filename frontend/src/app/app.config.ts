import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, LOCALE_ID, provideZoneChangeDetection } from '@angular/core';
import { registerLocaleData } from '@angular/common';
import localeEsBo from '@angular/common/locales/es-BO';
import { NavigationError, provideRouter, withComponentInputBinding, withNavigationErrorHandler } from '@angular/router';
import { routes } from './app.routes';
import { authInterceptor } from './core/auth/auth.interceptor';

registerLocaleData(localeEsBo);

/**
 * Tras publicar una versión nueva, una pestaña abierta con la anterior pide pantallas (chunks) que ya no
 * existen y el clic "no hace nada". En ese caso se recarga la página en la URL pedida para tomar la
 * versión nueva. sessionStorage evita un bucle si el archivo de verdad falta.
 */
function recargarSiFaltaUnaPantalla(e: NavigationError): void {
  const texto = String((e.error as Error | undefined)?.message ?? e.error);
  if (!/dynamically imported module|Importing a module script failed|Loading chunk|error loading dynamically/i.test(texto)) return;
  const clave = 'cosmos.recarga-version';
  try {
    const previa = Number(sessionStorage.getItem(clave) ?? 0);
    if (Date.now() - previa < 15000) return; // ya se recargó hace un momento: el archivo falta de verdad
    sessionStorage.setItem(clave, String(Date.now()));
  } catch { /* sin sessionStorage: se recarga igual una vez */ }
  location.assign(e.url);
}

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes, withComponentInputBinding(), withNavigationErrorHandler(recargarSiFaltaUnaPantalla)),
    provideHttpClient(withInterceptors([authInterceptor])),
    { provide: LOCALE_ID, useValue: 'es-BO' }
  ]
};
