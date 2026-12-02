import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { api, parametros } from '../http/api';
import {
  BoletoHistorial, ClienteFicha, ClienteGuardar, CrearReserva, EstadoBoleto, EstadoVenta, EstadoViaje, Pago, Pagina, PlanoViaje, Reserva, Venta,
  VentaResumen, Viaje
} from '../models/ventas';

/**
 * Un servicio por recurso de Cosmos.Ventas y Cosmos.Pagos, siempre a través del gateway.
 * Los listados que crecen (viajes, ventas, boletos) se piden por página: el backend pagina en la base.
 */

export interface PaginaPedida { pagina: number; tamano: number; }

@Injectable({ providedIn: 'root' })
export class ViajesService {
  private readonly http = inject(HttpClient);

  /** Búsqueda del comprador: viajes programados con salida futura, con tarifa y asientos libres. */
  buscar(filtros: { idOrigen?: number | null; idDestino?: number | null; fecha?: string | null } & PaginaPedida): Observable<Pagina<Viaje>> {
    return this.http.get<Pagina<Viaje>>(api('/api/viajes'), { params: parametros(filtros) });
  }

  /** Gestión (VIAJES_PROGRAMAR): todos los viajes con filtros por fecha, ruta y estado. */
  gestion(filtros: { desde?: string | null; hasta?: string | null; idRuta?: number | null; estado?: EstadoViaje | null } & PaginaPedida): Observable<Pagina<Viaje>> {
    return this.http.get<Pagina<Viaje>>(api('/api/viajes/gestion'), { params: parametros(filtros) });
  }

  obtener(id: number): Observable<Viaje> {
    return this.http.get<Viaje>(api(`/api/viajes/${id}`));
  }

  /** Plano del viaje con el estado de cada asiento (libera antes las reservas vencidas). */
  plano(id: number): Observable<PlanoViaje> {
    return this.http.get<PlanoViaje>(api(`/api/viajes/${id}/asientos`));
  }

  /** Programa un viaje: Ventas copia el plano del bus desde Catálogo. */
  programar(dto: { idHorario: number; idBus: number; fechaSalida: string }): Observable<Viaje> {
    return this.http.post<Viaje>(api('/api/viajes'), dto);
  }
}

@Injectable({ providedIn: 'root' })
export class ReservasService {
  private readonly http = inject(HttpClient);

  /** Bloquea los asientos (15 minutos) y cotiza el precio. */
  crear(dto: CrearReserva): Observable<Reserva> {
    return this.http.post<Reserva>(api('/api/reservas'), dto);
  }

  obtener(id: number): Observable<Reserva> {
    return this.http.get<Reserva>(api(`/api/reservas/${id}`));
  }

  cancelar(id: number): Observable<void> {
    return this.http.delete<void>(api(`/api/reservas/${id}`));
  }

  /** Venta en ventanilla: el vendedor cobró en efectivo y confirma sin pasar por Pagos (VENTAS_EFECTIVO). */
  confirmarEnEfectivo(id: number): Observable<Venta> {
    return this.http.post<Venta>(api(`/api/reservas/${id}/confirmar`), null);
  }
}

@Injectable({ providedIn: 'root' })
export class VentasService {
  private readonly http = inject(HttpClient);

  /** Ventas propias (con VENTAS_VER, todas), paginadas en el backend. idCliente: las compras de un cliente. */
  listar(filtros: { desde?: string | null; hasta?: string | null; estado?: EstadoVenta | null; q?: string | null; idCliente?: number | null } & PaginaPedida): Observable<Pagina<VentaResumen>> {
    return this.http.get<Pagina<VentaResumen>>(api('/api/ventas'), { params: parametros(filtros) });
  }

  /** Venta con sus boletos (cada uno con su QR). */
  obtener(id: number): Observable<Venta> {
    return this.http.get<Venta>(api(`/api/ventas/${id}`));
  }

  /** Anula boletos (todos los vigentes si no se indican) con su motivo (VENTAS_ANULAR). */
  anular(id: number, motivo: string, idBoletos?: number[]): Observable<Venta> {
    return this.http.post<Venta>(api(`/api/ventas/${id}/anular`), { motivo, idBoletos });
  }

  /** Traslada un boleto vigente a otro viaje de la misma ruta y tipo de servicio (VENTAS_ANULAR). */
  reprogramar(idBoleto: number, dto: { idViaje: number; numeroAsiento: number; motivo: string }): Observable<Venta> {
    return this.http.post<Venta>(api(`/api/boletos/${idBoleto}/reprogramar`), dto);
  }
}

/** Gestión de clientes en Cosmos.Ventas (CLIENTES_GESTIONAR). */
@Injectable({ providedIn: 'root' })
export class ClientesService {
  private readonly http = inject(HttpClient);

  /** Búsqueda por documento, nombre, teléfono o correo, paginada en el backend. */
  listar(filtros: { q?: string | null } & PaginaPedida): Observable<Pagina<ClienteFicha>> {
    return this.http.get<Pagina<ClienteFicha>>(api('/api/clientes'), { params: parametros(filtros) });
  }

  /** Cliente ya registrado con ese documento exacto, o null. */
  porDocumento(documento: string): Observable<ClienteFicha | null> {
    return this.http.get<Pagina<ClienteFicha>>(api('/api/clientes'), { params: parametros({ documento, pagina: 1, tamano: 1 }) })
      .pipe(map(p => p.items[0] ?? null));
  }

  obtener(id: number): Observable<ClienteFicha> {
    return this.http.get<ClienteFicha>(api(`/api/clientes/${id}`));
  }

  crear(dto: ClienteGuardar): Observable<ClienteFicha> {
    return this.http.post<ClienteFicha>(api('/api/clientes'), dto);
  }

  actualizar(id: number, dto: ClienteGuardar): Observable<ClienteFicha> {
    return this.http.put<ClienteFicha>(api(`/api/clientes/${id}`), dto);
  }

  /** Solo si el cliente no tiene reservas ni compras (si no, 409). */
  eliminar(id: number): Observable<void> {
    return this.http.delete<void>(api(`/api/clientes/${id}`));
  }
}

@Injectable({ providedIn: 'root' })
export class BoletosService {
  private readonly http = inject(HttpClient);

  /** Historial de boletos de las compras del usuario, paginado en el backend. */
  historial(filtros: { estado?: EstadoBoleto | null; proximos?: boolean } & PaginaPedida): Observable<Pagina<BoletoHistorial>> {
    return this.http.get<Pagina<BoletoHistorial>>(api('/api/boletos'), { params: parametros(filtros) });
  }
}

@Injectable({ providedIn: 'root' })
export class PagosService {
  private readonly http = inject(HttpClient);

  /** Pide el cobro de la reserva. Solo se envía el id: el monto lo consulta Pagos a Ventas. Idempotente. */
  cobrar(idReserva: number): Observable<Pago> {
    return this.http.post<Pago>(api('/api/pagos'), { idReserva });
  }

  /** Estado del pago (mientras espera, Pagos verifica con la pasarela antes de responder). */
  obtener(id: number): Observable<Pago> {
    return this.http.get<Pago>(api(`/api/pagos/${id}`));
  }

  deReserva(idReserva: number): Observable<Pago[]> {
    return this.http.get<Pago[]>(api('/api/pagos'), { params: parametros({ idReserva }) });
  }
}
