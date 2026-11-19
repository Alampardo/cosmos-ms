import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Ruta, Tarifa, TarifaGuardar, TipoServicio } from '../../core/models/catalogo';
import { RutasService, TarifasService, TiposServicioService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

const hoy = (): string => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

/** Vigente hoy, futura o vencida. */
export function vigencia(t: Tarifa): 'vigente' | 'futura' | 'vencida' {
  const h = hoy();
  if (t.vigenteDesde > h) return 'futura';
  return t.vigenteHasta && t.vigenteHasta < h ? 'vencida' : 'vigente';
}

@Component({
  selector: 'app-tarifas',
  imports: [RouterLink, CurrencyPipe, DatePipe, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Tarifas" subtitulo="Precio del pasaje por ruta y tipo de servicio, con su período de vigencia.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nueva tarifa</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra">
          <app-buscador [listado]="listado" placeholder="Buscar por ruta o tipo de servicio" />
          <label class="casilla"><input type="checkbox" [checked]="!!listado.condicion()" (change)="alternarVigentes()" /> Solo vigentes hoy</label>
        </div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay tarifas que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Ruta</th><th>Servicio</th><th class="num">Precio</th><th>Vigencia</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (t of listado.visibles(); track t.idTarifa) {
                <tr>
                  <td data-etiqueta="Ruta"><strong>{{ t.origen }} → {{ t.destino }}</strong></td>
                  <td data-etiqueta="Servicio">{{ t.tipoServicio }}</td>
                  <td data-etiqueta="Precio" class="num"><strong>{{ t.precio | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong></td>
                  <td data-etiqueta="Vigencia">{{ t.vigenteDesde | date: 'dd/MM/yyyy' }} – {{ t.vigenteHasta ? (t.vigenteHasta | date: 'dd/MM/yyyy') : 'sin fin' }}</td>
                  <td data-etiqueta="Estado">
                    @switch (vigencia(t)) {
                      @case ('vigente') { <span class="insignia insignia--ok">Vigente</span> }
                      @case ('futura') { <span class="insignia insignia--primaria">Futura</span> }
                      @default { <span class="insignia insignia--apagada">Vencida</span> }
                    }
                  </td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[t.idTarifa, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
                    <button type="button" class="btn btn--icono btn--peligro-texto" (click)="eliminar(t)" aria-label="Eliminar"><app-icono nombre="borrar" /></button>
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
export class TarifasComponent extends PaginaListado<Tarifa> {
  private readonly tarifas = inject(TarifasService);
  protected readonly listado = new Listado<Tarifa>(t => [t.origen, t.destino, t.tipoServicio, t.precio]);
  protected readonly vigencia = vigencia;

  protected fuente = () => this.tarifas.listar();

  constructor() { super(); this.recargar(); }

  protected alternarVigentes(): void {
    this.listado.condicion.set(this.listado.condicion() ? null : t => vigencia(t) === 'vigente');
    this.listado.pagina.set(1);
  }

  protected eliminar(t: Tarifa): void {
    void this.confirmarYEjecutar('Eliminar tarifa', `¿Eliminar la tarifa ${t.tipoServicio} de ${t.origen} → ${t.destino}? Las ventas ya hechas conservan su precio.`,
      'Eliminar', () => this.tarifas.eliminar(t.idTarifa), 'Tarifa eliminada.');
  }
}

/** La vigencia no puede terminar antes de empezar. */
function rangoValido(g: AbstractControl): ValidationErrors | null {
  const { vigenteDesde: d, vigenteHasta: h } = g.value;
  return d && h && h < d ? { rango: 'La fecha de fin no puede ser anterior a la de inicio.' } : null;
}

@Component({
  selector: 'app-tarifa-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar tarifa' : 'Nueva tarifa'"
                      subtitulo="Dos tarifas de la misma ruta y servicio no pueden superponer sus fechas." />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo">
            <span>Ruta</span>
            <select formControlName="idRuta">
              <option [ngValue]="null" disabled>Seleccione…</option>
              @for (r of rutas(); track r.idRuta) { <option [ngValue]="r.idRuta">{{ r.origen }} → {{ r.destino }}</option> }
            </select>
            <app-error-campo [control]="form.controls.idRuta" />
          </label>
          <label class="campo">
            <span>Tipo de servicio</span>
            <select formControlName="idTipoServicio">
              <option [ngValue]="null" disabled>Seleccione…</option>
              @for (t of tipos(); track t.idTipoServicio) { <option [ngValue]="t.idTipoServicio">{{ t.nombre }}</option> }
            </select>
            <app-error-campo [control]="form.controls.idTipoServicio" />
          </label>
          <label class="campo">
            <span>Precio (Bs)</span>
            <input type="number" formControlName="precio" min="0.01" step="0.50" inputmode="decimal" />
            <app-error-campo [control]="form.controls.precio" />
          </label>
          <label class="campo">
            <span>Vigente desde</span>
            <input type="date" formControlName="vigenteDesde" />
            <app-error-campo [control]="form.controls.vigenteDesde" />
          </label>
          <label class="campo">
            <span>Vigente hasta <span class="opcional">(opcional)</span></span>
            <input type="date" formControlName="vigenteHasta" />
            <small class="campo__ayuda">Vacío = sin fecha de fin.</small>
            @if (form.errors?.['rango'] && form.controls.vigenteHasta.touched) { <small class="campo__error">{{ form.errors?.['rango'] }}</small> }
          </label>
        </div>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/tarifas">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`
})
export class TarifaFormComponent extends PaginaFormulario {
  private readonly tarifas = inject(TarifasService);
  protected readonly rutas = signal<Ruta[]>([]);
  protected readonly tipos = signal<TipoServicio[]>([]);

  protected readonly form = inject(FormBuilder).group({
    idRuta: [null as number | null, Validators.required],
    idTipoServicio: [null as number | null, Validators.required],
    precio: [null as number | null, [Validators.required, Validators.min(0.01), Validators.max(99999999.99)]],
    vigenteDesde: [hoy(), Validators.required],
    vigenteHasta: [null as string | null]
  }, { validators: rangoValido });

  constructor() {
    super();
    this.cargar(forkJoin([inject(RutasService).listar(), inject(TiposServicioService).listar(), this.id ? this.tarifas.obtener(this.id) : of(null)]),
      ([rutas, tipos, t]) => {
        this.rutas.set(rutas);
        this.tipos.set(tipos);
        if (t) this.form.patchValue(t);
      });
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto: TarifaGuardar = {
      idRuta: v.idRuta!, idTipoServicio: v.idTipoServicio!, precio: Number(v.precio),
      vigenteDesde: v.vigenteDesde!, vigenteHasta: v.vigenteHasta || null
    };
    this.enviar(this.form, () => this.id ? this.tarifas.actualizar(this.id, dto) : this.tarifas.crear(dto),
      t => this.volver('/catalogo/tarifas', `Tarifa ${t.tipoServicio} ${t.origen} → ${t.destino} guardada.`));
  }
}
