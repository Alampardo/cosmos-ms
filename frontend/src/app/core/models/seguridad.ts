/** Contratos de Cosmos.Seguridad (DTOs del backend, en camelCase). */

export interface Usuario {
  idUsuario: number;
  nombre: string;
  apellido: string;
  ci: string | null;
  email: string;
  username: string;
  activo: boolean;
  fechaCreacion: string;
  ultimoAcceso: string | null;
  /** Terminal o sucursal donde vende (ventanilla). Va en el JWT y Ventas la copia en cada venta. */
  sucursal: string | null;
  roles: string[];
  permisos: string[];
  /** Hasta cuándo está bloqueada por intentos fallidos de inicio de sesión; null si no lo está. */
  bloqueadoHasta?: string | null;
}

export interface LoginRespuesta {
  token: string;
  expira: string;
  usuario: Usuario;
}

export interface UsuarioCrear {
  nombre: string;
  apellido: string;
  ci: string | null;
  email: string;
  username: string;
  password: string;
  idRoles: number[];
  sucursal: string | null;
}

export interface UsuarioActualizar {
  nombre: string;
  apellido: string;
  ci: string | null;
  email: string;
  username: string;
  activo: boolean;
  sucursal: string | null;
}

export interface Permiso {
  idPermiso: number;
  codigo: string;
  nombre: string;
  descripcion: string | null;
}

export interface PermisoGuardar {
  codigo: string;
  nombre: string;
  descripcion: string | null;
}

export interface Rol {
  idRol: number;
  nombre: string;
  descripcion: string | null;
  activo: boolean;
  permisos: Permiso[];
}

export interface RolCrear {
  nombre: string;
  descripcion: string | null;
  idPermisos: number[];
}

export interface RolActualizar {
  nombre: string;
  descripcion: string | null;
  activo: boolean;
}

/** Estado de un permiso de uno de los roles del usuario (rol_permiso_usuario). */
export interface AccesoUsuario {
  idRol: number;
  rol: string;
  idPermiso: number;
  permiso: string;
  concedido: boolean;
  fechaAsignacion: string;
  fechaRevocacion: string | null;
}
