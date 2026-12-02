import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Ciudad, Sucursal } from '../../core/models/catalogo';
import { CiudadesService, SucursalesService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario, vacioANull } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent, EstadoComponent } from '../../shared/ui.components';

/**
 * Sucursales: terminales u oficinas donde se vende en ventanilla. Se asignan a los usuarios en
 * Seguridad > Usuarios; el usuario guarda el nombre, por eso no se renombran ni se borran: se desactivan.
 */
@Component({
  selector: 'app-sucursales',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent, EstadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Sucursales" subtitulo="Terminales y oficinas donde se vende en ventanilla. Se asignan a cada vendedor.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nueva sucursal</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra"><app-buscador [listado]="listado" placeholder="Buscar por nombre, ciudad o dirección" /></div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay sucursales que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Sucursal</th><th>Ciudad</th><th>Dirección</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (s of listado.visibles(); track s.idSucursal) {
                <tr>
                  <td data-etiqueta="Sucursal"><strong>{{ s.nombre }}</strong></td>
                  <td data-etiqueta="Ciudad">{{ s.ciudad }} <span class="texto-3">({{ s.departamento }})</span></td>
                  <td data-etiqueta="Dirección" class="texto-2">{{ s.direccion ?? '—' }}</td>
                  <td data-etiqueta="Estado"><app-estado [activo]="s.activo" si="Activa" no="Inactiva" /></td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[s.idSucursal, 'editar']" aria-label="Editar" title="Editar"><app-icono nombre="editar" /></a>
                    @if (s.activo) {
                      <button type="button" class="btn btn--icono btn--peligro-texto" (click)="desactivar(s)" aria-label="Desactivar" title="Desactivar"><app-icono nombre="borrar" /></button>
                    }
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
export class SucursalesComponent extends PaginaListado<Sucursal> {
  private readonly sucursales = inject(SucursalesService);
  protected readonly listado = new Listado<Sucursal>(s => [s.nombre, s.ciudad, s.departamento, s.direccion]);
  protected fuente = () => this.sucursales.listar();

  constructor() { super(); this.recargar(); }

  protected desactivar(s: Sucursal): void {
    void this.confirmarYEjecutar('Desactivar sucursal',
      `${s.nombre} ya no se podrá asignar a usuarios. Los usuarios que la tienen y sus ventas la conservan.`, 'Desactivar',
      () => this.sucursales.actualizar(s.idSucursal, { nombre: s.nombre, idCiudad: s.idCiudad, direccion: s.direccion, activo: false }),
      `${s.nombre} desactivada.`);
  }
}

@Component({
  selector: 'app-sucursal-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar sucursal' : 'Nueva sucursal'" />
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo">
            <span>Nombre</span>
            <input formControlName="nombre" maxlength="80" placeholder="Terminal Santa Cruz" [readonly]="esEdicion" />
            @if (esEdicion) { <small class="campo__ayuda">No se cambia: los usuarios y las ventas guardan este nombre. Si cambió, cree otra y desactive esta.</small> }
            <app-error-campo [control]="form.controls.nombre" />
          </label>
          <label class="campo">
            <span>Ciudad</span>
            <select formControlName="idCiudad">
              <option [ngValue]="null" disabled>Seleccione…</option>
              @for (c of ciudades(); track c.idCiudad) { <option [ngValue]="c.idCiudad">{{ c.nombre }} ({{ c.departamento }})</option> }
            </select>
            <app-error-campo [control]="form.controls.idCiudad" />
          </label>
          <label class="campo">
            <span>Dirección <span class="opcional">(opcional)</span></span>
            <input formControlName="direccion" maxlength="150" />
            <app-error-campo [control]="form.controls.direccion" />
          </label>
        </div>
        <label class="casilla"><input type="checkbox" formControlName="activo" /> Sucursal activa (se puede asignar a usuarios)</label>
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/sucursales">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class SucursalFormComponent extends PaginaFormulario {
  private readonly sucursales = inject(SucursalesService);
  protected readonly ciudades = signal<Ciudad[]>([]);

  protected readonly form = inject(FormBuilder).group({
    nombre: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(80)]],
    idCiudad: [null as number | null, Validators.required],
    direccion: ['', Validators.maxLength(150)],
    activo: [true]
  });

  constructor() {
    super();
    this.cargar(forkJoin([inject(CiudadesService).listar(), this.id ? this.sucursales.obtener(this.id) : of(null)]), ([ciudades, s]) => {
      this.ciudades.set([...ciudades].sort((a, b) => a.nombre.localeCompare(b.nombre)));
      if (s) this.form.patchValue({ ...s, direccion: s.direccion ?? '' });
    });
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto = { nombre: v.nombre!.trim(), idCiudad: v.idCiudad!, direccion: vacioANull(v.direccion ?? ''), activo: !!v.activo };
    this.enviar(this.form, () => this.id ? this.sucursales.actualizar(this.id, dto) : this.sucursales.crear(dto),
      s => this.volver('/catalogo/sucursales', `Sucursal ${s.nombre} guardada.`));
  }
}
