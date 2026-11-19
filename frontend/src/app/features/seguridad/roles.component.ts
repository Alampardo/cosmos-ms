import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of, switchMap } from 'rxjs';
import { Permiso, Rol } from '../../core/models/seguridad';
import { PermisosService, RolesService } from '../../core/services/seguridad.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado, normalizar } from '../../shared/listado';
import { PaginaFormulario, vacioANull } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent, EstadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-roles',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent, EstadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Roles" subtitulo="Un rol por actor del sistema; cada rol agrupa permisos.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo rol</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por rol o permiso" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay roles que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Rol</th><th>Descripción</th><th>Permisos</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (r of listado.visibles(); track r.idRol) {
                <tr>
                  <td data-etiqueta="Rol"><strong>{{ r.nombre }}</strong></td>
                  <td data-etiqueta="Descripción" class="texto-2">{{ r.descripcion || '—' }}</td>
                  <td data-etiqueta="Permisos"><span class="insignias">@for (p of r.permisos; track p.idPermiso) { <span class="insignia mono">{{ p.codigo }}</span> }</span></td>
                  <td data-etiqueta="Estado"><app-estado [activo]="r.activo" /></td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[r.idRol, 'editar']" aria-label="Editar"><app-icono nombre="editar" /></a>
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
export class RolesComponent extends PaginaListado<Rol> {
  private readonly roles = inject(RolesService);
  protected readonly listado = new Listado<Rol>(r => [r.nombre, r.descripcion, ...r.permisos.map(p => p.codigo)]);
  protected fuente = () => this.roles.listar();

  constructor() { super(); this.recargar(); }

  protected eliminar(r: Rol): void {
    void this.confirmarYEjecutar('Eliminar rol', `¿Eliminar el rol ${r.nombre}? Si tiene usuarios, Seguridad no lo permitirá; en ese caso desactívelo.`,
      'Eliminar', () => this.roles.eliminar(r.idRol), `Rol ${r.nombre} eliminado.`);
  }
}

@Component({
  selector: 'app-rol-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar rol' : 'Nuevo rol'"
                      subtitulo="Agregar un permiso al rol lo concede a todos sus usuarios; quitarlo se lo quita a todos." />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo"><span>Nombre</span><input formControlName="nombre" maxlength="50" class="mono" placeholder="Ej. SUPERVISOR" /><app-error-campo [control]="form.controls.nombre" /></label>
          <label class="campo"><span>Descripción <span class="opcional">(opcional)</span></span><input formControlName="descripcion" maxlength="255" /><app-error-campo [control]="form.controls.descripcion" /></label>
        </div>
        <fieldset>
          <legend>Permisos ({{ seleccion().size }} de {{ permisos().length }})</legend>
          <label class="buscador filtro">
            <input type="search" placeholder="Filtrar permisos" [value]="filtro()" (input)="filtro.set($any($event.target).value)" aria-label="Filtrar permisos" />
          </label>
          <div class="lista-casillas">
            @for (p of permisosVisibles(); track p.idPermiso) {
              <label class="casilla-tarjeta">
                <input type="checkbox" [checked]="seleccion().has(p.idPermiso)" (change)="alternar(p.idPermiso)" />
                <span><strong class="mono">{{ p.codigo }}</strong><small>{{ p.nombre }}</small></span>
              </label>
            }
          </div>
          @if (sinPermisos()) { <small class="campo__error">Un rol sin permisos no se puede asignar a usuarios.</small> }
        </fieldset>
        @if (esEdicion) { <label class="casilla"><input type="checkbox" formControlName="activo" /> Rol activo</label> }
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/seguridad/roles">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`,
  styles: `.filtro { margin-bottom: .75rem; max-width: 320px; }`
})
export class RolFormComponent extends PaginaFormulario {
  private readonly roles = inject(RolesService);
  protected readonly permisos = signal<Permiso[]>([]);
  protected readonly seleccion = signal(new Set<number>());
  protected readonly filtro = signal('');
  protected readonly sinPermisos = signal(false);
  private originales = new Set<number>();

  protected readonly permisosVisibles = computed(() => {
    const q = normalizar(this.filtro().trim());
    return q ? this.permisos().filter(p => normalizar(`${p.codigo} ${p.nombre}`).includes(q)) : this.permisos();
  });

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nombre: ['', [Validators.required, Validators.maxLength(50)]],
    descripcion: ['', Validators.maxLength(255)],
    activo: [true]
  });

  constructor() {
    super();
    this.cargar(forkJoin([inject(PermisosService).listar(), this.id ? this.roles.obtener(this.id) : of(null)]), ([permisos, r]) => {
      this.permisos.set(permisos);
      if (r) {
        this.form.patchValue({ ...r, descripcion: r.descripcion ?? '' });
        this.originales = new Set(r.permisos.map(p => p.idPermiso));
        this.seleccion.set(new Set(this.originales));
      }
    });
  }

  protected alternar(id: number): void {
    const s = new Set(this.seleccion());
    if (!s.delete(id)) s.add(id);
    this.seleccion.set(s);
    this.sinPermisos.set(s.size === 0);
  }

  protected guardar(): void {
    if (this.seleccion().size === 0) { this.sinPermisos.set(true); this.form.markAllAsTouched(); return; }
    const v = this.form.getRawValue();
    const nombre = v.nombre.trim().toUpperCase();
    const descripcion = vacioANull(v.descripcion);
    const idPermisos = [...this.seleccion()];
    if (!this.id) {
      this.enviar(this.form, () => this.roles.crear({ nombre, descripcion, idPermisos }), r => this.volver('/seguridad/roles', `Rol ${r.nombre} creado.`));
      return;
    }
    const id = this.id;
    const cambiaron = idPermisos.length !== this.originales.size || idPermisos.some(p => !this.originales.has(p));
    this.enviar(this.form,
      () => this.roles.actualizar(id, { nombre, descripcion, activo: v.activo }).pipe(switchMap(r => cambiaron ? this.roles.asignarPermisos(id, idPermisos) : of(r))),
      r => this.volver('/seguridad/roles', `Rol ${r.nombre} guardado.`));
  }
}
