import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize, forkJoin } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { Ciudad, Ruta } from '../../core/models/catalogo';
import { Pagina, Viaje } from '../../core/models/ventas';
import { AuthService } from '../../core/auth/auth.service';
import { Permiso } from '../../core/permisos';
import { CiudadesService, RutasService } from '../../core/services/catalogo.services';
import { ViajesService } from '../../core/services/ventas.services';
import { IconoComponent } from '../../shared/icono.component';
import { PaginadorServidorComponent } from '../../shared/paginador-servidor.component';
import { MayusculaPipe } from '../../shared/mayuscula.pipe';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';
import { baseDe, modoDe } from './compra.service';

export const hoyIso = (): string => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

/** "2026-11-24T08:00:00" → minutos entre dos fechas del backend. */
export const minutosEntre = (a: string, b: string): number => Math.round((new Date(b).getTime() - new Date(a).getTime()) / 60000);
export const duracionTexto = (min: number): string => `${Math.floor(min / 60)} h${min % 60 ? ` ${min % 60} min` : ''}`;

@Component({
  selector: 'app-buscar-viaje',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CurrencyPipe, IconoComponent, AlertaComponent, EncabezadoComponent, PaginadorServidorComponent, MayusculaPipe],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="modo === 'ventanilla' ? 'Venta en ventanilla' : 'Comprar pasajes'"
                      [subtitulo]="modo === 'ventanilla' ? (sucursal ? 'Cobro en efectivo en ' + sucursal + ': busque el viaje del cliente.' : 'Cobro en efectivo: busque el viaje del cliente.') : 'Busque su viaje, elija sus asientos y pague con QR.'" />
      @if (modo === 'ventanilla' && !sucursal) {
        <app-alerta mensaje="Su usuario no tiene sucursal asignada: puede reservar, pero no cobrar en efectivo. Pida a un administrador que se la asigne en Seguridad > Usuarios y vuelva a iniciar sesión." />
      }

      <form class="tarjeta tarjeta__cuerpo busqueda" [formGroup]="form" (ngSubmit)="buscar()" novalidate>
        <label class="campo"><span>Origen</span>
          <select formControlName="idOrigen">
            <option [ngValue]="null">Cualquier origen</option>
            @for (c of origenes(); track c.idCiudad) { <option [ngValue]="c.idCiudad">{{ c.nombre }}</option> }
          </select></label>
        <button type="button" class="btn btn--icono invertir" (click)="invertir()" aria-label="Invertir origen y destino" title="Invertir">⇄</button>
        <label class="campo"><span>Destino</span>
          <select formControlName="idDestino">
            <option [ngValue]="null">Cualquier destino</option>
            @for (c of destinos(); track c.idCiudad) { <option [ngValue]="c.idCiudad">{{ c.nombre }}</option> }
          </select></label>
        <label class="campo"><span>Fecha de viaje</span><input type="date" formControlName="fecha" [min]="hoy" /></label>
        <button class="btn buscar"><app-icono nombre="buscar" /> Buscar</button>
      </form>

      <app-alerta [mensaje]="error()" />

      @if (resultado(); as r) {
        <section class="resultados" [class.cargando-suave]="cargando()">
          <p class="texto-2">{{ r.total }} {{ r.total === 1 ? 'viaje encontrado' : 'viajes encontrados' }}</p>
          @for (v of r.items; track v.idViaje) {
            <article class="tarjeta viaje">
              <div class="viaje__horas">
                <div><strong>{{ v.fechaHoraSalida | date: 'HH:mm' }}</strong><span>{{ v.origen }}</span></div>
                <div class="viaje__linea"><span>{{ duracion(v) }}</span></div>
                <div><strong>{{ v.fechaHoraLlegada | date: 'HH:mm' }}</strong><span>{{ v.destino }}</span></div>
              </div>
              <div class="viaje__datos">
                <span class="texto-2">{{ v.fechaHoraSalida | date: 'EEEE d MMM' | mayuscula }}@if (diaSiguiente(v)) { · llega {{ v.fechaHoraLlegada | date: 'EEE d' }} }</span>
                <span><span class="insignia insignia--primaria">{{ v.tipoServicio }}</span> <span class="texto-3">Bus {{ v.busNumeroInterno }}</span></span>
                @if (paradasDe(v); as ps) {
                  <span class="viaje__paradas texto-3">Pasa por
                    @for (p of ps; track p.nombre; let ultimo = $last) { {{ p.nombre }} <span class="mono">{{ p.hora | date: 'HH:mm' }}</span>@if (!ultimo) {,} }
                  </span>
                }
              </div>
              <div class="viaje__compra">
                <div class="viaje__precio">
                  @if (v.precio !== null) { <strong>{{ v.precio | currency: 'BOB' : 'Bs ' : '1.0-2' }}</strong><small>por asiento</small> }
                  @else { <small class="texto-3">Precio al reservar</small> }
                </div>
                <span class="libres" [class.libres--pocos]="v.asientosLibres > 0 && v.asientosLibres <= 5" [class.libres--cero]="v.asientosLibres === 0">
                  {{ v.asientosLibres === 0 ? 'Sin asientos' : v.asientosLibres + (v.asientosLibres === 1 ? ' libre' : ' libres') }}
                </span>
                @if (v.asientosLibres > 0) {
                  <a class="btn" [routerLink]="[base, 'viajes', v.idViaje, 'asientos']">Elegir asientos</a>
                } @else { <button class="btn" disabled>Agotado</button> }
              </div>
            </article>
          } @empty {
            <div class="tarjeta vacio">
              No hay viajes programados para esa búsqueda. Pruebe con otra fecha.
              @if (puedeProgramar) {
                <p class="texto-3">Una ruta con horario y tarifa se vende recién cuando se programa un viaje (bus y fecha).
                  <a routerLink="/operacion/viajes/nuevo">Programar un viaje</a></p>
              }
            </div>
          }
          @if (r.total > 0) {
            <div class="tarjeta"><app-paginador-servidor [pagina]="r.pagina" [tamano]="r.tamano" [total]="r.total" [paginas]="r.paginas"
              [cargando]="cargando()" (cambio)="irA($event)" (cambioTamano)="cambiarTamano($event)" /></div>
          }
        </section>
      } @else if (cargando()) { <p class="cargando">Buscando viajes…</p> }
    </div>`,
  styles: `
    .busqueda { display: grid; grid-template-columns: 1fr auto 1fr 180px auto; gap: .75rem; align-items: end; }
    .invertir { margin-bottom: 3px; font-size: 1.1rem; }
    .buscar { min-height: 40px; }
    .resultados { display: grid; gap: .75rem; transition: opacity .15s; p { margin: 0; } }
    .cargando-suave { opacity: .55; pointer-events: none; }
    .viaje { display: grid; grid-template-columns: minmax(250px, 1.3fr) 1fr auto; gap: 1rem 1.5rem; align-items: center; padding: 1rem 1.25rem; }
    .viaje__horas { display: grid; grid-template-columns: auto 1fr auto; gap: .75rem; align-items: center;
      strong { display: block; font-size: 1.35rem; font-variant-numeric: tabular-nums; } span { color: var(--c-texto-2); font-size: .85rem; }
      div:last-child { text-align: right; } }
    .viaje__linea { position: relative; text-align: center; font-size: .75rem; color: var(--c-texto-3);
      &::before { content: ''; position: absolute; left: 0; right: 0; top: 50%; border-top: 2px dotted var(--c-borde-fuerte); }
      span { position: relative; background: var(--c-superficie); padding: 0 .4rem; } }
    .viaje__datos { display: grid; gap: .35rem; font-size: .9rem; }
    .viaje__paradas { font-size: .82rem; }
    .viaje__compra { display: flex; align-items: center; gap: 1rem; justify-content: flex-end; }
    .viaje__precio { text-align: right; strong { display: block; font-size: 1.25rem; color: var(--c-primario); } small { color: var(--c-texto-3); } }
    .libres { font-size: .82rem; font-weight: 600; color: var(--c-ok); white-space: nowrap; }
    .libres--pocos { color: var(--c-aviso); } .libres--cero { color: var(--c-peligro); }
    @media (max-width: 860px) {
      .busqueda { grid-template-columns: 1fr auto 1fr; .campo:nth-of-type(3), .buscar { grid-column: 1 / -1; } }
      .viaje { grid-template-columns: 1fr; }
      .viaje__compra { justify-content: space-between; .btn { flex: 1; } }
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BuscarViajeComponent {
  private readonly viajes = inject(ViajesService);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly modo = modoDe(this.ruta);
  protected readonly base = baseDe(this.modo);
  protected readonly hoy = hoyIso();
  protected readonly ciudades = signal<Ciudad[]>([]);
  private readonly rutas = signal<Ruta[]>([]);
  private readonly origenSel = signal<number | null>(null);
  /** Solo ciudades desde las que sale alguna ruta activa. */
  protected readonly origenes = computed(() => {
    const ids = new Set(this.rutas().map(r => r.idCiudadOrigen));
    return this.ciudades().filter(c => ids.has(c.idCiudad));
  });
  /** Con origen elegido: solo los destinos con ruta activa desde él (nunca la misma ciudad). */
  protected readonly destinos = computed(() => {
    const o = this.origenSel();
    const ids = new Set(this.rutas().filter(r => o === null || r.idCiudadOrigen === o).map(r => r.idCiudadDestino));
    return this.ciudades().filter(c => ids.has(c.idCiudad));
  });
  /** Paradas de paso de cada ruta (informativas), por id de ruta. */
  private readonly paradasPorRuta = computed(() => new Map(this.rutas().map(r => [r.idRuta, r.paradas])));
  protected readonly puedeProgramar = inject(AuthService).tiene(Permiso.ViajesProgramar);
  protected readonly sucursal = inject(AuthService).usuario()?.sucursal ?? null;
  protected readonly resultado = signal<Pagina<Viaje> | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  private tamano = 10;

  protected readonly form = inject(FormBuilder).group({
    idOrigen: [null as number | null],
    idDestino: [null as number | null],
    fecha: [this.hoy as string | null]
  });

  constructor() {
    forkJoin([inject(CiudadesService).listar(), inject(RutasService).listar()]).subscribe({
      next: ([c, r]) => {
        this.ciudades.set([...c].sort((a, b) => a.nombre.localeCompare(b.nombre)));
        this.rutas.set(r.filter(x => x.activo));
        this.ajustarDestino();
      },
      error: e => this.error.set(mensajeDeError(e))
    });
    this.form.controls.idOrigen.valueChanges.pipe(takeUntilDestroyed()).subscribe(o => {
      this.origenSel.set(o);
      this.ajustarDestino();
    });
    // La búsqueda vive en la URL: al volver desde el plano se conserva (y se puede compartir el enlace).
    this.ruta.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      const num = (k: string) => (q.get(k) ? Number(q.get(k)) : null);
      this.tamano = num('tamano') ?? 10;
      this.form.setValue({ idOrigen: num('origen'), idDestino: num('destino'), fecha: q.get('fecha') ?? this.hoy }, { emitEvent: false });
      this.origenSel.set(num('origen'));
      this.consultar(num('pagina') ?? 1);
    });
  }

  protected buscar(): void { this.navegar(1); }
  protected irA(pagina: number): void { this.navegar(pagina); }
  protected cambiarTamano(t: number): void { this.tamano = t; this.navegar(1); }

  protected invertir(): void {
    const { idOrigen, idDestino } = this.form.getRawValue();
    this.form.patchValue({ idOrigen: idDestino, idDestino: idOrigen });
    this.ajustarDestino();
  }

  /** Si el destino elegido ya no tiene ruta desde el origen, se limpia. */
  private ajustarDestino(): void {
    const d = this.form.controls.idDestino.value;
    if (d !== null && this.rutas().length && !this.destinos().some(c => c.idCiudad === d))
      this.form.controls.idDestino.setValue(null);
  }

  /** Paradas del viaje con su hora estimada de paso (salida + minutos desde el origen). */
  protected paradasDe(v: Viaje): { nombre: string; hora: Date }[] | null {
    const ps = this.paradasPorRuta().get(v.idRuta);
    if (!ps?.length) return null;
    const salida = new Date(v.fechaHoraSalida).getTime();
    return ps.map(p => ({ nombre: p.nombre, hora: new Date(salida + p.minutosDesdeOrigen * 60000) }));
  }

  protected duracion = (v: Viaje) => duracionTexto(minutosEntre(v.fechaHoraSalida, v.fechaHoraLlegada));
  protected diaSiguiente = (v: Viaje) => v.fechaHoraSalida.slice(0, 10) !== v.fechaHoraLlegada.slice(0, 10);

  private navegar(pagina: number): void {
    const v = this.form.getRawValue();
    void this.router.navigate([], {
      relativeTo: this.ruta,
      queryParams: { origen: v.idOrigen, destino: v.idDestino, fecha: v.fecha || null, pagina: pagina > 1 ? pagina : null, tamano: this.tamano !== 10 ? this.tamano : null }
    });
  }

  private consultar(pagina: number): void {
    const v = this.form.getRawValue();
    this.cargando.set(true);
    this.error.set(null);
    this.viajes.buscar({ idOrigen: v.idOrigen, idDestino: v.idDestino, fecha: v.fecha || null, pagina, tamano: this.tamano })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false)))
      .subscribe({ next: r => this.resultado.set(r), error: e => this.error.set(mensajeDeError(e)) });
  }
}
