/** Contratos de Cosmos.Ventas y Cosmos.Pagos (DTOs del backend, en camelCase). */

/** Página de resultados paginada en el backend. */
export interface Pagina<T> {
  items: T[];
  total: number;
  pagina: number;
  tamano: number;
  paginas: number;
}

export type EstadoViaje = 'PROGRAMADO' | 'EN_CURSO' | 'FINALIZADO' | 'CANCELADO';
export type EstadoAsiento = 'LIBRE' | 'RESERVADO' | 'VENDIDO';
export type EstadoReserva = 'PENDIENTE' | 'CONFIRMADA' | 'EXPIRADA' | 'CANCELADA';
export type EstadoVenta = 'CONFIRMADA' | 'ANULADA';
export type EstadoBoleto = 'VIGENTE' | 'ANULADO' | 'REPROGRAMADO';
export type OrigenConfirmacion = 'DIRECTA' | 'PAGOS';

export interface Viaje {
  idViaje: number;
  idHorario: number;
  idRuta: number;
  idCiudadOrigen: number;
  origen: string;
  idCiudadDestino: number;
  destino: string;
  fechaSalida: string;
  fechaHoraSalida: string;
  fechaHoraLlegada: string;
  idBus: number;
  busNumeroInterno: string;
  busPlaca: string;
  idTipoServicio: number;
  tipoServicio: string;
  estado: EstadoViaje;
  totalAsientos: number;
  asientosLibres: number;
  /** Tarifa vigente hoy; null si Catálogo no la informó. */
  precio: number | null;
}

export interface AsientoViaje {
  numero: number;
  piso: number;
  fila: number;
  columna: number;
  ubicacion: 'VENTANA' | 'PASILLO';
  estado: EstadoAsiento;
}

export interface PlanoViaje {
  idViaje: number;
  origen: string;
  destino: string;
  fechaHoraSalida: string;
  tipoServicio: string;
  busNumeroInterno: string;
  cantidadPisos: number;
  libres: number;
  reservados: number;
  vendidos: number;
  asientos: AsientoViaje[];
}

export interface Persona {
  documento: string;
  nombres: string;
  apellidos: string;
}

export interface PersonaGuardar extends Persona {
  telefono?: string | null;
}

export interface ClienteGuardar extends PersonaGuardar {
  email?: string | null;
  /** Solo en la gestión de clientes (yyyy-MM-dd); la reserva no la envía y no la borra. */
  fechaNacimiento?: string | null;
}

/** Cliente con el resumen de sus compras (gestión de clientes, CLIENTES_GESTIONAR). */
export interface ClienteFicha extends Persona {
  idCliente: number;
  telefono: string | null;
  email: string | null;
  /** yyyy-MM-dd, opcional. */
  fechaNacimiento: string | null;
  /** Años cumplidos, calculados por Ventas al consultar; null sin fecha de nacimiento. */
  edad: number | null;
  fechaRegistro: string;
  /** Todas sus ventas, confirmadas o anuladas. */
  compras: number;
  /** Suma de sus ventas confirmadas. */
  totalComprado: number;
  ultimaCompra: string | null;
  /** False si alguna reserva lo usa: no se elimina para no perder su historia. */
  puedeEliminar: boolean;
}

export interface PasajeroGuardar extends PersonaGuardar {
  fechaNacimiento?: string | null;
}

export interface CrearReserva {
  idViaje: number;
  cliente: ClienteGuardar;
  asientos: { numero: number; pasajero: PasajeroGuardar }[];
}

export interface Reserva {
  idReserva: number;
  idViaje: number;
  origen: string;
  destino: string;
  fechaHoraSalida: string;
  cliente: Persona & { email: string | null; telefono: string | null };
  estado: EstadoReserva;
  fechaCreacion: string;
  expiraEn: string;
  total: number;
  idVenta: number | null;
  asientos: { numeroAsiento: number; pasajero: Persona; precio: number }[];
  /** Calculado por el servidor: la cuenta regresiva no depende del reloj del navegador. */
  segundosRestantes: number;
}

export interface Boleto {
  idBoleto: number;
  codigo: string;
  numeroAsiento: number;
  piso: number;
  ubicacion: string;
  pasajero: Persona;
  precio: number;
  estado: EstadoBoleto;
  fechaAnulacion: string | null;
  motivoAnulacion: string | null;
  /** data:image/png;base64 con el código de verificación. */
  qr: string;
  /** Viaje del boleto: el de la venta, salvo en un boleto reprogramado a otro viaje. */
  viaje?: ViajeResumen | null;
  fechaReprogramacion?: string | null;
  motivoReprogramacion?: string | null;
  /** Boleto del que proviene este por una reprogramación. */
  idBoletoOrigen?: number | null;
}

export interface ViajeResumen {
  idViaje: number; origen: string; destino: string; fechaHoraSalida: string; fechaHoraLlegada: string;
  tipoServicio: string; busNumeroInterno: string; busPlaca: string;
}

export interface Venta {
  idVenta: number;
  idReserva: number;
  fecha: string;
  cliente: Persona;
  usernameVendedor: string;
  origenConfirmacion: OrigenConfirmacion;
  idPago: number | null;
  estado: EstadoVenta;
  total: number;
  viaje: ViajeResumen;
  boletos: Boleto[];
}

export interface VentaResumen {
  idVenta: number;
  idReserva: number;
  fecha: string;
  clienteDocumento: string;
  clienteNombre: string;
  idViaje: number;
  origen: string;
  destino: string;
  fechaHoraSalida: string;
  boletos: number;
  boletosVigentes: number;
  total: number;
  estado: EstadoVenta;
  origenConfirmacion: OrigenConfirmacion;
  usernameVendedor: string;
}

export interface BoletoHistorial {
  idBoleto: number;
  codigo: string;
  idVenta: number;
  fechaCompra: string;
  origen: string;
  destino: string;
  fechaHoraSalida: string;
  tipoServicio: string;
  numeroAsiento: number;
  pasajero: Persona;
  precio: number;
  estado: EstadoBoleto;
}

// ------------------------------------------------------------------ Cosmos.Pagos

export type EstadoPago = 'PENDIENTE' | 'CONFIRMADO' | 'RECHAZADO' | 'VENCIDO' | 'DEVUELTO' | 'ERROR';

export interface Devolucion {
  idDevolucion: number;
  idPago: number;
  monto: number;
  motivo: 'VENTA_FALLIDA' | 'BOLETOS_ANULADOS' | 'MONTO_INCORRECTO';
  detalle: string | null;
  estado: 'PENDIENTE' | 'PROCESADA';
  fechaRegistro: string;
  fechaProceso: string | null;
}

export interface Pago {
  idPago: number;
  idReserva: number;
  username: string;
  monto: number;
  moneda: string;
  pasarela: string;
  identificador: string;
  idTransaccion: string | null;
  codigoRecaudacion: string | null;
  /** Pantalla de la pasarela: la simulada (por el gateway) o la de Libélula (url_pasarela_pagos). */
  urlPasarela: string | null;
  qr: string | null;
  estado: EstadoPago;
  motivo: string | null;
  montoAcreditado: number | null;
  montoDevuelto: number;
  fechaCreacion: string;
  fechaExpiracion: string;
  fechaAcreditacion: string | null;
  devoluciones: Devolucion[];
  segundosRestantes: number;
}
