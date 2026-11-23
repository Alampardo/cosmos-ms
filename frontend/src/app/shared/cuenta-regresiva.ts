import { computed, DestroyRef, inject, signal } from '@angular/core';

/**
 * Cuenta regresiva anclada al reloj local a partir de los segundos que informó el SERVIDOR
 * (segundosRestantes), así una diferencia entre el reloj del navegador y el del servidor no la
 * adelanta ni la atrasa. Se detiene sola al salir de la pantalla.
 */
export class CuentaRegresiva {
  private limite = 0;
  private reloj?: ReturnType<typeof setInterval>;
  readonly segundos = signal(0);
  readonly vencida = computed(() => this.segundos() <= 0);
  /** "mm:ss" */
  readonly texto = computed(() => {
    const s = this.segundos();
    return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;
  });

  constructor(private readonly alVencer?: () => void) {
    inject(DestroyRef).onDestroy(() => this.detener());
  }

  iniciar(segundosDelServidor: number): void {
    this.detener();
    this.limite = Date.now() + segundosDelServidor * 1000;
    this.actualizar();
    if (this.segundos() > 0) this.reloj = setInterval(() => this.actualizar(), 250);
  }

  detener(): void {
    clearInterval(this.reloj);
    this.reloj = undefined;
  }

  private actualizar(): void {
    const s = Math.max(0, Math.ceil((this.limite - Date.now()) / 1000));
    if (s !== this.segundos()) this.segundos.set(s);
    if (s === 0 && this.reloj) {
      this.detener();
      this.alVencer?.();
    }
  }
}
