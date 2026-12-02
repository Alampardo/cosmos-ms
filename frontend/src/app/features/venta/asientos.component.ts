import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin, interval } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { mensajeDeError } from '../../core/http/api';
import { AsientoViaje, PlanoViaje, Viaje } from '../../core/models/ventas';
import { ViajesService } from '../../core/services/ventas.services';
import { NotificacionesService } from '../../core/ui/notificaciones.service';
import { IconoComponent } from '../../shared/icono.component';
import { MayusculaPipe } from '../../shared/mayuscula.pipe';
import { AlertaComponent } from '../../shared/ui.components';
import { AsientoElegido, baseDe, CompraService, modoDe } from './compra.service';
import { PlanoBusComponent } from './plano-bus.component';

const MAX_ASIENTOS = 10; // límite del backend por reserva
const MAX_ASIENTOS_INVITADO = 4; // Reservas:MaxAsientosInvitado de Cosmos.Ventas (compra sin cuenta)

/**
 * Pantalla central: el plano del bus con el estado de cada asiento. Se actualiza sola cada 15 s
 * (otros pueden estar reservando a la vez); si un asiento elegido deja de estar libre, se quita
 * de la selección y se avisa.
 */
@Component({
  selector: 'app-asientos',
  imports: [RouterLink, DatePipe, CurrencyPipe, IconoComponent, AlertaComponent, PlanoBusComponent, MayusculaPipe],
  template: `
    <div class="pagina asientos">
      <a class="volver" [routerLink]="[base]"><app-icono nombre="volver" [tamano]="16" /> Volver a la búsqueda</a>

      @if (viaje(); as v) {
        <header class="tarjeta cabecera">
          <div>
            <h1>{{ v.origen }} <span aria-hidden="true">→</span> {{ v.destino }}</h1>
            <p class="texto-2">{{ v.fechaHoraSalida | date: "EEEE d 'de' MMMM · HH:mm" | mayuscula }} · llega {{ v.fechaHoraLlegada | date: 'HH:mm' }}</p>
          </div>
          <div class="cabecera__datos">
            <span class="insignia insignia--primaria">{{ v.tipoServicio }}</span>
            <span class="texto-3">Bus {{ v.busNumeroInterno }}</span>
            @if (v.precio !== null) { <strong>{{ v.precio | currency: 'BOB' : 'Bs ' : '1.0-2' }} <small>por asiento</small></strong> }
          </div>
        </header>
      }

      <app-alerta [mensaje]="error()" />

      <div class="cuerpo">
        <section class="tarjeta lienzo">
          <div class="lienzo__titulo">
            <h2>Elija sus asientos</h2>
            <button type="button" class="btn btn--fantasma btn--sm" (click)="actualizar(true)" [disabled]="actualizando()">
              {{ actualizando() ? 'Actualizando…' : 'Actualizar' }}
            </button>
          </div>
          @if (plano(); as p) {
            <app-plano-bus [plano]="p" [seleccionados]="numeros()" (alternar)="alternar($event)" />
          } @else if (!error()) { <p class="cargando">Cargando el plano…</p> }
        </section>

        <aside class="tarjeta resumen" aria-live="polite">
          <h2>Su selección</h2>
          @if (elegidos().length === 0) {
            <p class="texto-2">Toque un asiento libre del plano. Puede elegir hasta {{ maximo }}.</p>
          } @else {
            <ul class="elegidos">
              @for (a of elegidos(); track a.numero) {
                <li>
                  <span class="chip-asiento">{{ a.numero }}</span>
                  <span class="elegidos__info"><strong>Asiento {{ a.numero }}</strong><small>{{ a.ubicacion === 'VENTANA' ? 'Ventana' : 'Pasillo' }} · piso {{ a.piso }}</small></span>
                  <span class="elegidos__precio">{{ a.precio !== null ? (a.precio | currency: 'BOB' : 'Bs ' : '1.0-2') : '—' }}</span>
                  <button type="button" class="btn btn--icono btn--fantasma" (click)="quitar(a.numero)" [attr.aria-label]="'Quitar asiento ' + a.numero"><app-icono nombre="cerrar" [tamano]="16" /></button>
                </li>
              }
            </ul>
            <div class="total"><span>Total · {{ elegidos().length }} {{ elegidos().length === 1 ? 'asiento' : 'asientos' }}</span><strong>{{ total() | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong></div>
            <p class="texto-3">El precio final se confirma al reservar con la tarifa vigente.</p>
          }
          <button class="btn continuar" [disabled]="elegidos().length === 0" (click)="continuar()">Continuar con los datos de los pasajeros</button>
        </aside>
      </div>

      <!-- Celular: resumen fijo abajo -->
      @if (elegidos().length > 0) {
        <div class="barra-movil">
          <div><strong>{{ total() | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong><small>Asientos {{ listaNumeros() }}</small></div>
          <button class="btn" (click)="continuar()">Continuar</button>
        </div>
      }
    </div>`,
  styles: `
    .asientos { max-width: 1180px; }
    .volver { display: inline-flex; align-items: center; gap: .35rem; text-decoration: none; font-weight: 600; font-size: .9rem; }
    .cabecera { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: .75rem 1.5rem; padding: 1rem 1.25rem;
      p { margin: .2rem 0 0; } }
    .cabecera__datos { display: flex; align-items: center; gap: .75rem; strong { color: var(--c-primario); font-size: 1.2rem; } small { font-size: .75rem; color: var(--c-texto-3); font-weight: 500; } }
    .cuerpo { display: grid; grid-template-columns: 1fr 330px; gap: 1.1rem; align-items: start; }
    .lienzo { padding: 1.1rem; display: grid; gap: 1rem; overflow-x: auto; }
    .lienzo__titulo { display: flex; justify-content: space-between; align-items: center; }
    .resumen { position: sticky; top: 76px; padding: 1.2rem; display: grid; gap: .85rem; h2 { margin: 0; } p { margin: 0; } }
    .elegidos { list-style: none; margin: 0; padding: 0; display: grid; gap: .5rem;
      li { display: grid; grid-template-columns: auto 1fr auto auto; gap: .65rem; align-items: center; padding: .4rem .5rem; border-radius: var(--radio-sm); background: var(--c-superficie-2); } }
    .chip-asiento { width: 34px; height: 34px; display: grid; place-items: center; border-radius: 9px 9px 6px 6px; background: var(--c-primario); color: #fff; font-weight: 700; font-size: .85rem; border-top: 4px solid #2a2c94; }
    .elegidos__info { strong { display: block; font-size: .9rem; } small { color: var(--c-texto-3); } }
    .elegidos__precio { font-weight: 600; font-variant-numeric: tabular-nums; }
    .total { display: flex; justify-content: space-between; align-items: baseline; padding-top: .6rem; border-top: 1px solid var(--c-borde);
      strong { font-size: 1.45rem; color: var(--c-primario); } }
    .continuar { min-height: 44px; }
    .barra-movil { display: none; }
    @media (max-width: 900px) {
      .cuerpo { grid-template-columns: 1fr; }
      .resumen { position: static; }
      .lienzo { padding: .9rem .5rem; }
      .barra-movil {
        display: flex; position: sticky; bottom: 0; z-index: 5; margin: 0 -1rem -1rem; padding: .75rem 1rem;
        align-items: center; justify-content: space-between; gap: 1rem;
        background: var(--c-superficie); border-top: 1px solid var(--c-borde); box-shadow: 0 -6px 18px rgba(23, 26, 53, .08);
        strong { display: block; font-size: 1.2rem; color: var(--c-primario); } small { color: var(--c-texto-2); }
        .btn { min-height: 44px; padding: 0 1.4rem; }
      }
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AsientosComponent {
  private readonly viajes = inject(ViajesService);
  private readonly compra = inject(CompraService);
  private readonly notif = inject(NotificacionesService);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly base = baseDe(modoDe(this.ruta));
  protected readonly maximo = inject(AuthService).esInvitado() ? MAX_ASIENTOS_INVITADO : MAX_ASIENTOS;
  private readonly idViaje = Number(this.ruta.snapshot.paramMap.get('idViaje'));

  protected readonly viaje = signal<Viaje | null>(null);
  protected readonly plano = signal<PlanoViaje | null>(null);
  protected readonly elegidos = signal<AsientoElegido[]>(this.compra.de(this.idViaje)?.asientos ?? []);
  protected readonly error = signal<string | null>(null);
  protected readonly actualizando = signal(false);

  protected readonly numeros = computed(() => new Set(this.elegidos().map(a => a.numero)));
  protected readonly total = computed(() => this.elegidos().reduce((s, a) => s + (a.precio ?? 0), 0));
  protected readonly listaNumeros = computed(() => this.elegidos().map(a => a.numero).join(', '));

  constructor() {
    forkJoin([this.viajes.obtener(this.idViaje), this.viajes.plano(this.idViaje)]).pipe(takeUntilDestroyed()).subscribe({
      next: ([v, p]) => { this.viaje.set(v); this.aplicar(p); },
      error: e => this.error.set(mensajeDeError(e))
    });
    // Refresco periódico del estado de los asientos; se detiene al salir de la pantalla.
    interval(15000).pipe(takeUntilDestroyed()).subscribe(() => this.actualizar(false));
  }

  protected actualizar(manual: boolean): void {
    this.actualizando.set(true);
    this.viajes.plano(this.idViaje).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: p => { this.actualizando.set(false); this.aplicar(p); if (manual) this.notif.info('Plano actualizado.'); },
      error: e => { this.actualizando.set(false); if (manual) this.notif.error(e); }
    });
  }

  /** Aplica el plano y descarta de la selección los asientos que otro tomó mientras tanto. */
  private aplicar(p: PlanoViaje): void {
    this.plano.set(p);
    const libres = new Set(p.asientos.filter(a => a.estado === 'LIBRE').map(a => a.numero));
    const perdidos = this.elegidos().filter(a => !libres.has(a.numero));
    if (perdidos.length) {
      this.elegidos.update(l => l.filter(a => libres.has(a.numero)));
      this.notif.info(`Ya no está libre: asiento ${perdidos.map(a => a.numero).join(', ')}. Elija otro.`);
    }
  }

  protected alternar(a: AsientoViaje): void {
    if (a.estado !== 'LIBRE') return;
    if (this.numeros().has(a.numero)) { this.quitar(a.numero); return; }
    if (this.elegidos().length >= this.maximo) { this.notif.info(`Puede reservar hasta ${this.maximo} asientos por compra.`); return; }
    const precio = this.viaje()?.precio ?? null;
    this.elegidos.update(l => [...l, { numero: a.numero, piso: a.piso, ubicacion: a.ubicacion, precio }].sort((x, y) => x.numero - y.numero));
  }

  protected quitar(numero: number): void {
    this.elegidos.update(l => l.filter(a => a.numero !== numero));
  }

  protected continuar(): void {
    const v = this.viaje();
    if (!v || this.elegidos().length === 0) return;
    this.compra.elegir(v, this.elegidos());
    void this.router.navigate([this.base, 'viajes', this.idViaje, 'pasajeros']);
  }
}
