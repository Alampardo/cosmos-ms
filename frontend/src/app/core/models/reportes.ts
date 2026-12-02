/** Contratos de Cosmos.Reportes (modelo de lectura CQRS en MongoDB). Fechas "yyyy-MM-dd". */

export interface Rango { desde: string; hasta: string; }

export interface FilaVentasVendedor {
  sucursal: string;
  vendedor: string;
  canal: string;
  ventas: number;
  boletosEmitidos: number;
  montoEmitido: number;
  boletosAnulados: number;
  montoAnulado: number;
  montoNeto: number;
}
export interface VentasPorVendedor { rango: Rango; filas: FilaVentasVendedor[]; totales: FilaVentasVendedor; }

export interface FilaOcupacionRuta {
  idRuta: number;
  ruta: string;
  viajes: number;
  asientosOfrecidos: number;
  asientosVendidos: number;
  ocupacionPorcentaje: number;
  ingresos: number;
}
export interface OcupacionPorRuta { rango: Rango; filas: FilaOcupacionRuta[]; totales: FilaOcupacionRuta; viajesSinCapacidad: number; }

export type Agrupacion = 'dia' | 'semana' | 'mes';

export interface FilaIngresos {
  periodo: string;
  inicio: string;
  fin: string;
  boletosEmitidos: number;
  montoEmitido: number;
  ventanilla: number;
  enLinea: number;
  boletosAnulados: number;
  montoAnulado: number;
  montoNeto: number;
  pagosAcreditados: number;
}
/** HU44: un boleto anulado o reprogramado, con su motivo y quién lo hizo. */
export interface FilaAnuladoReprogramado {
  fecha: string; tipo: 'ANULADO' | 'REPROGRAMADO'; codigo: string; ruta: string; fechaHoraSalida: string; numeroAsiento: number;
  cliente: string; vendedor: string; precio: number; motivo: string | null; responsable: string | null; reprogramadoA: string | null;
}
export interface AnuladosReprogramados { rango: Rango; filas: FilaAnuladoReprogramado[]; anulados: number; montoAnulado: number; reprogramados: number; }

export interface IngresosPorPeriodo { rango: Rango; agrupacion: Agrupacion; filas: FilaIngresos[]; totales: FilaIngresos; }
