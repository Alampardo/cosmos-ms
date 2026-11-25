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
export interface IngresosPorPeriodo { rango: Rango; agrupacion: Agrupacion; filas: FilaIngresos[]; totales: FilaIngresos; }
