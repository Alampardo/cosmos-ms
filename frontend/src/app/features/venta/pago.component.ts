import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription, switchMap, takeWhile, timer } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { Pago, Reserva } from '../../core/models/ventas';
import { PagosService, ReservasService } from '../../core/services/ventas.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { CuentaRegresiva } from '../../shared/cuenta-regresiva';
import { AlertaComponent } from '../../shared/ui.components';
import { baseDe, CompraService, modoDe } from './compra.service';
import { ResumenReservaComponent } from './resumen-reserva.component';

const CADA_MS = 3000;

/**
 * Pago con QR. Consulta el estado del pago cada 3 s y se actualiza sola. El polling se detiene
 * cuando el pago se resuelve, cuando vence la reserva y al salir de la pantalla (takeUntilDestroyed).
 * Al confirmarse, espera a que Ventas emita los boletos (evento pago.confirmado) y pasa al resultado.
 */
@Component({
  selector: 'app-pago',
  imports: [CurrencyPipe, DatePipe, RouterLink, AlertaComponent, ResumenReservaComponent],
  template: `
    <div class="pagina">
      <header class="encabezado"><div><h1>Pago con QR</h1><p>Escanee el código con la app de su banco o billetera.</p></div></header>
      <app-alerta [mensaje]="error()" />

      @if (pago(); as p) {
        <div class="pago">
          <section class="tarjeta qr">
            <div class="reloj" [class.reloj--urgente]="cuenta.segundos() <= 120" role="timer" aria-live="off">
              <span class="texto-2">Tiempo para pagar</span>
              <strong>{{ cuenta.texto() }}</strong>
              <div class="reloj__barra"><span [style.width.%]="porcentaje()"></span></div>
            </div>

            @if (p.qr) { <img class="qr__imagen" [src]="p.qr" alt="Código QR de pago" width="232" height="232" /> }

            <dl class="datos">
              <dt>Monto</dt><dd class="monto">{{ p.monto | currency: 'BOB' : 'Bs ' : '1.2-2' }}</dd>
              <dt>Referencia</dt><dd class="mono">{{ p.identificador }}</dd>
              @if (p.codigoRecaudacion) { <dt>Código de recaudación</dt><dd class="mono">{{ p.codigoRecaudacion }}</dd> }
            </dl>

            <div class="estado" [class.estado--ok]="fase() === 'emitiendo'" aria-live="polite">
              <span class="pulso" aria-hidden="true"></span>
              @switch (fase()) {
                @case ('emitiendo') { Pago acreditado. Emitiendo sus boletos… }
                @default { Esperando el pago · se consulta cada 3 s @if (ultima(); as u) { <span class="texto-3">(última: {{ u | date: 'HH:mm:ss' }})</span> } }
              }
            </div>

            @if (p.urlPasarela) {
              @if (p.pasarela === 'SIMULADA') {
                <a class="btn btn--secundario simulador" [href]="p.urlPasarela" target="_blank" rel="noopener">
                  Abrir el simulador de pago <span aria-hidden="true">↗</span>
                </a>
                <p class="texto-3 ayuda">Se abre en otra ventana. Allí puede marcar el pago como exitoso o rechazado; esta pantalla se actualiza sola.</p>
              } @else {
                <!-- Pasarela real (Libélula): el QR es el qr_simple_url que devolvió; aquí, otros medios de pago. -->
                <a class="btn btn--secundario simulador" [href]="p.urlPasarela" target="_blank" rel="noopener">
                  Pagar con tarjeta u otro medio <span aria-hidden="true">↗</span>
                </a>
                <p class="texto-3 ayuda">Se abre la pasarela de pagos en otra ventana. Al acreditarse el pago, esta pantalla se actualiza sola.</p>
              }
            }
          </section>

          <aside class="lateral-pago">
            @if (reserva(); as r) { <app-resumen-reserva [reserva]="r" /> }
            <button type="button" class="btn btn--fantasma" (click)="cancelar()" [disabled]="fase() === 'emitiendo'">Cancelar la reserva</button>
          </aside>
        </div>
      } @else if (!error()) {
        <p class="cargando">Generando el cobro…</p>
      } @else {
        <a class="btn btn--secundario" [routerLink]="[base]">Volver a buscar</a>
      }
    </div>`,
  styleUrl: './pago.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PagoComponent {
  private readonly pagos = inject(PagosService);
  private readonly reservas = inject(ReservasService);
  private readonly compra = inject(CompraService);
  private readonly confirmacion = inject(ConfirmacionService);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly base = baseDe(modoDe(this.ruta));
  private readonly idReserva = Number(this.ruta.snapshot.paramMap.get('idReserva'));

  protected readonly reserva = signal<Reserva | null>(null);
  protected readonly pago = signal<Pago | null>(null);
  protected readonly fase = signal<'esperando' | 'emitiendo'>('esperando');
  protected readonly ultima = signal<Date | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly cuenta = new CuentaRegresiva(() => this.alVencer());
  private duracionTotal = 900;
  private sondeo?: Subscription;

  protected readonly porcentaje = computed(() => Math.min(100, (this.cuenta.segundos() / this.duracionTotal) * 100));

  constructor() {
    this.reservas.obtener(this.idReserva).pipe(takeUntilDestroyed()).subscribe({
      next: r => {
        this.reserva.set(r);
        if (r.estado !== 'PENDIENTE') { this.irAlResultado(); return; }
        this.duracionTotal = Math.max(1, Math.round((new Date(r.expiraEn).getTime() - new Date(r.fechaCreacion).getTime()) / 1000));
        // Pide el cobro: solo el id de la reserva. Si ya había uno pendiente, Pagos devuelve el mismo QR.
        this.pagos.cobrar(this.idReserva).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
          next: p => { this.pago.set(p); this.cuenta.iniciar(p.segundosRestantes || r.segundosRestantes); this.sondear(p.idPago); },
          error: e => this.error.set(mensajeDeError(e))
        });
      },
      error: e => this.error.set(mensajeDeError(e))
    });
    this.destroyRef.onDestroy(() => this.detener());
  }

  /** Polling cada 3 s mientras el pago esté PENDIENTE (takeWhile corta en el primer estado final). */
  private sondear(idPago: number): void {
    this.detener();
    this.sondeo = timer(CADA_MS, CADA_MS).pipe(
      switchMap(() => this.pagos.obtener(idPago)),
      takeWhile(p => p.estado === 'PENDIENTE', true)
    ).subscribe({
      next: p => { this.pago.set(p); this.ultima.set(new Date()); this.alCambiar(p); },
      error: () => this.sondear(idPago) // fallo de red puntual: se sigue intentando
    });
  }

  private alCambiar(p: Pago): void {
    if (p.estado === 'PENDIENTE') return;
    this.detener();
    if (p.estado === 'CONFIRMADO') this.esperarBoletos();
    else this.irAlResultado(); // RECHAZADO, VENCIDO, DEVUELTO, ERROR
  }

  /** El pago se acreditó; Ventas emite los boletos al consumir pago.confirmado (asíncrono). */
  private esperarBoletos(): void {
    this.fase.set('emitiendo');
    this.cuenta.detener();
    this.sondeo = timer(0, 1000).pipe(
      switchMap(() => this.reservas.obtener(this.idReserva)),
      takeWhile((r, i) => r.estado === 'PENDIENTE' && i < 45, true)
    ).subscribe({ complete: () => this.irAlResultado(), error: () => this.irAlResultado() });
  }

  /** Venció la reserva: se deja de consultar; una última verificación por si se pagó en el último segundo. */
  private alVencer(): void {
    const p = this.pago();
    this.detener();
    if (!p) { this.irAlResultado(); return; }
    // Margen de 1,5 s: el reloj local llega a 00:00 apenas antes que el vencimiento en el servidor.
    timer(1500).pipe(switchMap(() => this.pagos.obtener(p.idPago)), takeUntilDestroyed(this.destroyRef)).subscribe({
      next: ultimo => { this.pago.set(ultimo); ultimo.estado === 'CONFIRMADO' ? this.esperarBoletos() : this.irAlResultado(); },
      error: () => this.irAlResultado()
    });
  }

  protected async cancelar(): Promise<void> {
    if (!(await this.confirmacion.preguntar('Cancelar la reserva', 'Los asientos quedarán libres para otros pasajeros. Si ya pagó el QR, no cancele: espere la confirmación.', 'Cancelar reserva'))) return;
    this.detener();
    this.reservas.cancelar(this.idReserva).subscribe({ next: () => this.irAlResultado(), error: e => this.error.set(mensajeDeError(e)) });
  }

  private detener(): void {
    this.sondeo?.unsubscribe();
    this.sondeo = undefined;
  }

  private irAlResultado(): void {
    this.detener();
    this.cuenta.detener();
    this.compra.limpiar();
    void this.router.navigate([this.base, 'reservas', this.idReserva, 'resultado'], { replaceUrl: true });
  }
}
