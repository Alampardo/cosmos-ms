import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { catchError, map, throwError } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { mensajeDeError } from '../../core/http/api';
import { AsientoGuardar, Plano, Ubicacion } from '../../core/models/catalogo';
import { BusesService } from '../../core/services/catalogo.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { IconoComponent } from '../../shared/icono.component';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

interface Celda { numero: number; ubicacion: Ubicacion; }
type Clave = `${number}-${number}-${number}`; // piso-fila-columna

const clave = (piso: number, fila: number, col: number): Clave => `${piso}-${fila}-${col}`;
const partes = (k: Clave) => k.split('-').map(Number) as [number, number, number];
const rango = (n: number) => Array.from({ length: n }, (_, i) => i + 1);

/** Límites del backend (AsientoSaveDto / PlanoSaveDto). */
const MAX = { pisos: 2, filas: 30, columnas: 6, numero: 999 };

/**
 * Editor del plano de un bus. Cada piso es una grilla filas × columnas: un clic en una celda vacía
 * agrega un asiento (con el siguiente número); un clic en un asiento lo selecciona para cambiar su
 * número o su ubicación, o quitarlo. Las celdas vacías son el pasillo.
 */
@Component({
  selector: 'app-plano',
  imports: [FormsModule, RouterLink, IconoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="'Plano del bus ' + (bus()?.numeroInterno ?? '')"
                      [subtitulo]="bus() ? bus()!.placa + ' · ' + bus()!.tipoServicio : 'Cargando…'">
        <a class="btn btn--secundario" routerLink="/catalogo/buses"><app-icono nombre="volver" /> Buses</a>
      </app-encabezado>

      <app-alerta [mensaje]="error()" />
      <app-alerta tipo="info" mensaje="Los viajes ya programados guardaron una copia del plano: cambiarlo aquí solo afecta a los viajes nuevos." />

      <section class="tarjeta tarjeta__cuerpo formulario">
        <div class="rejilla">
          <label class="campo"><span>Pisos</span>
            <select [ngModel]="pisos()" (ngModelChange)="redimensionar('pisos', +$event)">
              <option [ngValue]="1">1 piso</option><option [ngValue]="2">2 pisos</option>
            </select></label>
          <label class="campo"><span>Filas por piso</span>
            <input type="number" min="1" [max]="max.filas" [ngModel]="filas()" (ngModelChange)="redimensionar('filas', +$event)" /></label>
          <label class="campo"><span>Columnas</span>
            <input type="number" min="1" [max]="max.columnas" [ngModel]="columnas()" (ngModelChange)="redimensionar('columnas', +$event)" /></label>
          <label class="campo"><span>Descripción <span class="opcional">(opcional)</span></span>
            <input maxlength="100" [(ngModel)]="descripcion" placeholder="Ej. 2+2 con baño atrás" /></label>
        </div>
        <div class="opciones">
          <button type="button" class="btn btn--secundario btn--sm" (click)="plantilla(2, 2)">Plantilla 2 + 2</button>
          <button type="button" class="btn btn--secundario btn--sm" (click)="plantilla(2, 1)">Plantilla 2 + 1</button>
          <button type="button" class="btn btn--secundario btn--sm" (click)="renumerar()">Renumerar en orden</button>
          <button type="button" class="btn btn--fantasma btn--sm" (click)="vaciar()">Vaciar</button>
        </div>
      </section>

      <section class="tarjeta tarjeta__cuerpo editor">
        <div class="plano">
          @for (p of rango(pisos()); track p) {
            <div class="plano__piso">
              <h3><span>Piso {{ p }}</span><span>{{ contar(p) }} asientos</span></h3>
              <div class="plano__frente"><app-icono nombre="bus" [tamano]="14" /> Frente</div>
              <div class="plano__rejilla" [style.grid-template-columns]="'repeat(' + columnas() + ', 44px)'">
                @for (f of rango(filas()); track f) {
                  @for (c of rango(columnas()); track c) {
                    @let k = clave(p, f, c);
                    @let a = celdas()[k];
                    <button type="button" class="celda" [class.celda--asiento]="a" [class.celda--ventana]="a?.ubicacion === 'VENTANA'"
                            [class.celda--seleccionada]="seleccion() === k" (click)="tocar(k)"
                            [attr.aria-label]="a ? 'Asiento ' + a.numero + ', ' + a.ubicacion.toLowerCase() : 'Agregar asiento en fila ' + f + ', columna ' + c">
                      {{ a ? a.numero : '+' }}
                    </button>
                  }
                }
              </div>
            </div>
          }
        </div>

        <aside class="panel">
          @if (seleccionada(); as s) {
            <h2>Asiento {{ s.celda.numero }}</h2>
            <p class="texto-3">Piso {{ s.piso }} · fila {{ s.fila }} · columna {{ s.columna }}</p>
            <label class="campo"><span>Número</span>
              <input type="number" min="1" [max]="max.numero" [ngModel]="s.celda.numero" (ngModelChange)="cambiarNumero(+$event)" /></label>
            <fieldset><legend>Ubicación</legend>
              <div class="opciones">
                @for (u of ubicaciones; track u) {
                  <label class="opcion-chip"><input type="radio" name="ubicacion" [checked]="s.celda.ubicacion === u" (change)="cambiarUbicacion(u)" />{{ u === 'VENTANA' ? 'Ventana' : 'Pasillo' }}</label>
                }
              </div></fieldset>
            <button type="button" class="btn btn--secundario btn--peligro-texto" (click)="quitar()"><app-icono nombre="borrar" /> Quitar asiento</button>
          } @else {
            <h2>Resumen</h2>
            <p class="texto-2">{{ total() }} asientos · {{ ventanas() }} de ventana · {{ total() - ventanas() }} de pasillo.</p>
            <p class="texto-3">Toque una celda vacía para agregar un asiento, o un asiento para editarlo.</p>
          }
          <div class="leyenda"><span><i></i> Pasillo</span><span><i class="ventana"></i> Ventana</span><span><i class="sin-asiento"></i> Sin asiento</span></div>
          @if (repetidos().length) {
            <app-alerta [mensaje]="'Números repetidos: ' + repetidos().join(', ')" />
          }
        </aside>
      </section>

      <div class="pie-formulario">
        <button type="button" class="btn btn--secundario" (click)="restaurar()" [disabled]="guardando()">Descartar cambios</button>
        <button type="button" class="btn" (click)="guardar()" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar plano' }}</button>
      </div>
    </div>`,
  styles: `
    .editor { display: grid; grid-template-columns: 1fr 260px; gap: 1.5rem; align-items: start; overflow-x: auto; }
    .panel { display: grid; gap: .8rem; position: sticky; top: 76px; h2 { margin: 0; } p { margin: 0; } }
    @media (max-width: 900px) { .editor { grid-template-columns: 1fr; } .panel { position: static; } }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PlanoComponent extends PaginaFormulario {
  private readonly buses = inject(BusesService);
  private readonly confirmacion = inject(ConfirmacionService);

  protected readonly max = MAX;
  protected readonly ubicaciones: Ubicacion[] = ['VENTANA', 'PASILLO'];
  protected readonly rango = rango;
  protected readonly clave = clave;

  protected readonly bus = signal<Plano | null>(null);
  protected readonly pisos = signal(1);
  protected readonly filas = signal(11);
  protected readonly columnas = signal(5);
  protected readonly celdas = signal<Partial<Record<Clave, Celda>>>({});
  protected readonly seleccion = signal<Clave | null>(null);
  protected descripcion = '';

  protected readonly total = computed(() => Object.keys(this.celdas()).length);
  protected readonly ventanas = computed(() => Object.values(this.celdas()).filter(c => c!.ubicacion === 'VENTANA').length);
  protected readonly repetidos = computed(() => {
    const vistos = new Map<number, number>();
    for (const c of Object.values(this.celdas())) vistos.set(c!.numero, (vistos.get(c!.numero) ?? 0) + 1);
    return [...vistos].filter(([, n]) => n > 1).map(([num]) => num).sort((a, b) => a - b);
  });
  protected readonly seleccionada = computed(() => {
    const k = this.seleccion();
    const c = k ? this.celdas()[k] : undefined;
    if (!k || !c) return null;
    const [piso, fila, columna] = partes(k);
    return { celda: c, piso, fila, columna };
  });

  constructor() {
    super();
    this.restaurar();
  }

  protected contar(piso: number): number {
    return Object.keys(this.celdas()).filter(k => k.startsWith(`${piso}-`)).length;
  }

  protected restaurar(): void {
    this.error.set(null);
    const id = this.id!;
    // Un bus recién creado todavía no tiene plano: Catálogo responde 404 y se empieza con uno vacío.
    // Si el que no existe es el bus, el segundo pedido también da 404 y se muestra ese error.
    const plano = this.buses.obtenerPlano(id).pipe(
      catchError(e => e instanceof HttpErrorResponse && e.status === 404
        ? this.buses.obtener(id).pipe(map((b): Plano => ({
            idBus: b.idBus, numeroInterno: b.numeroInterno, placa: b.placa, idTipoServicio: b.idTipoServicio,
            tipoServicio: b.tipoServicio, descripcion: null, cantidadPisos: 1, totalAsientos: 0, asientos: []
          })))
        : throwError(() => e)));
    this.cargar(plano, p => this.aplicar(p));
  }

  private aplicar(p: Plano): void {
    this.bus.set(p);
    this.descripcion = p.descripcion ?? '';
    const celdas: Partial<Record<Clave, Celda>> = {};
    for (const a of p.asientos) celdas[clave(a.piso, a.fila, a.columna)] = { numero: a.numero, ubicacion: a.ubicacion };
    this.celdas.set(celdas);
    this.pisos.set(Math.max(1, p.cantidadPisos));
    if (p.asientos.length) {
      this.filas.set(Math.max(...p.asientos.map(a => a.fila)));
      this.columnas.set(Math.max(...p.asientos.map(a => a.columna)));
    }
    this.seleccion.set(null);
  }

  /** Cambia pisos / filas / columnas; los asientos que quedan fuera de la grilla se quitan. */
  protected redimensionar(que: 'pisos' | 'filas' | 'columnas', valor: number): void {
    if (!Number.isFinite(valor) || valor < 1) return;
    const v = Math.min(valor, MAX[que]);
    ({ pisos: this.pisos, filas: this.filas, columnas: this.columnas })[que].set(v);
    const dentro = Object.entries(this.celdas()).filter(([k]) => {
      const [p, f, c] = partes(k as Clave);
      return p <= this.pisos() && f <= this.filas() && c <= this.columnas();
    });
    if (dentro.length !== this.total()) this.celdas.set(Object.fromEntries(dentro));
  }

  protected tocar(k: Clave): void {
    if (this.celdas()[k]) {
      this.seleccion.set(this.seleccion() === k ? null : k);
      return;
    }
    const [, , col] = partes(k);
    const siguiente = Math.max(0, ...Object.values(this.celdas()).map(c => c!.numero)) + 1;
    this.celdas.update(c => ({ ...c, [k]: { numero: Math.min(siguiente, MAX.numero), ubicacion: this.ubicacionPorColumna(col) } }));
    this.seleccion.set(k);
  }

  protected cambiarNumero(n: number): void {
    const k = this.seleccion();
    if (!k || !Number.isInteger(n) || n < 1 || n > MAX.numero) return;
    this.celdas.update(c => ({ ...c, [k]: { ...c[k]!, numero: n } }));
  }

  protected cambiarUbicacion(u: Ubicacion): void {
    const k = this.seleccion();
    if (k) this.celdas.update(c => ({ ...c, [k]: { ...c[k]!, ubicacion: u } }));
  }

  protected quitar(): void {
    const k = this.seleccion();
    if (!k) return;
    this.celdas.update(c => { const { [k]: _, ...resto } = c; return resto; });
    this.seleccion.set(null);
  }

  /** Numera de adelante hacia atrás, de izquierda a derecha, piso por piso. */
  protected renumerar(): void {
    const ordenadas = (Object.keys(this.celdas()) as Clave[]).map(k => [k, partes(k)] as const)
      .sort(([, a], [, b]) => a[0] - b[0] || a[1] - b[1] || a[2] - b[2]);
    const c = this.celdas();
    this.celdas.set(Object.fromEntries(ordenadas.map(([k], i) => [k, { ...c[k]!, numero: i + 1 }])));
  }

  /** Llena la grilla con izquierda + pasillo + derecha (2+2 o 2+1) en todas las filas. */
  protected async plantilla(izq: number, der: number): Promise<void> {
    if (this.total() && !(await this.confirmacion.preguntar('Aplicar plantilla', 'Se reemplazarán todos los asientos del plano.', 'Reemplazar', false))) return;
    this.columnas.set(izq + 1 + der);
    const celdas: Partial<Record<Clave, Celda>> = {};
    let n = 0;
    for (const p of rango(this.pisos()))
      for (const f of rango(this.filas()))
        for (const c of rango(this.columnas()))
          if (c !== izq + 1) celdas[clave(p, f, c)] = { numero: ++n, ubicacion: this.ubicacionPorColumna(c) };
    this.celdas.set(celdas);
    this.seleccion.set(null);
  }

  protected async vaciar(): Promise<void> {
    if (await this.confirmacion.preguntar('Vaciar plano', 'Se quitarán todos los asientos (no se guarda hasta pulsar "Guardar plano").', 'Vaciar')) {
      this.celdas.set({});
      this.seleccion.set(null);
    }
  }

  private ubicacionPorColumna(col: number): Ubicacion {
    return col === 1 || col === this.columnas() ? 'VENTANA' : 'PASILLO';
  }

  protected guardar(): void {
    if (!this.total()) { this.error.set('El plano debe tener al menos un asiento.'); return; }
    if (this.repetidos().length) { this.error.set(`Hay números de asiento repetidos: ${this.repetidos().join(', ')}.`); return; }
    const asientos: AsientoGuardar[] = (Object.entries(this.celdas()) as [Clave, Celda][]).map(([k, c]) => {
      const [piso, fila, columna] = partes(k);
      return { numero: c.numero, piso, fila, columna, ubicacion: c.ubicacion };
    }).sort((a, b) => a.numero - b.numero);
    const pisosUsados = Math.max(...asientos.map(a => a.piso));
    this.error.set(null);
    this.guardando.set(true);
    this.buses.guardarPlano(this.id!, { descripcion: this.descripcion.trim() || null, cantidadPisos: Math.max(this.pisos(), pisosUsados), asientos }).subscribe({
      next: p => {
        this.guardando.set(false);
        this.aplicar(p);
        this.notif.exito(`Plano guardado: ${p.totalAsientos} asientos.`);
      },
      error: e => {
        this.guardando.set(false);
        this.error.set(mensajeDeError(e));
      }
    });
  }
}
