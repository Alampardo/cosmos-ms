import { HttpClient } from '@angular/common/http';
import { inject } from '@angular/core';
import { Observable } from 'rxjs';
import { api, Filtros, parametros } from './api';

/**
 * Base de los servicios por recurso: CRUD tipado contra el gateway. Cada recurso tiene su propio
 * servicio (RutasService, BusesService...) que hereda de aquí y agrega sus operaciones propias.
 * Los componentes nunca usan HttpClient directamente.
 */
export abstract class RecursoApi<T, TCrear, TActualizar = TCrear> {
  protected readonly http = inject(HttpClient);

  protected constructor(protected readonly ruta: string) {}

  listar(filtros?: Filtros): Observable<T[]> {
    return this.http.get<T[]>(api(this.ruta), { params: parametros(filtros) });
  }

  obtener(id: number): Observable<T> {
    return this.http.get<T>(api(`${this.ruta}/${id}`));
  }

  crear(dto: TCrear): Observable<T> {
    return this.http.post<T>(api(this.ruta), dto);
  }

  actualizar(id: number, dto: TActualizar): Observable<T> {
    return this.http.put<T>(api(`${this.ruta}/${id}`), dto);
  }

  eliminar(id: number): Observable<void> {
    return this.http.delete<void>(api(`${this.ruta}/${id}`));
  }

  protected url(sufijo: string): string {
    return api(`${this.ruta}${sufijo}`);
  }
}
