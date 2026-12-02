import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { api, parametros } from '../http/api';
import { Agrupacion, AnuladosReprogramados, IngresosPorPeriodo, OcupacionPorRuta, VentasPorVendedor } from '../models/reportes';

/** Reportes de Cosmos.Reportes (REPORTES_VER), a través del gateway. Todos exigen el rango desde/hasta. */
@Injectable({ providedIn: 'root' })
export class ReportesService {
  private readonly http = inject(HttpClient);

  ventasPorVendedor(f: { desde: string; hasta: string; sucursal?: string | null }): Observable<VentasPorVendedor> {
    return this.http.get<VentasPorVendedor>(api('/api/reportes/ventas-por-vendedor'), { params: parametros(f) });
  }

  ocupacionPorRuta(f: { desde: string; hasta: string }): Observable<OcupacionPorRuta> {
    return this.http.get<OcupacionPorRuta>(api('/api/reportes/ocupacion-por-ruta'), { params: parametros(f) });
  }

  ingresos(f: { desde: string; hasta: string; agrupacion: Agrupacion }): Observable<IngresosPorPeriodo> {
    return this.http.get<IngresosPorPeriodo>(api('/api/reportes/ingresos'), { params: parametros(f) });
  }

  /** Boletos anulados y reprogramados en el rango, con su motivo y responsable. */
  anuladosReprogramados(f: { desde: string; hasta: string }): Observable<AnuladosReprogramados> {
    return this.http.get<AnuladosReprogramados>(api('/api/reportes/anulados-reprogramados'), { params: parametros(f) });
  }
}
