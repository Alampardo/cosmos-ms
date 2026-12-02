import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { ClienteFicha, Pagina, VentaResumen } from '../../core/models/ventas';
import { ClientesService, VentasService } from '../../core/services/ventas.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { NotificacionesService } from '../../core/ui/notificaciones.service';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { PaginadorServidorComponent } from '../../shared/paginador-servidor.component';
import { PaginaFormulario, vacioANull } from '../../shared/pagina-formulario';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';
import { hoyIso } from '../venta/buscar.component';

/** Mismo formato que el comprador de una reserva (regla de Ventas). */
export const DOCUMENTO_CLIENTE = [Validators.required, Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9-]{4,20}$/)];

/** Igual que Edades.Maxima en Cosmos.Ventas. */
const EDAD_MAXIMA = 120;

/** Años cumplidos entre dos fechas yyyy-MM-dd (resta uno si todavía no llegó el cumpleaños). */
export function edadEn(nacimiento: string, hoy: string): number {
  const edad = Number(hoy.slice(0, 4)) - Number(nacimiento.slice(0, 4));
  return hoy.slice(5) < nacimiento.slice(5) ? edad - 1 : edad;
}

/**
 * Clientes (quienes compran), paginados y buscados en el backend. Al vender, Ventas ya registra o
 * actualiza al cliente por su documento; aquí se buscan, se corrigen y se registran por adelantado.
 */
@Component({
  selector: 'app-clientes',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CurrencyPipe, IconoComponent, AlertaComponent, EncabezadoComponent, PaginadorServidorComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Clientes" subtitulo="Quienes compran boletos: en ventanilla o en línea. Se registran solos al reservar.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo cliente</a>
      </app-encabezado>
      <section class="tarjeta">
        <form class="barra filtros" [formGroup]="form" (ngSubmit)="cargar(1)">
          <label class="campo"><span>Buscar</span>
            <input type="search" formControlName="q" placeholder="CI o NIT, nombre, teléfono o correo" /></label>
          <button class="btn btn--secundario"><app-icono nombre="buscar" [tamano]="16" /> Buscar</button>
        </form>
        <app-alerta [mensaje]="error()" />
        @if (pagina(); as p) {
          @if (p.total === 0) { <p class="vacio">No hay clientes que coincidan.</p> }
          @else {
            <table class="tabla" [class.cargando-suave]="cargando()">
              <thead><tr><th>Cliente</th><th>Contacto</th><th class="num">Compras</th><th>Última compra</th><th></th></tr></thead>
              <tbody>
                @for (c of p.items; track c.idCliente) {
                  <tr>
                    <td data-etiqueta="Cliente">
                      <div class="persona">
                        <span class="avatar" aria-hidden="true">{{ iniciales(c) }}</span>
                        <div class="pila">
                          <strong>{{ c.nombres }} {{ c.apellidos }}</strong>
                          <small class="texto-3">CI/NIT <span class="mono">{{ c.documento }}</span>@if (c.edad !== null) { · {{ c.edad }} años }</small>
                        </div>
                      </div>
                    </td>
                    <td data-etiqueta="Contacto">
                      @if (c.telefono || c.email) {
                        <div class="pila">
                          @if (c.telefono) { <span>{{ c.telefono }}</span> }
                          @if (c.email) { <small class="texto-3">{{ c.email }}</small> }
                        </div>
                      } @else { <span class="texto-3">Sin datos</span> }
                    </td>
                    <td data-etiqueta="Compras" class="num">
                      <div class="pila pila--derecha">
                        <strong>{{ c.totalComprado | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong>
                        <small class="texto-3">{{ c.compras }} {{ c.compras === 1 ? 'compra' : 'compras' }}</small>
                      </div>
                    </td>
                    <td data-etiqueta="Última compra">{{ c.ultimaCompra ? (c.ultimaCompra | date: 'dd/MM/yyyy') : '—' }}</td>
                    <td class="acciones">
                      <a class="btn btn--icono" [routerLink]="[c.idCliente, 'editar']" aria-label="Ver y editar" title="Ver y editar"><app-icono nombre="editar" /></a>
                      <button type="button" class="btn btn--icono btn--peligro-texto" (click)="eliminar(c)" [disabled]="!c.puedeEliminar"
                              [attr.aria-label]="'Eliminar a ' + c.nombres" [title]="c.puedeEliminar ? 'Eliminar' : 'Tiene compras o reservas: no se elimina'"><app-icono nombre="borrar" /></button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }
          <app-paginador-servidor [pagina]="p.pagina" [tamano]="p.tamano" [total]="p.total" [paginas]="p.paginas" [cargando]="cargando()"
            (cambio)="cargar($event)" (cambioTamano)="tamano = $event; cargar(1)" />
        } @else if (cargando()) { <p class="cargando">Cargando…</p> }
      </section>
    </div>`,
  styles: `
    .filtros { display: grid; grid-template-columns: minmax(0, 1fr) auto; align-items: end; }
    .cargando-suave { opacity: .55; }
    .persona { display: flex; align-items: center; gap: .7rem; }
    .avatar { flex: none; width: 2.3rem; height: 2.3rem; border-radius: 50%; display: grid; place-items: center;
      background: var(--c-primario-suave); color: var(--c-primario); font-weight: 700; font-size: .85rem; }
    .pila { display: grid; gap: .1rem; min-width: 0; small { font-size: .8rem; overflow-wrap: anywhere; } }
    .pila--derecha { justify-items: end; }
    @media (max-width: 760px) { .avatar { display: none; } .pila--derecha { justify-items: start; } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ClientesComponent {
  private readonly clientes = inject(ClientesService);
  private readonly confirmacion = inject(ConfirmacionService);
  private readonly notif = inject(NotificacionesService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly pagina = signal<Pagina<ClienteFicha> | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected tamano = 10;
  protected readonly form = inject(FormBuilder).nonNullable.group({ q: [''] });

  constructor() { this.cargar(1); }

  /** "Angel Antonio Ortiz Yovio" → "AO" (primer nombre y primer apellido). */
  protected iniciales = (c: ClienteFicha): string => `${c.nombres.trim()[0] ?? ''}${c.apellidos.trim()[0] ?? ''}`.toUpperCase();

  protected cargar(n: number): void {
    this.cargando.set(true);
    this.clientes.listar({ q: this.form.controls.q.value.trim() || null, pagina: n, tamano: this.tamano })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false)))
      .subscribe({ next: p => { this.pagina.set(p); this.error.set(null); }, error: e => this.error.set(mensajeDeError(e)) });
  }

  protected async eliminar(c: ClienteFicha): Promise<void> {
    if (!(await this.confirmacion.preguntar('Eliminar cliente', `¿Eliminar a ${c.nombres} ${c.apellidos} (${c.documento})?`, 'Eliminar'))) return;
    this.clientes.eliminar(c.idCliente).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.notif.exito(`${c.nombres} ${c.apellidos} eliminado.`);
        const p = this.pagina();
        // Si era el último de la página, vuelve a la anterior.
        this.cargar(p && p.items.length === 1 && p.pagina > 1 ? p.pagina - 1 : p?.pagina ?? 1);
      },
      error: e => this.notif.error(e)
    });
  }
}

/** Alta y ficha del cliente: datos de contacto, resumen y sus compras (cada una enlaza a su detalle). */
@Component({
  selector: 'app-cliente-form',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CurrencyPipe, ErrorCampoComponent, AlertaComponent, EncabezadoComponent, PaginadorServidorComponent],
  template: `
    <div class="pagina ficha">
      <app-encabezado [titulo]="esEdicion ? 'Cliente' : 'Nuevo cliente'"
                      [subtitulo]="esEdicion ? 'Datos de contacto y compras.' : 'Registre al cliente antes de su primera compra.'" />

      @if (ficha(); as f) {
        <section class="resumen">
          <div class="tarjeta tarjeta__cuerpo dato"><small>Edad</small><strong>{{ f.edad !== null ? f.edad + ' años' : '—' }}</strong></div>
          <div class="tarjeta tarjeta__cuerpo dato"><small>Compras</small><strong>{{ f.compras }}</strong></div>
          <div class="tarjeta tarjeta__cuerpo dato"><small>Total comprado</small><strong>{{ f.totalComprado | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong></div>
          <div class="tarjeta tarjeta__cuerpo dato"><small>Última compra</small><strong>{{ f.ultimaCompra ? (f.ultimaCompra | date: 'dd/MM/yyyy') : '—' }}</strong></div>
          <div class="tarjeta tarjeta__cuerpo dato"><small>Registrado</small><strong>{{ f.fechaRegistro | date: 'dd/MM/yyyy' }}</strong></div>
        </section>
      }

      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo"><span>CI o NIT</span><input formControlName="documento" maxlength="20" autocomplete="off" class="mono" />
            <app-error-campo [control]="form.controls.documento" patron="Entre 4 y 20 letras, números o guiones." /></label>
          <label class="campo"><span>Nombres</span><input formControlName="nombres" maxlength="100" /><app-error-campo [control]="form.controls.nombres" /></label>
          <label class="campo"><span>Apellidos</span><input formControlName="apellidos" maxlength="100" /><app-error-campo [control]="form.controls.apellidos" /></label>
          <label class="campo"><span>Teléfono <span class="opcional">(opcional)</span></span><input type="tel" formControlName="telefono" maxlength="20" /><app-error-campo [control]="form.controls.telefono" /></label>
          <label class="campo"><span>Correo <span class="opcional">(opcional)</span></span><input type="email" formControlName="email" maxlength="150" /><app-error-campo [control]="form.controls.email" /></label>
          <label class="campo"><span>Fecha de nacimiento <span class="opcional">(opcional)</span></span>
            <input type="date" formControlName="fechaNacimiento" [max]="hoy" [min]="minimo" />
            @if (edadEscrita(); as e) {
              @if (e.error) { <small class="campo__error">{{ e.error }}</small> }
              @else { <small class="campo__ayuda">{{ e.edad }} {{ e.edad === 1 ? 'año' : 'años' }}</small> }
            }
          </label>
        </div>
        @if (esEdicion) { <p class="texto-3 nota">Si se corrige el CI o NIT, sus compras siguen asociadas al cliente.</p> }
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/clientes">{{ esEdicion ? 'Volver' : 'Cancelar' }}</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>

      @if (esEdicion) {
        <section class="tarjeta">
          <div class="barra"><h2>Compras</h2></div>
          <app-alerta [mensaje]="errorCompras()" />
          @if (compras(); as p) {
            @if (p.total === 0) { <p class="vacio">Todavía no compró boletos.</p> }
            @else {
              <table class="tabla">
                <thead><tr><th>Venta</th><th>Fecha</th><th>Viaje</th><th class="num">Boletos</th><th class="num">Total</th><th>Estado</th><th></th></tr></thead>
                <tbody>
                  @for (v of p.items; track v.idVenta) {
                    <tr>
                      <td data-etiqueta="Venta"><strong>#{{ v.idVenta }}</strong></td>
                      <td data-etiqueta="Fecha">{{ v.fecha | date: 'dd/MM/yyyy HH:mm' }}</td>
                      <td data-etiqueta="Viaje">{{ v.origen }} → {{ v.destino }} <span class="texto-3">{{ v.fechaHoraSalida | date: 'dd/MM HH:mm' }}</span></td>
                      <td data-etiqueta="Boletos" class="num">{{ v.boletosVigentes }}/{{ v.boletos }}</td>
                      <td data-etiqueta="Total" class="num">{{ v.total | currency: 'BOB' : 'Bs ' : '1.2-2' }}</td>
                      <td data-etiqueta="Estado"><span class="insignia" [class.insignia--ok]="v.estado === 'CONFIRMADA'" [class.insignia--peligro]="v.estado === 'ANULADA'">{{ v.estado }}</span></td>
                      <td class="acciones"><a class="btn btn--secundario btn--sm" [routerLink]="['/consultas/ventas', v.idVenta]">Detalle</a></td>
                    </tr>
                  }
                </tbody>
              </table>
            }
            <app-paginador-servidor [pagina]="p.pagina" [tamano]="p.tamano" [total]="p.total" [paginas]="p.paginas" [cargando]="cargandoCompras()"
              (cambio)="cargarCompras($event)" (cambioTamano)="tamanoCompras = $event; cargarCompras(1)" />
          }
        </section>
      }
    </div>`,
  styles: `
    .ficha { max-width: 1000px; }
    .resumen { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: .8rem; }
    .dato { display: grid; gap: .2rem; small { color: var(--c-texto-3); } strong { font-size: 1.25rem; color: var(--c-primario); } }
    .nota { margin: 0; }
    h2 { margin: 0; font-size: 1.05rem; }`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class ClienteFormComponent extends PaginaFormulario {
  private readonly clientes = inject(ClientesService);
  private readonly ventas = inject(VentasService);
  private readonly destroy = inject(DestroyRef);

  protected readonly ficha = signal<ClienteFicha | null>(null);
  protected readonly compras = signal<Pagina<VentaResumen> | null>(null);
  protected readonly cargandoCompras = signal(false);
  protected readonly errorCompras = signal<string | null>(null);
  protected tamanoCompras = 10;

  protected readonly form = inject(FormBuilder).nonNullable.group({
    documento: ['', DOCUMENTO_CLIENTE],
    nombres: ['', [Validators.required, Validators.maxLength(100)]],
    apellidos: ['', [Validators.required, Validators.maxLength(100)]],
    telefono: ['', Validators.maxLength(20)],
    email: ['', [Validators.email, Validators.maxLength(150)]],
    fechaNacimiento: ['']
  });

  /** Límites de la fecha de nacimiento: no futura y no más de EDAD_MAXIMA años (igual que Ventas). */
  protected readonly hoy = hoyIso();
  protected readonly minimo = `${Number(this.hoy.slice(0, 4)) - EDAD_MAXIMA}${this.hoy.slice(4)}`;
  private readonly fechaEscrita = toSignal(this.form.controls.fechaNacimiento.valueChanges, { initialValue: '' });
  /** Edad de la fecha escrita, para verla antes de guardar. */
  protected readonly edadEscrita = computed(() => {
    const f = this.fechaEscrita();
    if (!f) return null;
    if (f > this.hoy) return { edad: 0, error: 'La fecha no puede ser futura.' };
    const edad = edadEn(f, this.hoy);
    return edad > EDAD_MAXIMA ? { edad, error: `Da más de ${EDAD_MAXIMA} años: revísela.` } : { edad, error: null };
  });

  constructor() {
    super();
    if (this.id) {
      this.cargar(this.clientes.obtener(this.id), c => {
        this.ficha.set(c);
        this.form.patchValue({ ...c, telefono: c.telefono ?? '', email: c.email ?? '', fechaNacimiento: c.fechaNacimiento ?? '' });
      });
      this.cargarCompras(1);
    }
  }

  protected cargarCompras(n: number): void {
    this.cargandoCompras.set(true);
    this.ventas.listar({ idCliente: this.id, pagina: n, tamano: this.tamanoCompras })
      .pipe(takeUntilDestroyed(this.destroy), finalize(() => this.cargandoCompras.set(false)))
      .subscribe({ next: p => { this.compras.set(p); this.errorCompras.set(null); }, error: e => this.errorCompras.set(mensajeDeError(e)) });
  }

  protected guardar(): void {
    const v = this.form.getRawValue();
    const dto = { documento: v.documento.trim(), nombres: v.nombres.trim(), apellidos: v.apellidos.trim(),
                  telefono: vacioANull(v.telefono), email: vacioANull(v.email), fechaNacimiento: v.fechaNacimiento || null };
    if (this.edadEscrita()?.error) { this.error.set('Revise la fecha de nacimiento.'); return; }
    this.enviar(this.form, () => this.id ? this.clientes.actualizar(this.id, dto) : this.clientes.crear(dto),
      c => this.volver('/clientes', `Cliente ${c.nombres} ${c.apellidos} guardado.`));
  }
}
