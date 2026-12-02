import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { RecursoApi } from '../http/recurso-api';
import {
  Bus, BusGuardar, Ciudad, CiudadGuardar, Departamento, Horario, HorarioGuardar, Plano, PlanoGuardar,
  Ruta, RutaGuardar, Sucursal, SucursalGuardar, Tarifa, TarifaGuardar, TipoServicio, TipoServicioGuardar
} from '../models/catalogo';

/** Un servicio por recurso de Cosmos.Catalogo, siempre a través del gateway. */

@Injectable({ providedIn: 'root' })
export class DepartamentosService extends RecursoApi<Departamento, { nombre: string }> {
  constructor() { super('/api/departamentos'); }
}

@Injectable({ providedIn: 'root' })
export class CiudadesService extends RecursoApi<Ciudad, CiudadGuardar> {
  constructor() { super('/api/ciudades'); }
}

@Injectable({ providedIn: 'root' })
export class SucursalesService extends RecursoApi<Sucursal, SucursalGuardar> {
  constructor() { super('/api/sucursales'); }

  /** Las que se pueden asignar a un usuario. */
  activas(): Observable<Sucursal[]> {
    return this.http.get<Sucursal[]>(this.url(''), { params: { soloActivas: true } });
  }
}

@Injectable({ providedIn: 'root' })
export class RutasService extends RecursoApi<Ruta, RutaGuardar> {
  constructor() { super('/api/rutas'); }
}

@Injectable({ providedIn: 'root' })
export class HorariosService extends RecursoApi<Horario, HorarioGuardar> {
  constructor() { super('/api/horarios'); }
}

@Injectable({ providedIn: 'root' })
export class TiposServicioService extends RecursoApi<TipoServicio, TipoServicioGuardar> {
  constructor() { super('/api/tipos-servicio'); }
}

@Injectable({ providedIn: 'root' })
export class TarifasService extends RecursoApi<Tarifa, TarifaGuardar> {
  constructor() { super('/api/tarifas'); }
}

@Injectable({ providedIn: 'root' })
export class BusesService extends RecursoApi<Bus, BusGuardar> {
  constructor() { super('/api/buses'); }

  /** DELETE en Catálogo es una baja lógica (activo = false); se reactiva editando el bus. */
  darDeBaja(id: number): Observable<void> {
    return this.eliminar(id);
  }

  obtenerPlano(idBus: number): Observable<Plano> {
    return this.http.get<Plano>(this.url(`/${idBus}/plano`));
  }

  guardarPlano(idBus: number, plano: PlanoGuardar): Observable<Plano> {
    return this.http.put<Plano>(this.url(`/${idBus}/plano`), plano);
  }
}
