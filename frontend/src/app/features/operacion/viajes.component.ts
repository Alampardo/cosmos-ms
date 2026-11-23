import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize, of, startWith, switchMap } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { Bus, Dia, DIAS, Horario, Ruta } from '../../core/models/catalogo';
import { EstadoViaje, Pagina, Viaje } from '../../core/models/ventas';
import { BusesService, HorariosService, RutasService } from '../../core/services/catalogo.services';
import { ViajesService } from '../../core/services/ventas.services';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { PaginadorServidorComponent } from '../../shared/paginador-servidor.component';
import { MayusculaPipe } from '../../shared/mayuscula.pipe';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';
import { hoyIso } from '../venta/buscar.component';

const ESTADOS: EstadoViaje[] = ['PROGRAMADO', 'EN_CURSO', 'FINALIZADO', 'CANCELADO'];

/** Listado de viajes programados (paginado en el backend) con filtros por fecha, ruta y estado. */
@Component({
  selector: 'app-viajes',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, IconoComponent, AlertaComponent, EncabezadoComponent, PaginadorServidorComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Viajes programados" subtitulo="Salidas concretas: horario + bus + fecha.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Programar viaje</a>
      </app-encabezado>
      <section class="tarjeta">
        <form class="barra filtros" [formGroup]="filtros" (ngSubmit)="aplicar()">
          <label class="campo"><span>Desde</span><input type="date" formControlName="desde" /></label>
          <label class="campo"><span>Hasta</span><input type="date" formControlName="hasta" /></label>
          <label class="campo"><span>Ruta</span>
            <select formControlName="idRuta"><option [ngValue]="null">Todas</option>
              @for (r of rutas(); track r.idRuta) { <option [ngValue]="r.idRuta">{{ r.origen }} → {{ r.destino }}</option> }</select></label>
          <label class="campo"><span>Estado</span>
            <select formControlName="estado"><option [ngValue]="null">Todos</option>
              @for (e of estados; track e) { <option [ngValue]="e">{{ e }}</option> }</select></label>
          <button class="btn btn--secundario">Filtrar</button>
        </form>
        <app-alerta [mensaje]="error()" />
        @if (pagina(); as p) {
          @if (p.total === 0) { <p class="vacio">No hay viajes con esos filtros.</p> }
          @else {
            <table class="tabla" [class.cargando-suave]="cargando()">
              <thead><tr><th>Salida</th><th>Ruta</th><th>Servicio</th><th>Bus</th><th class="num">Ocupación</th><th>Estado</th></tr></thead>
              <tbody>
                @for (v of p.items; track v.idViaje) {
                  <tr>
                    <td data-etiqueta="Salida"><strong>{{ v.fechaHoraSalida | date: 'dd/MM/yyyy HH:mm' }}</strong></td>
                    <td data-etiqueta="Ruta">{{ v.origen }} → {{ v.destino }}</td>
                    <td data-etiqueta="Servicio"><span class="insignia insignia--primaria">{{ v.tipoServicio }}</span></td>
                    <td data-etiqueta="Bus">{{ v.busNumeroInterno }} <span class="texto-3">{{ v.busPlaca }}</span></td>
                    <td data-etiqueta="Ocupación" class="num">
                      <span class="ocupacion"><span [style.width.%]="(1 - v.asientosLibres / v.totalAsientos) * 100"></span></span>
                      {{ v.totalAsientos - v.asientosLibres }}/{{ v.totalAsientos }}
                    </td>
                    <td data-etiqueta="Estado"><span class="insignia" [class.insignia--ok]="v.estado === 'PROGRAMADO'" [class.insignia--apagada]="v.estado !== 'PROGRAMADO'">{{ v.estado }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          }
          <app-paginador-servidor [pagina]="p.pagina" [tamano]="p.tamano" [total]="p.total" [paginas]="p.paginas" [cargando]="cargando()"
            (cambio)="cargar($event)" (cambioTamano)="tamano = $event; cargar(1)" />
        } @else if (cargando()) { <p class="cargando">Cargando…</p> }
      </section>
    </div>`,
  styles: `
    .filtros { align-items: end; display: grid; grid-template-columns: repeat(4, minmax(140px, 1fr)) auto; }
    .cargando-suave { opacity: .55; }
    .ocupacion { display: inline-block; width: 60px; height: 6px; border-radius: 3px; background: #e8e9f3; overflow: hidden; vertical-align: middle; margin-right: .4rem;
      span { display: block; height: 100%; background: var(--c-primario); } }
    @media (max-width: 860px) { .filtros { grid-template-columns: 1fr 1fr; } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ViajesComponent {
  private readonly viajes = inject(ViajesService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly estados = ESTADOS;
  protected readonly rutas = toSignal(inject(RutasService).listar(), { initialValue: [] as Ruta[] });
  protected readonly pagina = signal<Pagina<Viaje> | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected tamano = 10;

  protected readonly filtros = inject(FormBuilder).group({
    desde: [hoyIso() as string | null], hasta: [null as string | null],
    idRuta: [null as number | null], estado: [null as EstadoViaje | null]
  });

  constructor() { this.cargar(1); }

  protected aplicar(): void { this.cargar(1); }

  protected cargar(n: number): void {
    const f = this.filtros.getRawValue();
    this.cargando.set(true);
    this.viajes.gestion({ ...f, desde: f.desde || null, hasta: f.hasta || null, pagina: n, tamano: this.tamano })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false)))
      .subscribe({ next: p => { this.pagina.set(p); this.error.set(null); }, error: e => this.error.set(mensajeDeError(e)) });
  }
}

const NOMBRES_DIA: Record<Dia, string> = { LUN: 'lunes', MAR: 'martes', MIE: 'miércoles', JUE: 'jueves', VIE: 'viernes', SAB: 'sábados', DOM: 'domingos' };
/** Código LUN..DOM de una fecha "yyyy-MM-dd" (sin pasar por zonas horarias). */
const diaDe = (iso: string): Dia => {
  const [a, m, d] = iso.split('-').map(Number);
  return (['DOM', 'LUN', 'MAR', 'MIE', 'JUE', 'VIE', 'SAB'] as Dia[])[new Date(a, m - 1, d).getDay()];
};

/** Elegir ruta → horario → fecha → unidad. Al guardar muestra cuántos asientos quedaron habilitados. */
@Component({
  selector: 'app-programar-viaje',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, ErrorCampoComponent, AlertaComponent, EncabezadoComponent, IconoComponent, MayusculaPipe],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Programar viaje" subtitulo="Ventas copia el plano del bus: el viaje queda listo para vender." />

      @if (creado(); as v) {
        <section class="tarjeta tarjeta__cuerpo listo">
          <span class="listo__icono"><app-icono nombre="check" [tamano]="28" /></span>
          <div>
            <h2>Viaje programado</h2>
            <p><strong>{{ v.totalAsientos }} asientos habilitados</strong> para la venta.</p>
            <p class="texto-2">{{ v.origen }} → {{ v.destino }} · {{ v.fechaHoraSalida | date: "EEEE d 'de' MMMM, HH:mm" | mayuscula }} · bus {{ v.busNumeroInterno }} ({{ v.tipoServicio }})</p>
          </div>
          <div class="listo__acciones">
            <button class="btn btn--secundario" (click)="otro()">Programar otro</button>
            <a class="btn" routerLink="/operacion/viajes">Ver viajes</a>
          </div>
        </section>
      } @else {
        <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
          <app-alerta [mensaje]="error()" />
          <div class="rejilla">
            <label class="campo"><span>1. Ruta</span>
              <select formControlName="idRuta"><option [ngValue]="null" disabled>Seleccione…</option>
                @for (r of rutasActivas(); track r.idRuta) { <option [ngValue]="r.idRuta">{{ r.origen }} → {{ r.destino }}</option> }</select>
              <app-error-campo [control]="form.controls.idRuta" /></label>
            <label class="campo"><span>2. Horario</span>
              <select formControlName="idHorario"><option [ngValue]="null" disabled>{{ form.controls.idRuta.value ? 'Seleccione…' : 'Elija primero la ruta' }}</option>
                @for (h of horarios(); track h.idHorario) { <option [ngValue]="h.idHorario">{{ h.horaSalida.slice(0, 5) }} → {{ h.horaLlegada.slice(0, 5) }}{{ h.llegaDiaSiguiente ? ' (+1)' : '' }} · {{ h.dias.join(' ') }}</option> }</select>
              <app-error-campo [control]="form.controls.idHorario" /></label>
            <label class="campo"><span>3. Fecha de salida</span>
              <input type="date" formControlName="fechaSalida" [min]="hoy" />
              @if (horario(); as h) { <small class="campo__ayuda">Este horario opera: {{ diasTexto(h) }}.</small> }
              <app-error-campo [control]="form.controls.fechaSalida" /></label>
            <label class="campo"><span>4. Unidad (bus)</span>
              <select formControlName="idBus"><option [ngValue]="null" disabled>Seleccione…</option>
                @for (b of buses(); track b.idBus) { <option [ngValue]="b.idBus" [disabled]="b.totalAsientos === 0">{{ b.numeroInterno }} · {{ b.placa }} · {{ b.tipoServicio }} · {{ b.totalAsientos ? b.totalAsientos + ' asientos' : 'sin plano' }}</option> }</select>
              <app-error-campo [control]="form.controls.idBus" /></label>
          </div>
          <div class="pie-formulario">
            <a class="btn btn--secundario" routerLink="/operacion/viajes">Cancelar</a>
            <button class="btn" [disabled]="guardando()">{{ guardando() ? 'Programando…' : 'Programar viaje' }}</button>
          </div>
        </form>
      }
    </div>`,
  styles: `
    .listo { display: flex; flex-wrap: wrap; gap: 1rem 1.25rem; align-items: center; border-left: 6px solid var(--c-ok);
      h2 { margin: 0 0 .25rem; } p { margin: 0; } }
    .listo__icono { width: 52px; height: 52px; border-radius: 50%; display: grid; place-items: center; background: var(--c-ok-suave); color: var(--c-ok); }
    .listo__acciones { margin-left: auto; display: flex; gap: .5rem; flex-wrap: wrap; }`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class ProgramarViajeComponent {
  private readonly viajes = inject(ViajesService);
  private readonly horariosApi = inject(HorariosService);
  protected readonly hoy = hoyIso();
  protected readonly creado = signal<Viaje | null>(null);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly rutasActivas = toSignal(inject(RutasService).listar({}), { initialValue: [] as Ruta[] });
  protected readonly buses = toSignal(inject(BusesService).listar(), { initialValue: [] as Bus[] });

  protected readonly form = inject(FormBuilder).group({
    idRuta: [null as number | null, Validators.required],
    idHorario: [null as number | null, Validators.required],
    fechaSalida: [null as string | null, Validators.required],
    idBus: [null as number | null, Validators.required]
  }, { validators: g => this.operaEseDia(g) });

  /** Horarios activos de la ruta elegida (se piden a Catálogo al cambiar la ruta). */
  protected readonly horarios = toSignal(this.form.controls.idRuta.valueChanges.pipe(
    startWith(null as number | null),
    switchMap(id => id ? this.horariosApi.listar({ idRuta: id }) : of([] as Horario[]))
  ), { initialValue: [] as Horario[] });
  private readonly idHorario = toSignal(this.form.controls.idHorario.valueChanges, { initialValue: null });
  protected readonly horario = computed(() => this.horarios().find(h => h.idHorario === this.idHorario()) ?? null);

  constructor() {
    this.form.controls.idRuta.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.form.controls.idHorario.setValue(null));
  }

  protected diasTexto = (h: Horario) => h.dias.length === 7 ? 'todos los días' : DIAS.filter(d => h.dias.includes(d)).map(d => NOMBRES_DIA[d]).join(', ');

  /** La fecha debe caer en un día en que opera el horario (el backend lo vuelve a validar). */
  private operaEseDia(g: AbstractControl): ValidationErrors | null {
    const { fechaSalida } = g.value as { fechaSalida: string | null };
    const h = this.horario?.();
    if (!h || !fechaSalida) return null;
    const d = diaDe(fechaSalida);
    if (!h.dias.includes(d)) {
      const ctrl = g.get('fechaSalida')!;
      ctrl.setErrors({ ...(ctrl.errors ?? {}), dia: `Ese horario no opera los ${NOMBRES_DIA[d]}.` });
    }
    return null;
  }

  protected guardar(): void {
    this.form.updateValueAndValidity();
    this.form.markAllAsTouched();
    if (this.form.invalid) { this.error.set('Revise los campos marcados en rojo.'); return; }
    const v = this.form.getRawValue();
    this.error.set(null);
    this.guardando.set(true);
    this.viajes.programar({ idHorario: v.idHorario!, idBus: v.idBus!, fechaSalida: v.fechaSalida! })
      .pipe(finalize(() => this.guardando.set(false)))
      .subscribe({ next: viaje => this.creado.set(viaje), error: e => this.error.set(mensajeDeError(e)) });
  }

  protected otro(): void {
    this.creado.set(null);
    this.form.reset();
  }
}
