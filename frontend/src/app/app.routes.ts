import { Routes } from '@angular/router';
import { invitadoGuard, sesionGuard } from './core/auth/guards';
import { Permiso } from './core/permisos';
import { crud, pantalla } from './layout/menu';

const Catalogo = 'Catálogo';
const Seguridad = 'Seguridad';

/**
 * Pantallas de la aplicación. Cada una declara el permiso que exige y, si va en el menú, cómo se
 * muestra. El menú lateral se arma filtrando esta lista con los permisos del token.
 */
export const pantallas: Routes = [
  pantalla('', undefined, { seccion: 'General', etiqueta: 'Inicio', icono: 'inicio' },
    () => import('./features/inicio/inicio.component').then(m => m.InicioComponent)),

  // ---------------- Catálogo (Cosmos.Catalogo)
  ...crud('catalogo/ciudades', Permiso.CatalogoGestionar, { seccion: Catalogo, etiqueta: 'Ciudades', icono: 'ciudad' },
    () => import('./features/catalogo/ciudades.component').then(m => m.CiudadesComponent),
    () => import('./features/catalogo/ciudades.component').then(m => m.CiudadFormComponent)),
  ...crud('catalogo/rutas', Permiso.CatalogoGestionar, { seccion: Catalogo, etiqueta: 'Rutas', icono: 'ruta' },
    () => import('./features/catalogo/rutas.component').then(m => m.RutasComponent),
    () => import('./features/catalogo/rutas.component').then(m => m.RutaFormComponent)),
  ...crud('catalogo/horarios', Permiso.CatalogoGestionar, { seccion: Catalogo, etiqueta: 'Horarios', icono: 'reloj' },
    () => import('./features/catalogo/horarios.component').then(m => m.HorariosComponent),
    () => import('./features/catalogo/horarios.component').then(m => m.HorarioFormComponent)),
  ...crud('catalogo/tarifas', Permiso.CatalogoGestionar, { seccion: Catalogo, etiqueta: 'Tarifas', icono: 'tarifa' },
    () => import('./features/catalogo/tarifas.component').then(m => m.TarifasComponent),
    () => import('./features/catalogo/tarifas.component').then(m => m.TarifaFormComponent)),
  ...crud('catalogo/tipos-servicio', Permiso.CatalogoGestionar, { seccion: Catalogo, etiqueta: 'Tipos de servicio', icono: 'capas' },
    () => import('./features/catalogo/tipos-servicio.component').then(m => m.TiposServicioComponent),
    () => import('./features/catalogo/tipos-servicio.component').then(m => m.TipoServicioFormComponent)),
  ...crud('catalogo/buses', Permiso.CatalogoGestionar, { seccion: Catalogo, etiqueta: 'Buses', icono: 'bus' },
    () => import('./features/catalogo/buses.component').then(m => m.BusesComponent),
    () => import('./features/catalogo/buses.component').then(m => m.BusFormComponent)),
  pantalla('catalogo/buses/:id/plano', Permiso.CatalogoGestionar, null,
    () => import('./features/catalogo/plano.component').then(m => m.PlanoComponent)),

  // ---------------- Seguridad (Cosmos.Seguridad)
  ...crud('seguridad/usuarios', Permiso.SeguridadGestionar, { seccion: Seguridad, etiqueta: 'Usuarios', icono: 'usuarios' },
    () => import('./features/seguridad/usuarios.component').then(m => m.UsuariosComponent),
    () => import('./features/seguridad/usuarios.component').then(m => m.UsuarioFormComponent)),
  pantalla('seguridad/usuarios/:id/accesos', Permiso.SeguridadGestionar, null,
    () => import('./features/seguridad/accesos.component').then(m => m.AccesosComponent)),
  ...crud('seguridad/roles', Permiso.SeguridadGestionar, { seccion: Seguridad, etiqueta: 'Roles', icono: 'escudo' },
    () => import('./features/seguridad/roles.component').then(m => m.RolesComponent),
    () => import('./features/seguridad/roles.component').then(m => m.RolFormComponent)),
  ...crud('seguridad/permisos', Permiso.SeguridadGestionar, { seccion: Seguridad, etiqueta: 'Permisos', icono: 'llave' },
    () => import('./features/seguridad/permisos.component').then(m => m.PermisosComponent),
    () => import('./features/seguridad/permisos.component').then(m => m.PermisoFormComponent)),

  { path: 'sin-acceso', loadComponent: () => import('./features/inicio/inicio.component').then(m => m.SinAccesoComponent) }
];

export const routes: Routes = [
  { path: 'login', canActivate: [invitadoGuard], loadComponent: () => import('./features/login/login.component').then(m => m.LoginComponent) },
  {
    path: '',
    canActivate: [sesionGuard],
    loadComponent: () => import('./layout/shell.component').then(m => m.ShellComponent),
    children: pantallas
  },
  { path: '**', redirectTo: '' }
];
