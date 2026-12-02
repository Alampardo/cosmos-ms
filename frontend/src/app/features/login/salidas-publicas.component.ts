import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { api, mensajeDeError } from '../../core/http/api';
import { Viaje } from '../../core/models/ventas';
import { IconoComponent } from '../../shared/icono.component';

interface Tramo { idOrigen: number; origen: string; idDestino: number; destino: string; }

/** Fecha local de hoy (yyyy-MM-dd), para el mínimo del selector de fecha. */
const hoyIso = (): string => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

/** Ciudades sin repetir, ordenadas por nombre. */
const ciudades = (l: { id: number; nombre: string }[]) =>
  [...new Map(l.map(c => [c.id, c])).values()].sort((a, b) => a.nombre.localeCompare(b.nombre));

/**
 * Próximas salidas de la pantalla de ingreso (todo público, sin sesión): filtro por origen, destino y
 * fecha, y la lista. Al elegir una salida pide un token de invitado y va directo al plano de asientos.
 */
@Component({
  selector: 'app-salidas-publicas',
  imports: [ReactiveFormsModule, IconoComponent, DatePipe, DecimalPipe],
  template: `
    <h2 id="titulo-salidas">Próximas salidas</h2>
    <p class="ayuda">Elija una salida y compre su pasaje sin crear cuenta: asiento, datos del pasajero y pago con QR.</p>
    <form class="filtro" [formGroup]="busqueda" (ngSubmit)="cargar()" role="search" aria-label="Buscar salidas">
      <label><span>Origen</span>
        <select formControlName="idOrigen" (change)="ajustarDestino()">
          <option [ngValue]="null">Todos</option>
          @for (c of origenes(); track c.id) { <option [ngValue]="c.id">{{ c.nombre }}</option> }
        </select></label>
      <button type="button" class="filtro__invertir" (click)="invertir()" [disabled]="!puedeInvertir()"
              aria-label="Invertir origen y destino" title="Invertir origen y destino">⇄</button>
      <label><span>Destino</span>
        <select formControlName="idDestino">
          <option [ngValue]="null">Todos</option>
          @for (c of destinos(); track c.id) { <option [ngValue]="c.id">{{ c.nombre }}</option> }
        </select></label>
      <label class="filtro__fecha"><span>Fecha</span>
        <input type="date" formControlName="fecha" [min]="hoy" /></label>
      <button class="filtro__boton" [disabled]="buscando()">{{ buscando() ? 'Buscando…' : 'Buscar' }}</button>
    </form>
    @if (vencida()) {
      <p class="aviso" role="status">El tiempo para completar la compra terminó. Elija la salida otra vez.</p>
    }
    @if (error()) { <p class="aviso" role="alert">{{ error() }}</p> }
    @if (salidas(); as lista) {
      @if (lista.length) {
        <ul class="lista">
          @for (v of lista; track v.idViaje) {
            <li>
              <button type="button" class="salida" (click)="comprar(v)" [disabled]="!v.asientosLibres || entrandoA() !== null"
                      [attr.aria-label]="'Comprar pasaje de ' + v.origen + ' a ' + v.destino + ', ' + (v.fechaHoraSalida | date: 'EEEE d MMMM, HH:mm')">
                <span class="salida__hora">
                  <strong>{{ v.fechaHoraSalida | date: 'HH:mm' }}</strong>
                  <small>{{ v.fechaHoraSalida | date: 'EEE d MMM' }}</small>
                </span>
                <span class="salida__ruta">
                  <strong>{{ v.origen }} <span aria-hidden="true">→</span> {{ v.destino }}</strong>
                  <small>{{ v.tipoServicio }} · {{ v.asientosLibres ? v.asientosLibres + (v.asientosLibres === 1 ? ' asiento libre' : ' asientos libres') : 'Agotado' }}</small>
                </span>
                <span class="salida__precio">
                  @if (entrandoA() === v.idViaje) { <small>Abriendo…</small> }
                  @else if (v.precio !== null) { <strong>Bs {{ v.precio | number: '1.2-2' }}</strong> }
                  <app-icono nombre="derecha" />
                </span>
              </button>
            </li>
          }
        </ul>
      } @else {
        <p class="vacio">{{ filtrado() ? 'No hay salidas para esa búsqueda. Pruebe otra fecha o quite un filtro.' : 'No hay salidas programadas por ahora.' }}</p>
      }
    } @else if (!error()) {
      <p class="vacio">Cargando salidas…</p>
    }`,
  styles: `
    :host { width: 100%; max-width: 600px; display: grid; gap: .75rem; color: #d9dbf0; }
    h2 { color: #fff; font-size: 1.4rem; margin: 0; }
    p { margin: 0; }
    .ayuda { color: #c3c6e6; line-height: 1.5; }
    .aviso { background: rgba(242, 165, 65, .15); border: 1px solid rgba(242, 165, 65, .5); color: #ffe2b8; padding: .6rem .8rem; border-radius: 10px; }
    .vacio { color: #c3c6e6; padding: 1rem 0; }
    .filtro { display: grid; grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr) 9.5rem auto; gap: .5rem; align-items: end;
      padding: .75rem; border-radius: 14px; background: rgba(255, 255, 255, .07); border: 1px solid rgba(255, 255, 255, .12);
      label { display: grid; gap: .3rem; min-width: 0; }
      label span { font-size: .72rem; color: #b7bade; text-transform: uppercase; letter-spacing: .05em; }
      select, input { width: 100%; min-height: 40px; padding: .45rem .6rem; border-radius: 9px; font: inherit; font-size: .9rem;
        background: rgba(10, 12, 40, .55); color: #fff; border: 1px solid rgba(255, 255, 255, .2); color-scheme: dark; }
      select:focus, input:focus { outline: 2px solid var(--c-acento); outline-offset: 1px; }
      option { background: #1d2050; } }
    .filtro__invertir { min-height: 40px; width: 36px; border-radius: 9px; border: 1px solid rgba(255, 255, 255, .2);
      background: transparent; color: #fff; font-size: 1.05rem; cursor: pointer;
      &:hover:not(:disabled) { background: rgba(255, 255, 255, .12); } &:disabled { opacity: .4; cursor: default; } }
    .filtro__boton { min-height: 40px; padding: 0 1.1rem; border: 0; border-radius: 9px; font: inherit; font-weight: 600; cursor: pointer;
      background: var(--c-acento); color: #1b1d3a; &:disabled { opacity: .6; } }
    .lista { list-style: none; margin: .25rem 0 0; padding: 0 .35rem 0 0; display: grid; gap: .5rem; max-height: min(50vh, 500px); overflow-y: auto;
      scrollbar-width: thin; scrollbar-color: rgba(255, 255, 255, .28) transparent;
      &::-webkit-scrollbar { width: 8px; } &::-webkit-scrollbar-track { background: transparent; }
      &::-webkit-scrollbar-thumb { background: rgba(255, 255, 255, .25); border-radius: 8px; } }
    .salida { width: 100%; display: grid; grid-template-columns: 4.5rem minmax(0, 1fr) auto; gap: .9rem; align-items: center; text-align: left;
      padding: .75rem .9rem; border-radius: 12px; border: 1px solid rgba(255, 255, 255, .12); background: rgba(255, 255, 255, .06);
      color: inherit; font: inherit; cursor: pointer; transition: background .15s, border-color .15s;
      strong { color: #fff; display: block; } small { color: #b7bade; display: block; font-size: .8rem; }
      &:hover:not(:disabled), &:focus-visible { background: rgba(255, 255, 255, .12); border-color: rgba(242, 165, 65, .7); }
      &:focus-visible { outline: 2px solid var(--c-acento); outline-offset: 2px; }
      &:disabled { cursor: default; opacity: .55; } }
    .salida__hora strong { font-size: 1.2rem; font-variant-numeric: tabular-nums; }
    .salida__hora small { text-transform: capitalize; }
    .salida__ruta strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .salida__precio { display: flex; align-items: center; gap: .4rem; white-space: nowrap; strong { color: var(--c-acento); } }
    @media (max-width: 1100px) {
      .filtro { grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr); }
      .filtro__fecha { grid-column: 1 / 3; }
    }
    @media (max-width: 820px) { .lista { max-height: none; } }
    @media (max-width: 420px) {
      .salida { grid-template-columns: 3.6rem minmax(0, 1fr); }
      .salida__precio { grid-column: 2; }
      .salida__ruta strong { white-space: normal; }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SalidasPublicasComponent {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** La sesión de invitado venció a mitad de la compra (?motivo=invitado-expirada). */
  readonly vencida = input(false);

  protected readonly hoy = hoyIso();
  /** null mientras carga. */
  protected readonly salidas = signal<Viaje[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly buscando = signal(false);
  protected readonly filtrado = signal(false);
  /** Viaje que se está abriendo como invitado (deshabilita la lista mientras tanto). */
  protected readonly entrandoA = signal<number | null>(null);

  /** Tramos con salidas próximas (GET /api/salidas/tramos): de ahí salen origen y destino. */
  private readonly tramos = signal<Tramo[]>([]);
  private readonly origenElegido = signal<number | null>(null);
  protected readonly busqueda = inject(FormBuilder).group({
    idOrigen: [null as number | null], idDestino: [null as number | null], fecha: ['']
  });
  protected readonly origenes = computed(() => ciudades(this.tramos().map(t => ({ id: t.idOrigen, nombre: t.origen }))));
  /** Sin origen: todos los destinos. Con origen: solo los que tienen salidas desde ahí (nunca el mismo). */
  protected readonly destinos = computed(() => {
    const o = this.origenElegido();
    return ciudades(this.tramos().filter(t => o === null || t.idOrigen === o).map(t => ({ id: t.idDestino, nombre: t.destino })));
  });

  constructor() {
    this.http.get<Tramo[]>(api('/api/salidas/tramos')).subscribe({ next: t => this.tramos.set(t), error: () => { /* quedan "Todos" */ } });
    this.cargar();
  }

  protected ajustarDestino(): void {
    this.origenElegido.set(this.busqueda.controls.idOrigen.value);
    const d = this.busqueda.controls.idDestino.value;
    if (d !== null && !this.destinos().some(c => c.id === d)) this.busqueda.controls.idDestino.setValue(null);
  }

  protected puedeInvertir(): boolean {
    const { idOrigen, idDestino } = this.busqueda.getRawValue();
    return idOrigen !== null && idDestino !== null && this.tramos().some(t => t.idOrigen === idDestino && t.idDestino === idOrigen);
  }

  protected invertir(): void {
    const { idOrigen, idDestino } = this.busqueda.getRawValue();
    this.busqueda.patchValue({ idOrigen: idDestino, idDestino: idOrigen });
    this.origenElegido.set(idDestino);
  }

  protected cargar(): void {
    const { idOrigen, idDestino, fecha } = this.busqueda.getRawValue();
    const params: Record<string, string | number> = { cantidad: 20 };
    if (idOrigen !== null) params['idOrigen'] = idOrigen;
    if (idDestino !== null) params['idDestino'] = idDestino;
    if (fecha) params['fecha'] = fecha;
    this.filtrado.set(idOrigen !== null || idDestino !== null || !!fecha);
    this.buscando.set(true);
    this.error.set(null);
    this.http.get<Viaje[]>(api('/api/salidas'), { params }).subscribe({
      next: l => { this.salidas.set(l); this.buscando.set(false); },
      error: () => {
        this.buscando.set(false);
        this.error.set('No se pudieron cargar las salidas. Intente de nuevo en un momento.');
      }
    });
  }

  /**
   * Compra sin cuenta: pide un token de invitado y va directo al plano de asientos de la salida.
   * Si ya hay una sesión de invitado vigente, la reutiliza (su reserva pendiente sigue siendo suya).
   */
  protected comprar(v: Viaje): void {
    const ir = () => void this.router.navigate(['/comprar/viajes', v.idViaje, 'asientos']);
    if (this.auth.esInvitado() && this.auth.token()) { ir(); return; }
    this.error.set(null);
    this.entrandoA.set(v.idViaje);
    this.auth.entrarComoInvitado().subscribe({
      next: ir,
      error: e => {
        this.entrandoA.set(null);
        this.error.set(mensajeDeError(e));
      }
    });
  }
}
