import { DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';
import { mensajeDeError } from '../core/http/api';
import { ConfirmacionService } from '../core/ui/confirmacion.service';
import { NotificacionesService } from '../core/ui/notificaciones.service';
import { Listado } from './listado';

/** Comportamiento común de las pantallas de listado: carga, recarga y acciones con confirmación. */
export abstract class PaginaListado<T> {
  protected readonly notif = inject(NotificacionesService);
  private readonly confirmacion = inject(ConfirmacionService);
  private readonly destroyRef = inject(DestroyRef);

  protected abstract readonly listado: Listado<T>;
  /** Fuente de los datos del listado (el servicio del recurso). */
  protected abstract fuente(): Observable<T[]>;

  protected recargar(): void {
    this.listado.cargando.set(true);
    this.fuente().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: d => this.listado.cargar(d),
      error: e => this.listado.fallo(mensajeDeError(e))
    });
  }

  /**
   * Pide confirmación, ejecuta y recarga. Si el backend se niega (p. ej. 409 "la ruta tiene
   * horarios"), muestra su mensaje.
   */
  protected async confirmarYEjecutar(titulo: string, mensaje: string, accion: string, operacion: () => Observable<unknown>, exito: string): Promise<void> {
    if (!(await this.confirmacion.preguntar(titulo, mensaje, accion))) return;
    operacion().pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.notif.exito(exito);
        this.recargar();
      },
      error: e => this.notif.error(e)
    });
  }
}
