import { HttpErrorResponse, HttpParams } from '@angular/common/http';
import { configuracion } from '../../../environments/environment';

/** URL absoluta en el gateway para una ruta "/api/...". Ningún servicio arma URLs por su cuenta. */
export const api = (ruta: string): string => `${configuracion.apiUrl}${ruta}`;

export type Filtros = Record<string, string | number | boolean | null | undefined>;

/** Query string sin los filtros vacíos. */
export function parametros(filtros?: Filtros | object): HttpParams {
  let p = new HttpParams();
  for (const [k, v] of Object.entries(filtros ?? {}) as [string, unknown][])
    if (v !== null && v !== undefined && v !== '') p = p.set(k, String(v));
  return p;
}

/** ProblemDetails / ValidationProblemDetails de ASP.NET Core. */
interface Problema {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

/**
 * Mensaje para el usuario a partir del error del backend: el "detail" que escribió el servicio
 * (p. ej. "La ruta tiene horarios: no se puede eliminar."), o los errores de validación por campo.
 * Nunca un "error 500" pelado.
 */
export function mensajeDeError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return error instanceof Error ? error.message : 'Ocurrió un error inesperado.';
  if (error.status === 0) return `No se pudo conectar con el servidor (${configuracion.apiUrl}). Verifique que el gateway esté en ejecución.`;

  const cuerpo = error.error as Problema | string | null;
  if (cuerpo && typeof cuerpo === 'object') {
    const validacion = Object.values(cuerpo.errors ?? {}).flat();
    if (validacion.length) return validacion.join(' ');
    if (cuerpo.detail) return cuerpo.detail;
  }
  if (typeof cuerpo === 'string' && cuerpo.trim() && !cuerpo.trimStart().startsWith('<')) return cuerpo.trim();

  switch (error.status) {
    case 400: return 'Los datos enviados no son válidos.';
    case 401: return 'Su sesión expiró. Vuelva a iniciar sesión.';
    case 403: return 'No tiene permiso para realizar esta acción.';
    case 404: return 'El registro no existe o fue eliminado.';
    case 409: return 'La operación entra en conflicto con el estado actual de los datos.';
    case 502:
    case 503:
    case 504: return 'El servicio no está disponible en este momento. Intente de nuevo en unos minutos.';
    default: return `El servidor no pudo completar la operación (código ${error.status}).`;
  }
}
