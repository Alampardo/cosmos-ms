import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Permiso, PermisoGuardar } from '../../core/models/seguridad';
import { PermisosService } from '../../core/services/seguridad.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario, vacioANull } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-permisos',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Permisos" subtitulo="Códigos que viajan en el token. Cada microservicio exige los suyos.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo permiso</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por código, nombre o descripción" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay permisos que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Código</th><th>Nombre</th><th>Descripción</th><th></th></tr></thead>
            <tbody>
              @for (p of listado.visibles(); track p.idPermiso) {
                <tr>
                  <td data-etiqueta="Código"><strong class="mono">{{ p.codigo }}</strong></td>
                  <td data-etiqueta="Nombre">{{ p.nombre }}</td>
                  <td data-etiqueta="Descripción" class="texto-2">{{ p.descripcion || '—' }}</td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[p.idPermiso, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
                    <button type="button" class="btn btn--icono btn--peligro-texto" (click)="eliminar(p)" aria-label="Eliminar"><app-icono nombre="borrar" /></button>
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
export class PermisosComponent extends PaginaListado<Permiso> {
  private readonly permisos = inject(PermisosService);
  protected readonly listado = new Listado<Permiso>(p => [p.codigo, p.nombre, p.descripcion]);
  protected fuente = () => this.permisos.listar();

  constructor() { super(); this.recargar(); }

  protected eliminar(p: Permiso): void {
    void this.confirmarYEjecutar('Eliminar permiso', `¿Eliminar ${p.codigo}? Si algún rol lo usa, Seguridad no lo permitirá.`,
      'Eliminar', () => this.permisos.eliminar(p.idPermiso), `Permiso ${p.codigo} eliminado.`);
  }
}

@Component({
  selector: 'app-permiso-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar permiso' : 'Nuevo permiso'"
                      subtitulo="Un permiso nuevo no hace nada por sí solo: el microservicio correspondiente debe exigirlo." />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo"><span>Código</span>
            <input formControlName="codigo" maxlength="80" class="mono" placeholder="VENTAS_CREAR" (input)="mayusculas()" />
            <small class="campo__ayuda">Mayúsculas, números y guion bajo.</small>
            <app-error-campo [control]="form.controls.codigo" patron="Solo mayúsculas, números y guion bajo (ej. VENTAS_CREAR)." /></label>
          <label class="campo"><span>Nombre</span><input formControlName="nombre" maxlength="100" /><app-error-campo [control]="form.controls.nombre" /></label>
        </div>
        <label class="campo"><span>Descripción <span class="opcional">(opcional)</span></span>
          <textarea formControlName="descripcion" maxlength="255"></textarea><app-error-campo [control]="form.controls.descripcion" /></label>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/seguridad/permisos">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`
})
export class PermisoFormComponent extends PaginaFormulario {
  private readonly permisos = inject(PermisosService);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    codigo: ['', [Validators.required, Validators.maxLength(80), Validators.pattern(/^[A-Z0-9_]+$/)]],
    nombre: ['', [Validators.required, Validators.maxLength(100)]],
    descripcion: ['', Validators.maxLength(255)]
  });

  constructor() {
    super();
    if (this.id) this.cargar(this.permisos.obtener(this.id), p => this.form.patchValue({ ...p, descripcion: p.descripcion ?? '' }));
  }

  protected mayusculas(): void {
    const c = this.form.controls.codigo;
    const v = c.value.toUpperCase().replace(/[\s-]+/g, '_');
    if (v !== c.value) c.setValue(v);
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto: PermisoGuardar = { codigo: v.codigo.trim(), nombre: v.nombre.trim(), descripcion: vacioANull(v.descripcion) };
    this.enviar(this.form, () => this.id ? this.permisos.actualizar(this.id, dto) : this.permisos.crear(dto),
      p => this.volver('/seguridad/permisos', `Permiso ${p.codigo} guardado.`));
  }
}
