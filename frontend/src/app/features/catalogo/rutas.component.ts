import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, FormControl, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Ciudad, Ruta, RutaGuardar } from '../../core/models/catalogo';
import { CiudadesService, RutasService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent, EstadoComponent } from '../../shared/ui.components';

/** "570 min" → "9 h 30 min". */
export const duracion = (min: number): string => {
  const h = Math.floor(min / 60), m = min % 60;
  return h ? (m ? `${h} h ${m} min` : `${h} h`) : `${m} min`;
};

@Component({
  selector: 'app-rutas',
  imports: [RouterLink, DecimalPipe, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent, EstadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Rutas" subtitulo="Tramos origen → destino con su distancia y tiempo de viaje.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nueva ruta</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por origen o destino" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay rutas que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Origen</th><th>Destino</th><th class="num">Distancia</th><th class="num">Tiempo</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (r of listado.visibles(); track r.idRuta) {
                <tr>
                  <td data-etiqueta="Origen"><strong>{{ r.origen }}</strong></td>
                  <td data-etiqueta="Destino"><strong>{{ r.destino }}</strong>
                    @if (r.paradas.length) { <small class="paradas-lista">Pasa por {{ nombresParadas(r) }}</small> }</td>
                  <td data-etiqueta="Distancia" class="num">{{ r.distanciaKm | number: '1.0-1' }} km</td>
                  <td data-etiqueta="Tiempo" class="num">{{ duracion(r.tiempoEstimadoMin) }}</td>
                  <td data-etiqueta="Estado"><app-estado [activo]="r.activo" si="Activa" no="Inactiva" /></td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[r.idRuta, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
                    <button type="button" class="btn btn--icono btn--peligro-texto" (click)="eliminar(r)" aria-label="Eliminar"><app-icono nombre="borrar" /></button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
        <app-paginador [listado]="listado" />
      </section>
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class RutasComponent extends PaginaListado<Ruta> {
  private readonly rutas = inject(RutasService);
  protected readonly listado = new Listado<Ruta>(r => [r.origen, r.destino, ...r.paradas.map(p => p.nombre)]);
  protected readonly duracion = duracion;
  protected readonly nombresParadas = nombresParadas;
  protected fuente = () => this.rutas.listar();

  constructor() { super(); this.recargar(); }

  protected eliminar(r: Ruta): void {
    void this.confirmarYEjecutar('Eliminar ruta', `¿Eliminar la ruta ${r.origen} → ${r.destino}? Si tiene horarios o tarifas, el catálogo no lo permitirá; en ese caso desactívela.`,
      'Eliminar', () => this.rutas.eliminar(r.idRuta), 'Ruta eliminada.');
  }
}

/** Igual que RutaSaveDto.MaxParadas en Cosmos.Catalogo. */
const MAX_PARADAS = 15;

/** "Yapacaní, Bulo Bulo y Villa Tunari". */
export const nombresParadas = (r: Ruta): string => {
  const n = r.paradas.map(p => p.nombre);
  return n.length > 1 ? `${n.slice(0, -1).join(', ')} y ${n[n.length - 1]}` : n.join('');
};

/** Velocidad promedio de un bus interdepartamental (la de las rutas cargadas ronda los 55 km/h). */
export const VELOCIDAD_PROMEDIO_KMH = 55;

/** Minutos de viaje para una distancia, redondeados a 5 min: 380 km → 415 min. Null si no hay distancia válida. */
export const tiempoEstimado = (km: number | string | null): number | null => {
  const d = Number(km);
  if (km === null || km === '' || !Number.isFinite(d) || d <= 0) return null;
  return Math.max(5, Math.round((d / VELOCIDAD_PROMEDIO_KMH) * 60 / 5) * 5);
};

/** Regla del catálogo: origen y destino no pueden ser la misma ciudad. */
function ciudadesDistintas(g: AbstractControl): ValidationErrors | null {
  const { idCiudadOrigen: o, idCiudadDestino: d } = g.value;
  return o && d && o === d ? { mismaCiudad: 'El origen y el destino deben ser ciudades distintas.' } : null;
}

/** Ciudades que pueden ser destino de `origen`: de otro departamento y sin una ruta ya registrada desde ese origen. */
function destinosValidos(ciudades: Ciudad[], rutas: Ruta[], idOrigen: number | null, idRutaEditada: number | null): Ciudad[] {
  const origen = ciudades.find(c => c.idCiudad === idOrigen);
  if (!origen) return [];
  const ocupados = new Set(rutas.filter(r => r.idCiudadOrigen === origen.idCiudad && r.idRuta !== idRutaEditada)
    .map(r => r.idCiudadDestino));
  return ciudades.filter(c => c.idDepartamento !== origen.idDepartamento && !ocupados.has(c.idCiudad));
}

@Component({
  selector: 'app-ruta-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent, IconoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar ruta' : 'Nueva ruta'" />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo">
            <span>Origen</span>
            <select formControlName="idCiudadOrigen">
              <option [ngValue]="null" disabled>Seleccione…</option>
              @for (c of ciudades(); track c.idCiudad) { <option [ngValue]="c.idCiudad">{{ c.nombre }} ({{ c.departamento }})</option> }
            </select>
            <app-error-campo [control]="form.controls.idCiudadOrigen" />
          </label>
          <label class="campo">
            <span>Destino</span>
            <select formControlName="idCiudadDestino">
              <option [ngValue]="null" disabled>{{ origen() ? 'Seleccione…' : 'Primero elija el origen' }}</option>
              @for (c of destinos(); track c.idCiudad) { <option [ngValue]="c.idCiudad">{{ c.nombre }} ({{ c.departamento }})</option> }
            </select>
            <app-error-campo [control]="form.controls.idCiudadDestino" />
            @if (origen() && !cargando() && destinos().length === 0) {
              <small class="campo__error">Este origen ya tiene rutas hacia todas las ciudades de otros departamentos.</small>
            }
            @if (form.errors?.['mismaCiudad'] && form.controls.idCiudadDestino.touched) {
              <small class="campo__error">{{ form.errors?.['mismaCiudad'] }}</small>
            }
          </label>
          <label class="campo">
            <span>Distancia (km)</span>
            <input type="number" formControlName="distanciaKm" min="0.1" step="0.1" inputmode="decimal" />
            <app-error-campo [control]="form.controls.distanciaKm" />
          </label>
          <label class="campo">
            <span>Tiempo estimado (minutos)</span>
            <input type="number" formControlName="tiempoEstimadoMin" readonly tabindex="-1" aria-describedby="tiempo-ayuda" />
            <small id="tiempo-ayuda" class="campo__ayuda">
              @if (form.controls.tiempoEstimadoMin.value; as min) { ≈ {{ duracion(min) }} · } Se calcula solo con la distancia, a {{ velocidad }} km/h promedio.
            </small>
            <app-error-campo [control]="form.controls.tiempoEstimadoMin" />
          </label>
        </div>
        <fieldset class="paradas" formArrayName="paradas">
          <legend>Paradas de paso <span class="opcional">(opcional)</span></legend>
          <p class="texto-3">Localidades por donde pasa el bus. Son informativas: se muestran al buscar el viaje, pero se vende de punta a punta.</p>
          @for (p of form.controls.paradas.controls; track p; let i = $index) {
            <div class="parada" [formGroupName]="i">
              <span class="parada__num" aria-hidden="true">{{ i + 1 }}</span>
              <label class="campo"><span>Localidad</span>
                <input formControlName="nombre" maxlength="80" placeholder="Samaipata" />
                <app-error-campo [control]="p.controls.nombre" /></label>
              <label class="campo"><span>Minutos desde la salida</span>
                <input type="number" formControlName="minutosDesdeOrigen" min="1" step="5" inputmode="numeric" />
                @if (p.controls.minutosDesdeOrigen.value; as m) {
                  @if (tiempo() && m >= tiempo()!) { <small class="campo__error">Tiene que ser menor que el viaje ({{ tiempo() }} min).</small> }
                  @else { <small class="campo__ayuda">≈ {{ duracion(m) }} después de salir</small> }
                }
                <app-error-campo [control]="p.controls.minutosDesdeOrigen" /></label>
              <button type="button" class="btn btn--icono btn--peligro-texto parada__quitar" (click)="quitarParada(i)" [attr.aria-label]="'Quitar la parada ' + (i + 1)" title="Quitar"><app-icono nombre="borrar" /></button>
            </div>
          }
          @if (form.controls.paradas.length < maxParadas) {
            <button type="button" class="btn btn--secundario agregar-parada" (click)="agregarParada()"><app-icono nombre="mas" /> Agregar parada</button>
          }
          @if (errorParadas(); as e) { <small class="campo__error">{{ e }}</small> }
        </fieldset>
        <label class="casilla"><input type="checkbox" formControlName="activo" /> Ruta activa (se ofrece para programar viajes)</label>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/rutas">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`,
  styles: `
    .paradas { display: grid; gap: .75rem; }
    .agregar-parada { justify-self: start; }
    .parada { display: grid; grid-template-columns: auto minmax(0, 2fr) minmax(0, 1fr) auto; gap: .75rem; align-items: start; }
    .parada__num { margin-top: 2rem; width: 1.6rem; height: 1.6rem; border-radius: 50%; display: grid; place-items: center;
      background: var(--c-primario-suave); color: var(--c-primario); font-weight: 600; font-size: .85rem; }
    .parada__quitar { margin-top: 1.6rem; }
    @media (max-width: 640px) {
      .parada { grid-template-columns: auto minmax(0, 1fr) auto; }
      .parada .campo:nth-of-type(2) { grid-column: 2; grid-row: 2; }
    }
  `
})
export class RutaFormComponent extends PaginaFormulario {
  private readonly rutas = inject(RutasService);
  protected readonly ciudades = signal<Ciudad[]>([]);
  private readonly rutasExistentes = signal<Ruta[]>([]);

  private readonly fb = inject(FormBuilder);
  protected readonly maxParadas = MAX_PARADAS;
  protected readonly form = this.fb.group({
    paradas: this.fb.array<FormGroup<{ nombre: FormControl<string | null>; minutosDesdeOrigen: FormControl<number | null> }>>([]),
    idCiudadOrigen: [null as number | null, Validators.required],
    idCiudadDestino: [null as number | null, Validators.required],
    distanciaKm: [null as number | null, [Validators.required, Validators.min(0.1), Validators.max(99999.9)]],
    tiempoEstimadoMin: [null as number | null, [Validators.required, Validators.min(1), Validators.max(10080)]],
    activo: [true]
  }, { validators: ciudadesDistintas });

  protected readonly duracion = duracion;
  protected readonly velocidad = VELOCIDAD_PROMEDIO_KMH;

  protected readonly tiempo = toSignal(this.form.controls.tiempoEstimadoMin.valueChanges, { initialValue: null });
  private readonly intento = signal(false);
  private readonly valoresParadas = toSignal(this.form.controls.paradas.valueChanges, { initialValue: [] });
  /** Reglas del catálogo sobre las paradas, para avisarlas antes de enviar. */
  protected readonly errorParadas = computed(() => {
    if (!this.intento()) return null;
    const ps = this.valoresParadas().map(p => ({ nombre: (p.nombre ?? '').trim().toLocaleLowerCase(), min: p.minutosDesdeOrigen }));
    const nombres = ps.map(p => p.nombre).filter(n => n);
    if (new Set(nombres).size < nombres.length) return 'Hay paradas con el mismo nombre.';
    const mins = ps.map(p => p.min).filter(m => m != null);
    if (new Set(mins).size < mins.length) return 'Dos paradas no pueden estar a los mismos minutos de la salida.';
    const extremos = [this.form.controls.idCiudadOrigen.value, this.form.controls.idCiudadDestino.value]
      .map(id => this.ciudades().find(c => c.idCiudad === id)?.nombre.toLocaleLowerCase());
    if (ps.some(p => p.nombre && extremos.includes(p.nombre))) return 'El origen y el destino no van como paradas.';
    return null;
  });

  protected readonly origen = toSignal(this.form.controls.idCiudadOrigen.valueChanges, { initialValue: null });
  /** Solo ciudades de otro departamento y sin ruta ya registrada desde el origen elegido. */
  protected readonly destinos = computed(() =>
    destinosValidos(this.ciudades(), this.rutasExistentes(), this.origen(), this.id));

  constructor() {
    super();
    // Al cambiar el origen, el destino elegido puede dejar de ser válido.
    this.form.controls.idCiudadOrigen.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      const d = this.form.controls.idCiudadDestino.value;
      if (d !== null && !this.destinos().some(c => c.idCiudad === d)) this.form.controls.idCiudadDestino.setValue(null);
    });
    // El tiempo se calcula solo a partir de la distancia.
    this.form.controls.distanciaKm.valueChanges.pipe(takeUntilDestroyed()).subscribe(km =>
      this.form.controls.tiempoEstimadoMin.setValue(tiempoEstimado(km)));
    this.cargar(forkJoin([inject(CiudadesService).listar(), this.rutas.listar(), this.id ? this.rutas.obtener(this.id) : of(null)]),
      ([ciudades, rutas, r]) => {
        this.ciudades.set([...ciudades].sort((a, b) => a.nombre.localeCompare(b.nombre)));
        this.rutasExistentes.set(rutas);
        if (r) {
          r.paradas.forEach(() => this.agregarParada());
          this.form.patchValue(r);
        }
      });
  }

  protected agregarParada(): void {
    this.form.controls.paradas.push(this.fb.group({
      nombre: ['' as string | null, [Validators.required, Validators.minLength(2), Validators.maxLength(80)]],
      minutosDesdeOrigen: [null as number | null, [Validators.required, Validators.min(1)]]
    }));
  }

  protected quitarParada(i: number): void { this.form.controls.paradas.removeAt(i); }

  protected guardar(): void {
    this.intento.set(true);
    const tiempo = Number(this.form.controls.tiempoEstimadoMin.value);
    const fueraDeRango = this.form.controls.paradas.controls.some(p => Number(p.controls.minutosDesdeOrigen.value) >= tiempo);
    if (this.errorParadas() || fueraDeRango) { this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const dto: RutaGuardar = {
      idCiudadOrigen: v.idCiudadOrigen!, idCiudadDestino: v.idCiudadDestino!,
      distanciaKm: Number(v.distanciaKm), tiempoEstimadoMin: Number(v.tiempoEstimadoMin), activo: !!v.activo,
      paradas: v.paradas.map(p => ({ nombre: (p.nombre ?? '').trim(), minutosDesdeOrigen: Number(p.minutosDesdeOrigen) }))
    };
    this.enviar(this.form, () => this.id ? this.rutas.actualizar(this.id, dto) : this.rutas.crear(dto),
      r => this.volver('/catalogo/rutas', `Ruta ${r.origen} → ${r.destino} guardada.`));
  }
}
