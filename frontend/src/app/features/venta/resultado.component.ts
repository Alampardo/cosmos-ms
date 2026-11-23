import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { catchError, last, of, switchMap, takeWhile, timer } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { Pago, Reserva, Venta } from '../../core/models/ventas';
import { PagosService, ReservasService, VentasService } from '../../core/services/ventas.services';
import { IconoComponent } from '../../shared/icono.component';
import { AlertaComponent } from '../../shared/ui.components';
import { BoletoComponent, descargarBoleto } from './boleto.component';
import { baseDe, modoDe } from './compra.service';

/** Resultado del recurso: boletos emitidos, pago rechazado o reserva vencida. */
@Component({
  selector: 'app-resultado',
  imports: [CurrencyPipe, RouterLink, IconoComponent, AlertaComponent, BoletoComponent],
  template: `
    <div class="pagina resultado">
      <app-alerta [mensaje]="error()" />
      @if (reserva(); as r) {
        @switch (r.estado) {
          @case ('CONFIRMADA') {
            @if (venta(); as v) {
              <section class="tarjeta aviso-grande aviso-grande--ok no-imprimir">
                <span class="icono"><app-icono nombre="check" [tamano]="30" /></span>
                <div>
                  <h1>¡Compra confirmada!</h1>
                  <p>Se emitieron {{ v.boletos.length }} {{ v.boletos.length === 1 ? 'boleto' : 'boletos' }} · venta #{{ v.idVenta }} ·
                    {{ v.total | currency: 'BOB' : 'Bs ' : '1.2-2' }} · {{ v.origenConfirmacion === 'PAGOS' ? 'pagado con QR' : 'cobrado en efectivo' }}</p>
                </div>
              </section>
              <div class="acciones no-imprimir">
                <button class="btn" (click)="descargarTodos(v)"><app-icono nombre="descargar" [tamano]="16" /> Descargar boletos (PNG)</button>
                <button class="btn btn--secundario" (click)="imprimir()">Imprimir o guardar en PDF</button>
                <a class="btn btn--fantasma" [routerLink]="[base]">Nueva búsqueda</a>
              </div>
              <div class="boletos">
                @for (b of v.boletos; track b.idBoleto) {
                  <div class="boleto-con-accion">
                    <app-boleto [venta]="v" [boleto]="b" />
                    <button class="btn btn--fantasma btn--sm no-imprimir" (click)="descargar(v, b.idBoleto)">Descargar este boleto</button>
                  </div>
                }
              </div>
            } @else { <p class="cargando">Cargando sus boletos…</p> }
          }
          @case ('CANCELADA') {
            <section class="tarjeta aviso-grande aviso-grande--error">
              <span class="icono"><app-icono nombre="alerta" [tamano]="30" /></span>
              <div>
                <h1>{{ rechazo() ? 'El pago fue rechazado' : 'La reserva fue cancelada' }}</h1>
                @if (rechazo(); as p) { <p><strong>Motivo:</strong> {{ p.motivo }}</p> }
                <p>Los asientos {{ asientos(r) }} quedaron libres. No se cobró nada.</p>
                <a class="btn" [routerLink]="[base, 'viajes', r.idViaje, 'asientos']">Volver a elegir asientos</a>
              </div>
            </section>
          }
          @case ('EXPIRADA') {
            <section class="tarjeta aviso-grande aviso-grande--aviso">
              <span class="icono"><app-icono nombre="reloj" [tamano]="30" /></span>
              <div>
                <h1>La reserva expiró</h1>
                <p>Pasaron los 15 minutos sin que se confirmara el pago. Los asientos {{ asientos(r) }} quedaron libres.</p>
                @if (devuelto(); as p) {
                  <app-alerta tipo="info" [mensaje]="'El pago llegó después del vencimiento: se registró la devolución de Bs ' + p.montoDevuelto.toFixed(2) + '.'" />
                }
                <a class="btn" [routerLink]="[base]">Volver a buscar</a>
              </div>
            </section>
          }
          @default {
            <section class="tarjeta aviso-grande">
              <div>
                <h1>Su reserva sigue pendiente</h1>
                <p>Todavía no se confirmó el pago.</p>
                <a class="btn" [routerLink]="[base, 'reservas', r.idReserva, base === '/ventanilla' ? 'cobro' : 'pago']">Volver al pago</a>
              </div>
            </section>
          }
        }
      } @else if (!error()) { <p class="cargando">Consultando…</p> }
    </div>`,
  styles: `
    .resultado { max-width: 960px; }
    .aviso-grande { display: flex; gap: 1.1rem; align-items: flex-start; padding: 1.4rem 1.5rem; border-left: 6px solid var(--c-info);
      h1 { margin-bottom: .35rem; } p { margin: 0 0 .6rem; color: var(--c-texto-2); } .btn { margin-top: .4rem; } }
    .aviso-grande--ok { border-left-color: var(--c-ok); .icono { background: var(--c-ok-suave); color: var(--c-ok); } }
    .aviso-grande--error { border-left-color: var(--c-peligro); .icono { background: var(--c-peligro-suave); color: var(--c-peligro); } }
    .aviso-grande--aviso { border-left-color: var(--c-aviso); .icono { background: var(--c-aviso-suave); color: var(--c-aviso); } }
    .icono { width: 54px; height: 54px; border-radius: 50%; display: grid; place-items: center; flex: none; background: var(--c-info-suave); color: var(--c-info); }
    .acciones { display: flex; flex-wrap: wrap; gap: .6rem; }
    .boletos { display: grid; gap: 1rem; }
    .boleto-con-accion { display: grid; gap: .35rem; justify-items: end; app-boleto { width: 100%; } }
    @media (max-width: 600px) { .aviso-grande { flex-direction: column; } .acciones .btn { flex: 1 1 100%; } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ResultadoComponent {
  private readonly ventas = inject(VentasService);
  private readonly pagos = inject(PagosService);
  private readonly ruta = inject(ActivatedRoute);

  protected readonly base = baseDe(modoDe(this.ruta));
  protected readonly reserva = signal<Reserva | null>(null);
  protected readonly venta = signal<Venta | null>(null);
  protected readonly rechazo = signal<Pago | null>(null);
  protected readonly devuelto = signal<Pago | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    const id = Number(this.ruta.snapshot.paramMap.get('idReserva'));
    // Si la reserva está a segundos de vencer (se llegó aquí al terminar la cuenta regresiva), se vuelve
    // a consultar unas veces hasta que Ventas la informe EXPIRADA.
    const reservas = inject(ReservasService);
    timer(0, 1500).pipe(
      switchMap(() => reservas.obtener(id)),
      takeWhile((r, i) => r.estado === 'PENDIENTE' && r.segundosRestantes <= 5 && i < 6, true),
      last(),
      takeUntilDestroyed()
    ).subscribe({
      next: r => {
        this.reserva.set(r);
        if (r.estado === 'CONFIRMADA' && r.idVenta)
          this.ventas.obtener(r.idVenta).subscribe({ next: v => this.venta.set(v), error: e => this.error.set(mensajeDeError(e)) });
        if (r.estado === 'CANCELADA' || r.estado === 'EXPIRADA')
          // El motivo del rechazo (o la devolución de un pago tardío) lo sabe Pagos.
          this.pagos.deReserva(id).pipe(catchError(() => of([] as Pago[]))).subscribe(pagos => {
            this.rechazo.set(pagos.find(p => p.estado === 'RECHAZADO') ?? null);
            this.devuelto.set(pagos.find(p => p.montoDevuelto > 0) ?? null);
          });
      },
      error: e => this.error.set(mensajeDeError(e))
    });
  }

  protected asientos = (r: Reserva) => r.asientos.map(a => a.numeroAsiento).join(', ');

  protected descargar(v: Venta, idBoleto: number): void {
    void descargarBoleto(v, v.boletos.find(b => b.idBoleto === idBoleto)!);
  }

  protected async descargarTodos(v: Venta): Promise<void> {
    for (const b of v.boletos.filter(x => x.estado === 'VIGENTE')) await descargarBoleto(v, b);
  }

  protected imprimir(): void { window.print(); }
}
