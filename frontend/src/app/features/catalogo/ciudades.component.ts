import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Ciudad, Departamento } from '../../core/models/catalogo';
import { CiudadesService, DepartamentosService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-ciudades',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Ciudades" subtitulo="Ciudades donde hay terminal, agrupadas por departamento.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nueva ciudad</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por ciudad o departamento" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay ciudades que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Ciudad</th><th>Departamento</th><th></th></tr></thead>
            <tbody>
              @for (c of listado.visibles(); track c.idCiudad) {
                <tr>
                  <td data-etiqueta="Ciudad"><strong>{{ c.nombre }}</strong></td>
                  <td data-etiqueta="Departamento">{{ c.departamento }}</td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[c.idCiudad, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
                    <button type="button" class="btn btn--icono btn--peligro-texto" (click)="eliminar(c)" aria-label="Eliminar"><app-icono nombre="borrar" /></button>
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
export class CiudadesComponent extends PaginaListado<Ciudad> {
  private readonly ciudades = inject(CiudadesService);
  protected readonly listado = new Listado<Ciudad>(c => [c.nombre, c.departamento]);
  protected fuente = () => this.ciudades.listar();

  constructor() { super(); this.recargar(); }

  protected eliminar(c: Ciudad): void {
    void this.confirmarYEjecutar('Eliminar ciudad', `¿Eliminar ${c.nombre}? Si alguna ruta la usa, el catálogo no lo permitirá.`,
      'Eliminar', () => this.ciudades.eliminar(c.idCiudad), `${c.nombre} eliminada.`);
  }
}

@Component({
  selector: 'app-ciudad-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar ciudad' : 'Nueva ciudad'" />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo">
            <span>Departamento</span>
            <select formControlName="idDepartamento">
              <option [ngValue]="null" disabled>Seleccione…</option>
              @for (d of departamentos(); track d.idDepartamento) { <option [ngValue]="d.idDepartamento">{{ d.nombre }}</option> }
            </select>
            <app-error-campo [control]="form.controls.idDepartamento" />
          </label>
          <label class="campo">
            <span>Nombre</span>
            <input formControlName="nombre" maxlength="80" />
            <app-error-campo [control]="form.controls.nombre" />
          </label>
        </div>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/ciudades">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class CiudadFormComponent extends PaginaFormulario {
  private readonly ciudades = inject(CiudadesService);
  protected readonly departamentos = signal<Departamento[]>([]);

  protected readonly form = inject(FormBuilder).group({
    idDepartamento: [null as number | null, Validators.required],
    nombre: ['', [Validators.required, Validators.maxLength(80)]]
  });

  constructor() {
    super();
    this.cargar(forkJoin([inject(DepartamentosService).listar(), this.id ? this.ciudades.obtener(this.id) : of(null)]), ([deps, c]) => {
      this.departamentos.set(deps);
      if (c) this.form.patchValue(c);
    });
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto = { idDepartamento: v.idDepartamento!, nombre: v.nombre!.trim() };
    this.enviar(this.form, () => this.id ? this.ciudades.actualizar(this.id, dto) : this.ciudades.crear(dto),
      c => this.volver('/catalogo/ciudades', `Ciudad ${c.nombre} guardada.`));
  }
}
