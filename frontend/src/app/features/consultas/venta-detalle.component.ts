import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { mensajeDeError } from '../../core/http/api';
import { Permiso } from '../../core/permisos';
import { Venta } from '../../core/models/ventas';
import { VentasService } from '../../core/services/ventas.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { NotificacionesService } from '../../core/ui/notificaciones.service';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { AlertaComponent } from '../../shared/ui.components';
import { BoletoComponent, descargarBoleto } from '../venta/boleto.component';
import { ReprogramarBoletoComponent } from './reprogramar-boleto.component';

/** Detalle de una venta con sus boletos. Con VENTAS_ANULAR, anulación y reprogramación de boletos con su motivo. */
@Component({
  selector: 'app-venta-detalle',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CurrencyPipe, IconoComponent, AlertaComponent, ErrorCampoComponent, BoletoComponent, ReprogramarBoletoComponent],
  template: `
    <div class="pagina detalle">
      <a class="volver no-imprimir" [routerLink]="puedeVerTodas ? '/consultas/ventas' : '/consultas/mis-boletos'"><app-icono nombre="volver" [tamano]="16" /> Volver</a>
      <app-alerta [mensaje]="error()" />
      @if (venta(); as v) {
        <header class="tarjeta tarjeta__cuerpo cabecera">
          <div>
            <h1>Venta #{{ v.idVenta }} <span class="insignia" [class.insignia--ok]="v.estado === 'CONFIRMADA'" [class.insignia--peligro]="v.estado === 'ANULADA'">{{ v.estado }}</span></h1>
            <p class="texto-2">{{ v.fecha | date: 'dd/MM/yyyy HH:mm' }} · {{ v.origenConfirmacion === 'PAGOS' ? 'Pagada con QR (pago ' + v.idPago + ')' : 'Cobrada en efectivo' }} · vendió {{ v.usernameVendedor }}</p>
            <p>Cliente: <strong>{{ v.cliente.nombres }} {{ v.cliente.apellidos }}</strong> ({{ v.cliente.documento }})</p>
          </div>
          <div class="cabecera__total"><small>Total</small><strong>{{ v.total | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong></div>
        </header>

        @if (puedeAnular && vigentes().length > 0) {
          <section class="tarjeta tarjeta__cuerpo anular no-imprimir">
            <h2>Anular boletos</h2>
            <p class="texto-3">Solo antes de la salida. Los asientos vuelven a quedar libres{{ v.origenConfirmacion === 'PAGOS' ? ' y Pagos registra la devolución del importe' : '' }}.</p>
            <div class="lista-casillas">
              @for (b of vigentes(); track b.idBoleto) {
                <label class="casilla-tarjeta"><input type="checkbox" [checked]="marcados().has(b.idBoleto)" (change)="alternar(b.idBoleto)" />
                  <span><strong>Asiento {{ b.numeroAsiento }} · {{ b.codigo }}</strong><small>{{ b.pasajero.nombres }} {{ b.pasajero.apellidos }} · {{ b.precio | currency: 'BOB' : 'Bs ' : '1.2-2' }}</small></span></label>
              }
            </div>
            <label class="campo"><span>Motivo de la anulación</span>
              <textarea [formControl]="motivo" maxlength="200" placeholder="Ej. El pasajero cambió la fecha de viaje"></textarea>
              <app-error-campo [control]="motivo" /></label>
            <div class="pie-formulario">
              <button class="btn btn--peligro" (click)="anular(v)" [disabled]="anulando() || marcados().size === 0">
                {{ anulando() ? 'Anulando…' : 'Anular ' + marcados().size + ' boleto(s)' }}</button>
            </div>
          </section>
        }

        @if (puedeAnular && vigentes().length > 0) {
          <app-reprogramar-boleto [venta]="v" (reprogramada)="alReprogramar($event)" />
        }

        <div class="boletos">
          @for (b of v.boletos; track b.idBoleto) {
            <div class="boleto-con-accion">
              <app-boleto [venta]="v" [boleto]="b" />
              <button class="btn btn--fantasma btn--sm no-imprimir" (click)="descargar(v, b.idBoleto)"><app-icono nombre="descargar" [tamano]="15" /> Descargar</button>
            </div>
          }
        </div>
      } @else if (!error()) { <p class="cargando">Cargando…</p> }
    </div>`,
  styles: `
    .detalle { max-width: 960px; }
    .volver { display: inline-flex; align-items: center; gap: .35rem; text-decoration: none; font-weight: 600; font-size: .9rem; }
    .cabecera { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 1rem; h1 { display: flex; gap: .6rem; align-items: center; margin-bottom: .3rem; } p { margin: .15rem 0; } }
    .cabecera__total { text-align: right; small { display: block; color: var(--c-texto-3); } strong { font-size: 1.6rem; color: var(--c-primario); } }
    .anular { display: grid; gap: .8rem; border-left: 6px solid var(--c-peligro); h2, p { margin: 0; } }
    .boletos { display: grid; gap: 1rem; }
    .boleto-con-accion { display: grid; gap: .35rem; justify-items: end; app-boleto { width: 100%; } }`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class VentaDetalleComponent {
  private readonly ventas = inject(VentasService);
  private readonly confirmacion = inject(ConfirmacionService);
  private readonly notif = inject(NotificacionesService);
  private readonly auth = inject(AuthService);
  private readonly id = Number(inject(ActivatedRoute).snapshot.paramMap.get('id'));

  protected readonly puedeAnular = this.auth.tiene(Permiso.VentasAnular);
  protected readonly puedeVerTodas = this.auth.tiene(Permiso.VentasVer);
  protected readonly venta = signal<Venta | null>(null);
  protected readonly marcados = signal(new Set<number>());
  protected readonly anulando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly vigentes = computed(() => this.venta()?.boletos.filter(b => b.estado === 'VIGENTE') ?? []);
  protected readonly motivo = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(5), Validators.maxLength(200)] });

  constructor() {
    this.ventas.obtener(this.id).pipe(takeUntilDestroyed()).subscribe({ next: v => this.venta.set(v), error: e => this.error.set(mensajeDeError(e)) });
  }

  protected alternar(id: number): void {
    const s = new Set(this.marcados());
    if (!s.delete(id)) s.add(id);
    this.marcados.set(s);
  }

  protected async anular(v: Venta): Promise<void> {
    this.motivo.markAsTouched();
    if (this.motivo.invalid || this.marcados().size === 0) return;
    const asientos = v.boletos.filter(b => this.marcados().has(b.idBoleto)).map(b => b.numeroAsiento).join(', ');
    if (!(await this.confirmacion.preguntar('Anular boletos', `Se anularán los boletos de los asientos ${asientos}. Esta acción no se puede deshacer.`, 'Anular'))) return;
    this.anulando.set(true);
    this.ventas.anular(v.idVenta, this.motivo.value.trim(), [...this.marcados()]).pipe(finalize(() => this.anulando.set(false))).subscribe({
      next: actualizada => {
        this.venta.set(actualizada);
        this.marcados.set(new Set());
        this.motivo.reset();
        this.notif.exito(`Boletos anulados (asientos ${asientos}).${v.origenConfirmacion === 'PAGOS' ? ' Pagos registrará la devolución.' : ''}`);
      },
      error: e => this.error.set(mensajeDeError(e))
    });
  }

  protected alReprogramar(actualizada: Venta): void {
    this.venta.set(actualizada);
    this.marcados.set(new Set());
    this.notif.exito('Boleto reprogramado: se emitió el boleto nuevo en el otro viaje.');
  }

  protected descargar(v: Venta, idBoleto: number): void {
    void descargarBoleto(v, v.boletos.find(b => b.idBoleto === idBoleto)!);
  }
}
