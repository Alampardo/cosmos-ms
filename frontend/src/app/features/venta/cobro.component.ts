import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { mensajeDeError } from '../../core/http/api';
import { Reserva } from '../../core/models/ventas';
import { ReservasService } from '../../core/services/ventas.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { CuentaRegresiva } from '../../shared/cuenta-regresiva';
import { AlertaComponent } from '../../shared/ui.components';
import { baseDe, CompraService, modoDe } from './compra.service';
import { ResumenReservaComponent } from './resumen-reserva.component';

/** Venta en ventanilla: el vendedor cobra en efectivo y confirma directamente (sin QR ni Pagos). */
@Component({
  selector: 'app-cobro',
  imports: [CurrencyPipe, RouterLink, AlertaComponent, ResumenReservaComponent],
  template: `
    <div class="pagina">
      <header class="encabezado"><div><h1>Cobro en efectivo</h1><p>Cobre el total al cliente y confirme para emitir los boletos.</p></div></header>
      <app-alerta [mensaje]="error()" />
      @if (reserva(); as r) {
        <div class="cobro">
          <section class="tarjeta tarjeta__cuerpo caja">
            <span class="texto-2">Total a cobrar</span>
            <strong class="monto">{{ r.total | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong>
            <div class="reloj" [class.reloj--urgente]="cuenta.segundos() <= 120" role="timer">
              Reserva vigente por <strong>{{ cuenta.texto() }}</strong>
            </div>
            @if (sucursal) {
              <span class="texto-2">Caja: <strong>{{ sucursal }}</strong></span>
            } @else {
              <p class="campo__error" role="alert">Su usuario no tiene sucursal asignada y no puede cobrar en efectivo. Pida a un administrador que se la asigne en Seguridad &gt; Usuarios y vuelva a iniciar sesión.</p>
            }
            <button class="btn confirmar" (click)="confirmar(r)" [disabled]="confirmando() || cuenta.vencida() || !sucursal">
              {{ confirmando() ? 'Emitiendo boletos…' : 'Cobré en efectivo: confirmar la venta' }}
            </button>
            <button class="btn btn--fantasma" (click)="cancelar()" [disabled]="confirmando()">Cancelar la reserva</button>
          </section>
          <app-resumen-reserva [reserva]="r" />
        </div>
      } @else if (!error()) { <p class="cargando">Cargando la reserva…</p> }
      @else { <a class="btn btn--secundario" [routerLink]="[base]">Volver a buscar</a> }
    </div>`,
  styles: `
    .cobro { display: grid; grid-template-columns: minmax(0, 1fr) 360px; gap: 1.1rem; align-items: start; }
    .caja { display: grid; gap: .9rem; justify-items: center; text-align: center; padding: 2rem 1.5rem; }
    .monto { font-size: 2.6rem; color: var(--c-primario); line-height: 1; }
    .reloj { color: var(--c-texto-2); strong { font-variant-numeric: tabular-nums; color: var(--c-texto); } }
    .reloj--urgente strong { color: var(--c-peligro); }
    .confirmar { min-height: 48px; width: min(420px, 100%); background: var(--c-ok); &:hover:not(:disabled) { background: #187049; } }
    @media (max-width: 900px) { .cobro { grid-template-columns: 1fr; } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CobroComponent {
  private readonly reservas = inject(ReservasService);
  private readonly compra = inject(CompraService);
  private readonly confirmacion = inject(ConfirmacionService);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);

  protected readonly base = baseDe(modoDe(this.ruta));
  private readonly idReserva = Number(this.ruta.snapshot.paramMap.get('idReserva'));
  protected readonly reserva = signal<Reserva | null>(null);
  protected readonly confirmando = signal(false);
  /** Caja donde entra el efectivo (claim "sucursal"). Sin ella, Ventas rechaza la confirmación. */
  protected readonly sucursal = inject(AuthService).usuario()?.sucursal ?? null;
  protected readonly error = signal<string | null>(null);
  protected readonly cuenta = new CuentaRegresiva(() => this.irAlResultado());

  constructor() {
    this.reservas.obtener(this.idReserva).pipe(takeUntilDestroyed()).subscribe({
      next: r => {
        this.reserva.set(r);
        if (r.estado !== 'PENDIENTE') this.irAlResultado();
        else this.cuenta.iniciar(r.segundosRestantes);
      },
      error: e => this.error.set(mensajeDeError(e))
    });
  }

  protected async confirmar(r: Reserva): Promise<void> {
    const total = new Intl.NumberFormat('es-BO', { minimumFractionDigits: 2 }).format(r.total);
    if (!(await this.confirmacion.preguntar('Confirmar la venta', `¿Recibió Bs ${total} en efectivo? Se emitirán ${r.asientos.length} boleto(s).`, 'Sí, emitir boletos', false))) return;
    this.confirmando.set(true);
    this.reservas.confirmarEnEfectivo(this.idReserva).pipe(finalize(() => this.confirmando.set(false))).subscribe({
      next: () => this.irAlResultado(),
      error: e => this.error.set(mensajeDeError(e))
    });
  }

  protected async cancelar(): Promise<void> {
    if (!(await this.confirmacion.preguntar('Cancelar la reserva', 'Los asientos quedarán libres.', 'Cancelar reserva'))) return;
    this.reservas.cancelar(this.idReserva).subscribe({ next: () => this.irAlResultado(), error: e => this.error.set(mensajeDeError(e)) });
  }

  private irAlResultado(): void {
    this.cuenta.detener();
    this.compra.limpiar();
    void this.router.navigate([this.base, 'reservas', this.idReserva, 'resultado'], { replaceUrl: true });
  }
}
