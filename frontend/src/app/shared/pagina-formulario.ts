import { DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { finalize, Observable } from 'rxjs';
import { mensajeDeError } from '../core/http/api';
import { NotificacionesService } from '../core/ui/notificaciones.service';

/**
 * Comportamiento común de las pantallas de alta / edición: id de la ruta, carga, envío con
 * validación previa, estado "guardando" y el mensaje de error del backend.
 */
export abstract class PaginaFormulario {
  protected readonly router = inject(Router);
  protected readonly ruta = inject(ActivatedRoute);
  protected readonly notif = inject(NotificacionesService);
  private readonly destroyRef = inject(DestroyRef);

  /** id de la URL (".../:id/editar"), o null en el alta. */
  protected readonly id: number | null = this.ruta.snapshot.paramMap.has('id') ? Number(this.ruta.snapshot.paramMap.get('id')) : null;
  protected readonly esEdicion = this.id !== null;

  protected readonly cargando = signal(false);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Carga datos para la pantalla; si falla, muestra el error en la página. */
  protected cargar<T>(fuente: Observable<T>, alRecibir: (datos: T) => void): void {
    this.cargando.set(true);
    fuente.pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false))).subscribe({
      next: alRecibir,
      error: e => this.error.set(mensajeDeError(e))
    });
  }

  /** Valida el formulario y ejecuta la operación; el error del backend queda en error(). */
  protected enviar<T>(form: AbstractControl, operacion: () => Observable<T>, alTerminar: (r: T) => void): void {
    form.markAllAsTouched();
    if (form.invalid) {
      this.error.set('Revise los campos marcados en rojo.');
      return;
    }
    this.error.set(null);
    this.guardando.set(true);
    operacion().pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.guardando.set(false))).subscribe({
      next: alTerminar,
      error: e => this.error.set(mensajeDeError(e))
    });
  }

  protected volver(ruta: string, mensaje?: string): void {
    if (mensaje) this.notif.exito(mensaje);
    void this.router.navigate([ruta]);
  }
}

/** Convierte "" en null (campos opcionales de texto). */
export const vacioANull = (v: string | null | undefined): string | null => (v?.trim() ? v.trim() : null);
