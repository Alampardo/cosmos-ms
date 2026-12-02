import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { finalize } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { AsientoViaje, Venta, Viaje } from '../../core/models/ventas';
import { VentasService, ViajesService } from '../../core/services/ventas.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { AlertaComponent } from '../../shared/ui.components';
import { hoyIso } from '../venta/buscar.component';

/**
 * HU32: traslada un boleto vigente a otro viaje de la misma ruta y del mismo tipo de servicio (el precio no
 * cambia). Se elige el boleto, la fecha, el viaje y un asiento libre, y se indica el motivo.
 */
@Component({
  selector: 'app-reprogramar-boleto',
  imports: [ReactiveFormsModule, DatePipe, CurrencyPipe, AlertaComponent, ErrorCampoComponent],
  template: `
    <section class="tarjeta tarjeta__cuerpo reprogramar no-imprimir">
      <h2>Reprogramar un boleto</h2>
      <p class="texto-3">Traslada el boleto a otro viaje de la misma ruta y tipo de servicio, con el mismo precio. El boleto original queda como reprogramado y su asiento se libera.</p>
      <app-alerta [mensaje]="error()" />
      <form class="rejilla" [formGroup]="form" (ngSubmit)="reprogramar()" novalidate>
        <label class="campo"><span>Boleto</span>
          <select formControlName="idBoleto">
            <option [ngValue]="null" disabled>Seleccione…</option>
            @for (b of vigentes(); track b.idBoleto) {
              <option [ngValue]="b.idBoleto">Asiento {{ b.numeroAsiento }} · {{ b.codigo }} · {{ b.pasajero.nombres }} {{ b.pasajero.apellidos }}</option>
            }
          </select></label>
        <label class="campo"><span>Fecha del nuevo viaje</span>
          <input type="date" formControlName="fecha" [min]="hoy" /></label>
        <label class="campo"><span>Nuevo viaje</span>
          <select formControlName="idViaje">
            <option [ngValue]="null" disabled>{{ actual() ? (opciones().length ? 'Seleccione…' : 'No hay viajes de la ruta ese día') : 'Primero elija el boleto' }}</option>
            @for (o of opciones(); track o.idViaje) {
              <option [ngValue]="o.idViaje">{{ o.fechaHoraSalida | date: 'dd/MM HH:mm' }} · bus {{ o.busNumeroInterno }} · {{ o.asientosLibres }} libres</option>
            }
          </select></label>
        <label class="campo"><span>Asiento</span>
          <select formControlName="numeroAsiento">
            <option [ngValue]="null" disabled>{{ libres().length || !form.controls.idViaje.value ? 'Seleccione…' : 'Sin asientos libres' }}</option>
            @for (a of libres(); track a.numero) {
              <option [ngValue]="a.numero">{{ a.numero }} · {{ a.ubicacion === 'VENTANA' ? 'Ventana' : 'Pasillo' }} · piso {{ a.piso }}</option>
            }
          </select></label>
        <label class="campo ancho"><span>Motivo de la reprogramación</span>
          <textarea formControlName="motivo" maxlength="200" placeholder="Ej. El pasajero cambió la fecha de viaje"></textarea>
          <app-error-campo [control]="form.controls.motivo" /></label>
        <div class="pie-formulario ancho">
          @if (boleto(); as b) { <span class="texto-3">Precio: {{ b.precio | currency: 'BOB' : 'Bs ' : '1.2-2' }} (sin cobro ni devolución)</span> }
          <button class="btn" [disabled]="guardando() || form.invalid">{{ guardando() ? 'Reprogramando…' : 'Reprogramar' }}</button>
        </div>
      </form>
    </section>`,
  styles: `
    .reprogramar { display: grid; gap: .8rem; border-left: 6px solid var(--c-primario); h2, p { margin: 0; } }
    .rejilla { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: .8rem; }
    .ancho { grid-column: 1 / -1; }
    .pie-formulario { display: flex; justify-content: space-between; align-items: center; gap: 1rem; flex-wrap: wrap; }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ReprogramarBoletoComponent {
  readonly venta = input.required<Venta>();
  readonly reprogramada = output<Venta>();

  private readonly viajes = inject(ViajesService);
  private readonly ventas = inject(VentasService);
  private readonly confirmacion = inject(ConfirmacionService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly hoy = hoyIso();
  protected readonly vigentes = computed(() => this.venta().boletos.filter(b => b.estado === 'VIGENTE'));
  /** Viaje actual del boleto elegido (con ruta, ciudades y tipo de servicio). */
  protected readonly actual = signal<Viaje | null>(null);
  protected readonly opciones = signal<Viaje[]>([]);
  protected readonly libres = signal<AsientoViaje[]>([]);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = inject(FormBuilder).group({
    idBoleto: [null as number | null, Validators.required],
    fecha: [this.hoy, Validators.required],
    idViaje: [null as number | null, Validators.required],
    numeroAsiento: [null as number | null, Validators.required],
    motivo: ['', [Validators.required, Validators.minLength(5), Validators.maxLength(200)]]
  });

  protected readonly idBoleto = signal<number | null>(null);
  protected readonly boleto = computed(() => this.vigentes().find(b => b.idBoleto === this.idBoleto()) ?? null);

  constructor() {
    const c = this.form.controls;
    c.idBoleto.valueChanges.pipe(takeUntilDestroyed()).subscribe(id => {
      this.idBoleto.set(id);
      this.actual.set(null);
      this.limpiarViaje();
      const b = this.vigentes().find(x => x.idBoleto === id);
      if (!b) return;
      this.viajes.obtener((b.viaje ?? this.venta().viaje).idViaje).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: v => { this.actual.set(v); this.buscarViajes(); },
        error: e => this.error.set(mensajeDeError(e))
      });
    });
    c.fecha.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.buscarViajes());
    c.idViaje.valueChanges.pipe(takeUntilDestroyed()).subscribe(id => {
      this.libres.set([]);
      c.numeroAsiento.setValue(null, { emitEvent: false });
      if (id === null) return;
      this.viajes.plano(id).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
        next: p => this.libres.set(p.asientos.filter(a => a.estado === 'LIBRE').sort((a, b) => a.numero - b.numero)),
        error: e => this.error.set(mensajeDeError(e))
      });
    });
  }

  /** Viajes del día elegido de la misma ruta y tipo de servicio, sin el viaje actual. */
  private buscarViajes(): void {
    const a = this.actual(), fecha = this.form.controls.fecha.value;
    this.limpiarViaje();
    if (!a || !fecha) return;
    this.viajes.buscar({ idOrigen: a.idCiudadOrigen, idDestino: a.idCiudadDestino, fecha, pagina: 1, tamano: 50 })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: p => this.opciones.set(p.items.filter(v => v.idRuta === a.idRuta && v.idTipoServicio === a.idTipoServicio && v.idViaje !== a.idViaje)),
        error: e => this.error.set(mensajeDeError(e))
      });
  }

  private limpiarViaje(): void {
    this.opciones.set([]);
    this.libres.set([]);
    this.form.controls.idViaje.setValue(null, { emitEvent: false });
    this.form.controls.numeroAsiento.setValue(null, { emitEvent: false });
  }

  protected async reprogramar(): Promise<void> {
    this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const b = this.boleto(), destino = this.opciones().find(o => o.idViaje === v.idViaje);
    if (this.form.invalid || !b || !destino) return;
    const cuando = new Date(destino.fechaHoraSalida).toLocaleString('es-BO', { dateStyle: 'short', timeStyle: 'short' });
    if (!(await this.confirmacion.preguntar('Reprogramar boleto',
      `El boleto ${b.codigo} (asiento ${b.numeroAsiento}) pasará al viaje del ${cuando}, asiento ${v.numeroAsiento}.`, 'Reprogramar'))) return;

    this.error.set(null);
    this.guardando.set(true);
    this.ventas.reprogramar(b.idBoleto, { idViaje: v.idViaje!, numeroAsiento: v.numeroAsiento!, motivo: v.motivo!.trim() })
      .pipe(finalize(() => this.guardando.set(false)), takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: venta => {
          this.form.reset({ idBoleto: null, fecha: this.hoy, idViaje: null, numeroAsiento: null, motivo: '' });
          this.reprogramada.emit(venta);
        },
        error: e => this.error.set(mensajeDeError(e))
      });
  }
}
