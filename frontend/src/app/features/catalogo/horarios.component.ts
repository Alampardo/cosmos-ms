import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Dia, DIAS, Horario, HorarioGuardar, Ruta } from '../../core/models/catalogo';
import { HorariosService, RutasService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent, EstadoComponent } from '../../shared/ui.components';
import { duracion } from './rutas.component';

const hhmm = (t: string): string => t.slice(0, 5);

@Component({
  selector: 'app-horarios',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent, EstadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Horarios" subtitulo="Salidas regulares de cada ruta y los días en que operan.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo horario</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por ruta, hora o día (ej. 08:00, SAB)" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay horarios que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Ruta</th><th>Salida</th><th>Llegada</th><th>Duración</th><th>Días</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (h of listado.visibles(); track h.idHorario) {
                <tr>
                  <td data-etiqueta="Ruta"><strong>{{ h.origen }} → {{ h.destino }}</strong></td>
                  <td data-etiqueta="Salida"><span class="mono">{{ hhmm(h.horaSalida) }}</span></td>
                  <td data-etiqueta="Llegada"><span class="mono">{{ hhmm(h.horaLlegada) }}</span>@if (h.llegaDiaSiguiente) {<span class="texto-3"> +1 día</span>}</td>
                  <td data-etiqueta="Duración">{{ duracion(h.duracionMin) }}</td>
                  <td data-etiqueta="Días"><span class="dias">@for (d of dias; track d) { <span [class.on]="h.dias.includes(d)">{{ d.slice(0, 2) }}</span> }</span></td>
                  <td data-etiqueta="Estado"><app-estado [activo]="h.activo" /></td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[h.idHorario, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
                    <button type="button" class="btn btn--icono btn--peligro-texto" (click)="eliminar(h)" aria-label="Eliminar"><app-icono nombre="borrar" /></button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
        <app-paginador [listado]="listado" />
      </section>
    </div>`,
  styles: `.dias { display: inline-flex; gap: 2px; span { width: 22px; text-align: center; font-size: .72rem; font-weight: 700; border-radius: 4px; padding: 1px 0; color: var(--c-texto-3); background: #eef0f5; }
    span.on { background: var(--c-primario-suave); color: var(--c-primario); } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class HorariosComponent extends PaginaListado<Horario> {
  private readonly horarios = inject(HorariosService);
  protected readonly listado = new Listado<Horario>(h => [h.origen, h.destino, hhmm(h.horaSalida), hhmm(h.horaLlegada), ...h.dias]);
  protected readonly dias = DIAS;
  protected readonly hhmm = hhmm;
  protected readonly duracion = duracion;
  protected fuente = () => this.horarios.listar();

  constructor() { super(); this.recargar(); }

  protected eliminar(h: Horario): void {
    void this.confirmarYEjecutar('Eliminar horario', `¿Eliminar la salida de las ${hhmm(h.horaSalida)} de ${h.origen} → ${h.destino}?`,
      'Eliminar', () => this.horarios.eliminar(h.idHorario), 'Horario eliminado.');
  }
}

function alMenosUnDia(c: AbstractControl): ValidationErrors | null {
  return (c.value as Dia[]).length ? null : { sinDias: 'Elija al menos un día de la semana.' };
}

@Component({
  selector: 'app-horario-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar horario' : 'Nuevo horario'" />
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
            <span>Hora de salida</span>
            <input type="time" formControlName="horaSalida" />
            <app-error-campo [control]="form.controls.horaSalida" />
          </label>
          <label class="campo">
            <span>Hora de llegada</span>
            <input type="time" formControlName="horaLlegada" />
            <small class="campo__ayuda">Si es menor que la salida, llega al día siguiente.</small>
            <app-error-campo [control]="form.controls.horaLlegada" />
          </label>
        </div>
        <fieldset>
          <legend>Días en que opera</legend>
          <div class="opciones">
            @for (d of dias; track d) {
              <label class="opcion-chip"><input type="checkbox" [checked]="form.controls.dias.value.includes(d)" (change)="alternar(d)" />{{ nombres[d] }}</label>
            }
          </div>
          <app-error-campo [control]="form.controls.dias" />
        </fieldset>
        <label class="casilla"><input type="checkbox" formControlName="activo" /> Horario activo</label>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/horarios">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`
})
export class HorarioFormComponent extends PaginaFormulario {
  private readonly horarios = inject(HorariosService);
  protected readonly rutas = signal<Ruta[]>([]);
  protected readonly dias = DIAS;
  protected readonly nombres: Record<Dia, string> = { LUN: 'Lunes', MAR: 'Martes', MIE: 'Miércoles', JUE: 'Jueves', VIE: 'Viernes', SAB: 'Sábado', DOM: 'Domingo' };

  protected readonly form = inject(FormBuilder).nonNullable.group({
    idRuta: [null as number | null, Validators.required],
    horaSalida: ['', Validators.required],
    horaLlegada: ['', Validators.required],
    dias: [[...DIAS] as Dia[], alMenosUnDia],
    activo: [true]
  });

  constructor() {
    super();
    this.cargar(forkJoin([inject(RutasService).listar(), this.id ? this.horarios.obtener(this.id) : of(null)]), ([rutas, h]) => {
      this.rutas.set(rutas);
      if (h) this.form.patchValue({ ...h, horaSalida: hhmm(h.horaSalida), horaLlegada: hhmm(h.horaLlegada) });
    });
  }

  protected alternar(d: Dia): void {
    const c = this.form.controls.dias;
    const actual = c.value;
    c.setValue(actual.includes(d) ? actual.filter(x => x !== d) : DIAS.filter(x => x === d || actual.includes(x)));
    c.markAsTouched();
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto: HorarioGuardar = { idRuta: v.idRuta!, horaSalida: v.horaSalida, horaLlegada: v.horaLlegada, dias: v.dias, activo: v.activo };
    this.enviar(this.form, () => this.id ? this.horarios.actualizar(this.id, dto) : this.horarios.crear(dto),
      h => this.volver('/catalogo/horarios', `Horario de las ${hhmm(h.horaSalida)} guardado.`));
  }
}
