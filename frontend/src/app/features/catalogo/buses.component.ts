import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { Bus, BusGuardar, TipoServicio } from '../../core/models/catalogo';
import { BusesService, TiposServicioService } from '../../core/services/catalogo.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent, EstadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-buses',
  imports: [RouterLink, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent, EstadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Buses" subtitulo="Flota y plano de asientos de cada bus.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo bus</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra">
          <app-buscador [listado]="listado" placeholder="Buscar por número, placa, marca o servicio" />
          <label class="casilla"><input type="checkbox" [checked]="!!listado.condicion()" (change)="alternarActivos()" /> Solo activos</label>
        </div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay buses que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>N.º</th><th>Placa</th><th>Marca y modelo</th><th>Servicio</th><th class="num">Asientos</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (b of listado.visibles(); track b.idBus) {
                <tr>
                  <td data-etiqueta="N.º"><strong>{{ b.numeroInterno }}</strong></td>
                  <td data-etiqueta="Placa"><span class="mono">{{ b.placa }}</span></td>
                  <td data-etiqueta="Marca y modelo">{{ b.marca }} {{ b.modelo }} <span class="texto-3">({{ b.anio }})</span></td>
                  <td data-etiqueta="Servicio"><span class="insignia insignia--primaria">{{ b.tipoServicio }}</span></td>
                  <td data-etiqueta="Asientos" class="num">{{ b.totalAsientos }}</td>
                  <td data-etiqueta="Estado"><app-estado [activo]="b.activo" si="Activo" no="De baja" /></td>
                  <td class="acciones">
                    <a class="btn btn--icono" [routerLink]="[b.idBus, 'plano']" aria-label="Plano de asientos" title="Plano de asientos"><app-icono nombre="asiento" /></a>
                    <a class="btn btn--icono" [routerLink]="[b.idBus, 'editar']" aria-label="Editar" title="Editar"><app-icono nombre="editar" /></a>
                    @if (b.activo) {
                      <button type="button" class="btn btn--icono btn--peligro-texto" (click)="darDeBaja(b)" aria-label="Dar de baja" title="Dar de baja"><app-icono nombre="borrar" /></button>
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
export class BusesComponent extends PaginaListado<Bus> {
  private readonly buses = inject(BusesService);
  protected readonly listado = new Listado<Bus>(b => [b.numeroInterno, b.placa, b.marca, b.modelo, b.tipoServicio]);
  protected fuente = () => this.buses.listar();

  constructor() { super(); this.recargar(); }

  protected alternarActivos(): void {
    this.listado.condicion.set(this.listado.condicion() ? null : b => b.activo);
    this.listado.pagina.set(1);
  }

  protected darDeBaja(b: Bus): void {
    void this.confirmarYEjecutar('Dar de baja el bus', `El bus ${b.numeroInterno} (${b.placa}) dejará de ofrecerse para programar viajes nuevos. ` +
      'Los viajes ya programados no se ven afectados. Se puede reactivar editándolo.',
      'Dar de baja', () => this.buses.darDeBaja(b.idBus), `Bus ${b.numeroInterno} dado de baja.`);
  }
}

const anioActual = new Date().getFullYear();

@Component({
  selector: 'app-bus-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent, IconoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar bus' : 'Nuevo bus'">
        @if (esEdicion) { <a class="btn btn--secundario" [routerLink]="['/catalogo/buses', id, 'plano']"><app-icono nombre="asiento" /> Plano de asientos</a> }
      </app-encabezado>
      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo">
            <span>Número interno</span>
            <input formControlName="numeroInterno" maxlength="10" />
            <app-error-campo [control]="form.controls.numeroInterno" />
          </label>
          <label class="campo">
            <span>Placa</span>
            <input formControlName="placa" maxlength="10" placeholder="1234-ABC" class="mono" />
            <app-error-campo [control]="form.controls.placa" patron="Placa inválida; formato esperado 1234-ABC." />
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
            <span>Marca</span>
            <input formControlName="marca" maxlength="50" />
            <app-error-campo [control]="form.controls.marca" />
          </label>
          <label class="campo">
            <span>Modelo</span>
            <input formControlName="modelo" maxlength="80" />
            <app-error-campo [control]="form.controls.modelo" />
          </label>
          <label class="campo">
            <span>Año</span>
            <input type="number" formControlName="anio" [min]="1980" [max]="anioMax" step="1" inputmode="numeric" />
            <app-error-campo [control]="form.controls.anio" />
          </label>
        </div>
        @if (esEdicion) {
          <label class="casilla"><input type="checkbox" formControlName="activo" /> Bus activo (desmarcar = dar de baja; marcar = reactivar)</label>
        }
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/catalogo/buses">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>
    </div>`
})
export class BusFormComponent extends PaginaFormulario {
  private readonly buses = inject(BusesService);
  protected readonly tipos = signal<TipoServicio[]>([]);
  protected readonly anioMax = anioActual + 1;

  protected readonly form = inject(FormBuilder).nonNullable.group({
    numeroInterno: ['', [Validators.required, Validators.maxLength(10)]],
    placa: ['', [Validators.required, Validators.maxLength(10), Validators.pattern(/^\d{3,4}-?[A-Za-z]{3}$/)]],
    marca: ['', [Validators.required, Validators.maxLength(50)]],
    modelo: ['', [Validators.required, Validators.maxLength(80)]],
    anio: [anioActual, [Validators.required, Validators.min(1980), Validators.max(anioActual + 1)]],
    idTipoServicio: [null as number | null, Validators.required],
    activo: [true]
  });

  constructor() {
    super();
    this.cargar(forkJoin([inject(TiposServicioService).listar(), this.id ? this.buses.obtener(this.id) : of(null)]), ([tipos, b]) => {
      this.tipos.set(tipos);
      if (b) this.form.patchValue(b);
    });
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto: BusGuardar = {
      numeroInterno: v.numeroInterno.trim(), placa: v.placa.trim().toUpperCase(), marca: v.marca.trim(), modelo: v.modelo.trim(),
      anio: Number(v.anio), idTipoServicio: v.idTipoServicio!, activo: v.activo
    };
    this.enviar(this.form, () => this.id ? this.buses.actualizar(this.id, dto) : this.buses.crear(dto), b => {
      if (this.esEdicion) this.volver('/catalogo/buses', `Bus ${b.numeroInterno} guardado.`);
      else {
        this.notif.exito(`Bus ${b.numeroInterno} creado. Ahora defina su plano de asientos.`);
        void this.router.navigate(['/catalogo/buses', b.idBus, 'plano']);
      }
    });
  }
}
