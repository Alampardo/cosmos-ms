/** Contratos de Cosmos.Catalogo (DTOs del backend, en camelCase). */

export interface Departamento {
  idDepartamento: number;
  nombre: string;
}

export interface Ciudad {
  idCiudad: number;
  nombre: string;
  idDepartamento: number;
  departamento: string;
}

export interface CiudadGuardar {
  idDepartamento: number;
  nombre: string;
}

/** Parada de paso (informativa): no se vende hasta ella. */
export interface Parada {
  orden: number;
  nombre: string;
  minutosDesdeOrigen: number;
}

export interface Ruta {
  idRuta: number;
  idCiudadOrigen: number;
  origen: string;
  idCiudadDestino: number;
  destino: string;
  distanciaKm: number;
  tiempoEstimadoMin: number;
  activo: boolean;
  paradas: Parada[];
}

export interface RutaGuardar {
  idCiudadOrigen: number;
  idCiudadDestino: number;
  distanciaKm: number;
  tiempoEstimadoMin: number;
  activo: boolean;
  /** Se ordenan por minutos en el servidor. Si se omite, la ruta conserva las que tenía. */
  paradas?: { nombre: string; minutosDesdeOrigen: number }[];
}

/** Terminal u oficina de venta. Su nombre no cambia: lo guardan los usuarios y las ventas. */
export interface Sucursal {
  idSucursal: number;
  nombre: string;
  idCiudad: number;
  ciudad: string;
  departamento: string;
  direccion: string | null;
  activo: boolean;
}

export interface SucursalGuardar {
  nombre: string;
  idCiudad: number;
  direccion: string | null;
  activo: boolean;
}

export const DIAS = ['LUN', 'MAR', 'MIE', 'JUE', 'VIE', 'SAB', 'DOM'] as const;
export type Dia = (typeof DIAS)[number];

export interface Horario {
  idHorario: number;
  idRuta: number;
  origen: string;
  destino: string;
  /** "HH:mm:ss" */
  horaSalida: string;
  horaLlegada: string;
  llegaDiaSiguiente: boolean;
  duracionMin: number;
  dias: Dia[];
  activo: boolean;
}

export interface HorarioGuardar {
  idRuta: number;
  horaSalida: string;
  horaLlegada: string;
  dias: Dia[];
  activo: boolean;
}

export interface TipoServicio {
  idTipoServicio: number;
  nombre: string;
  descripcion: string | null;
}

export interface TipoServicioGuardar {
  nombre: string;
  descripcion: string | null;
}

export interface Tarifa {
  idTarifa: number;
  idRuta: number;
  origen: string;
  destino: string;
  idTipoServicio: number;
  tipoServicio: string;
  precio: number;
  /** "yyyy-MM-dd" */
  vigenteDesde: string;
  vigenteHasta: string | null;
}

export interface TarifaGuardar {
  idRuta: number;
  idTipoServicio: number;
  precio: number;
  vigenteDesde: string;
  vigenteHasta: string | null;
}

export interface Bus {
  idBus: number;
  numeroInterno: string;
  placa: string;
  marca: string;
  modelo: string;
  anio: number;
  idTipoServicio: number;
  tipoServicio: string;
  activo: boolean;
  totalAsientos: number;
}

export interface BusGuardar {
  numeroInterno: string;
  placa: string;
  marca: string;
  modelo: string;
  anio: number;
  idTipoServicio: number;
  activo: boolean;
}

export type Ubicacion = 'VENTANA' | 'PASILLO';

export interface Asiento {
  idAsiento: number;
  numero: number;
  piso: number;
  fila: number;
  columna: number;
  ubicacion: Ubicacion;
}

export interface Plano {
  idBus: number;
  numeroInterno: string;
  placa: string;
  idTipoServicio: number;
  tipoServicio: string;
  descripcion: string | null;
  cantidadPisos: number;
  totalAsientos: number;
  asientos: Asiento[];
}

export interface AsientoGuardar {
  numero: number;
  piso: number;
  fila: number;
  columna: number;
  ubicacion: Ubicacion;
}

export interface PlanoGuardar {
  descripcion: string | null;
  cantidadPisos: number;
  asientos: AsientoGuardar[];
}
