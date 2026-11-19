import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TipoServicio, TipoServicioGuardar } from '../../core/models/catalogo';
import { TiposServicioService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario, vacioANull } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-tipos-servicio',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Tipos de servicio" subtitulo="Categorías de bus (cama, semicama, normal). El precio depende de la ruta y del tipo.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo tipo</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por nombre o descripción" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay tipos de servicio que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Nombre</th><th>Descripción</th><th></th></tr></thead>
            <tbody>
              @for (t of listado.visibles(); track t.idTipoServicio) {
                <tr>
                  <td data-etiqueta="Nombre"><strong>{{ t.nombre }}</strong></td>
                  <td data-etiqueta="Descripción" class="texto-2">{{ t.descripcion || '—' }}</td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[t.idTipoServicio, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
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
export class TiposServicioComponent extends PaginaListado<TipoServicio> {
  private readonly tipos = inject(TiposServicioService);
  protected readonly listado = new Listado<TipoServicio>(t => [t.nombre, t.descripcion]);
  protected fuente = () => this.tipos.listar();

  constructor() { super(); this.recargar(); }

  protected eliminar(t: TipoServicio): void {
    void this.confirmarYEjecutar('Eliminar tipo de servicio', `¿Eliminar ${t.nombre}? Si algún bus o tarifa lo usa, el catálogo no lo permitirá.`,
      'Eliminar', () => this.tipos.eliminar(t.idTipoServicio), `${t.nombre} eliminado.`);
  }
}

@Component({
  selector: 'app-tipo-servicio-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar tipo de servicio' : 'Nuevo tipo de servicio'" />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <label class="campo">
          <span>Nombre</span>
          <input formControlName="nombre" maxlength="30" placeholder="Ej. CAMA" />
          <app-error-campo [control]="form.controls.nombre" />
        </label>
        <label class="campo">
          <span>Descripción <span class="opcional">(opcional)</span></span>
          <textarea formControlName="descripcion" maxlength="255"></textarea>
          <app-error-campo [control]="form.controls.descripcion" />
        </label>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/tipos-servicio">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`
})
export class TipoServicioFormComponent extends PaginaFormulario {
  private readonly tipos = inject(TiposServicioService);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nombre: ['', [Validators.required, Validators.maxLength(30)]],
    descripcion: ['', Validators.maxLength(255)]
  });

  constructor() {
    super();
    if (this.id) this.cargar(this.tipos.obtener(this.id), t => this.form.patchValue({ ...t, descripcion: t.descripcion ?? '' }));
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto: TipoServicioGuardar = { nombre: v.nombre.trim().toUpperCase(), descripcion: vacioANull(v.descripcion) };
    this.enviar(this.form, () => this.id ? this.tipos.actualizar(this.id, dto) : this.tipos.crear(dto),
      t => this.volver('/catalogo/tipos-servicio', `Tipo de servicio ${t.nombre} guardado.`));
  }
}
