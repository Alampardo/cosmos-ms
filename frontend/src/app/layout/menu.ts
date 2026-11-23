import { Route, Routes } from '@angular/router';
import { permisoGuard } from '../core/auth/guards';

/** Cómo aparece una pantalla en el menú lateral. */
export interface DatosMenu {
  seccion: string;
  etiqueta: string;
  icono: string;
}

export interface OpcionMenu extends DatosMenu {
  ruta: string;
  /** Permiso del JWT que exige la pantalla (undefined = cualquier usuario con sesión). */
  permiso?: string;
}

/**
 * Pantalla protegida por permiso. El MISMO dato alimenta al guard (data.permiso) y al menú
 * (data.menu): una opción visible siempre se puede abrir, y una oculta no se abre por URL.
 */
export function pantalla(path: string, permiso: string | undefined, menu: DatosMenu | null, loadComponent: Route['loadComponent'],
                         datos: Record<string, unknown> = {}): Route {
  return { path, ...(path === '' ? { pathMatch: 'full' as const } : {}), loadComponent, canActivate: [permisoGuard], data: { ...datos, permiso, menu } };
}

/** Listado + alta + edición de un recurso, todas con el mismo permiso. */
export function crud(path: string, permiso: string, menu: DatosMenu, listado: Route['loadComponent'], formulario: Route['loadComponent']): Route[] {
  return [
    pantalla(path, permiso, menu, listado),
    pantalla(`${path}/nuevo`, permiso, null, formulario),
    pantalla(`${path}/:id/editar`, permiso, null, formulario)
  ];
}

/** Opciones del menú, en el orden en que se declararon las rutas. */
export function menuDesdeRutas(rutas: Routes): OpcionMenu[] {
  return rutas
    .filter(r => r.data?.['menu'])
    .map(r => ({ ...(r.data!['menu'] as DatosMenu), ruta: '/' + (r.path ?? ''), permiso: r.data!['permiso'] as string | undefined }));
}
