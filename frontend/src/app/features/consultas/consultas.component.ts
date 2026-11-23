import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { BoletoHistorial, EstadoBoleto, EstadoVenta, Pagina, VentaResumen } from '../../core/models/ventas';
import { BoletosService, VentasService } from '../../core/services/ventas.services';
import { PaginadorServidorComponent } from '../../shared/paginador-servidor.component';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

/** Historial de boletos del usuario (sus compras), paginado en el backend. */
@Component({
  selector: 'app-mis-boletos',
  imports: [RouterLink, DatePipe, CurrencyPipe, AlertaComponent, EncabezadoComponent, PaginadorServidorComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Mis boletos" subtitulo="Los boletos de sus compras, del viaje más reciente al más antiguo." />
      <section class="tarjeta">
        <div class="barra">
          <div class="opciones" role="radiogroup" aria-label="Filtro">
            @for (f of filtros; track f.id) {
              <label class="opcion-chip"><input type="radio" name="filtro" [checked]="filtro() === f.id" (change)="filtrar(f.id)" />{{ f.texto }}</label>
            }
          </div>
        </div>
        <app-alerta [mensaje]="error()" />
        @if (pagina(); as p) {
          @if (p.total === 0) { <p class="vacio">No hay boletos. <a routerLink="/comprar">Comprar pasajes</a></p> }
          @else {
            <table class="tabla" [class.cargando-suave]="cargando()">
              <thead><tr><th>Código</th><th>Viaje</th><th>Salida</th><th class="num">Asiento</th><th>Pasajero</th><th class="num">Precio</th><th>Estado</th><th></th></tr></thead>
              <tbody>
                @for (b of p.items; track b.idBoleto) {
                  <tr>
                    <td data-etiqueta="Código"><strong class="mono">{{ b.codigo }}</strong></td>
                    <td data-etiqueta="Viaje">{{ b.origen }} → {{ b.destino }} <span class="texto-3">{{ b.tipoServicio }}</span></td>
                    <td data-etiqueta="Salida">{{ b.fechaHoraSalida | date: 'dd/MM/yyyy HH:mm' }}</td>
                    <td data-etiqueta="Asiento" class="num"><strong>{{ b.numeroAsiento }}</strong></td>
                    <td data-etiqueta="Pasajero">{{ b.pasajero.nombres }} {{ b.pasajero.apellidos }}</td>
                    <td data-etiqueta="Precio" class="num">{{ b.precio | currency: 'BOB' : 'Bs ' : '1.2-2' }}</td>
                    <td data-etiqueta="Estado"><span class="insignia" [class.insignia--ok]="b.estado === 'VIGENTE'" [class.insignia--peligro]="b.estado === 'ANULADO'">{{ b.estado }}</span></td>
                    <td class="acciones"><a class="btn btn--secundario btn--sm" [routerLink]="['/consultas/ventas', b.idVenta]">Ver boleto</a></td>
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
  styles: `.cargando-suave { opacity: .55; }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class MisBoletosComponent {
  private readonly boletos = inject(BoletosService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly filtros = [
    { id: 'proximos', texto: 'Próximos viajes' }, { id: 'todos', texto: 'Todos' }, { id: 'anulados', texto: 'Anulados' }
  ] as const;
  protected readonly filtro = signal<'proximos' | 'todos' | 'anulados'>('todos');
  protected readonly pagina = signal<Pagina<BoletoHistorial> | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected tamano = 10;

  constructor() { this.cargar(1); }

  protected filtrar(f: 'proximos' | 'todos' | 'anulados'): void { this.filtro.set(f); this.cargar(1); }

  protected cargar(n: number): void {
    const f = this.filtro();
    const estado: EstadoBoleto | null = f === 'anulados' ? 'ANULADO' : f === 'proximos' ? 'VIGENTE' : null;
    this.cargando.set(true);
    this.boletos.historial({ estado, proximos: f === 'proximos', pagina: n, tamano: this.tamano })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false)))
      .subscribe({ next: p => { this.pagina.set(p); this.error.set(null); }, error: e => this.error.set(mensajeDeError(e)) });
  }
}

/** Ventas (VENTAS_VER: todas; si no, las propias), paginadas en el backend con filtros. */
@Component({
  selector: 'app-ventas',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CurrencyPipe, AlertaComponent, EncabezadoComponent, PaginadorServidorComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Ventas" subtitulo="Búsqueda por cliente (documento o nombre) o por código de boleto." />
      <section class="tarjeta">
        <form class="barra filtros" [formGroup]="form" (ngSubmit)="cargar(1)">
          <label class="campo"><span>Cliente o código</span><input type="search" formControlName="q" placeholder="CI, nombre o CSM-…" /></label>
          <label class="campo"><span>Desde</span><input type="date" formControlName="desde" /></label>
          <label class="campo"><span>Hasta</span><input type="date" formControlName="hasta" /></label>
          <label class="campo"><span>Estado</span>
            <select formControlName="estado"><option [ngValue]="null">Todos</option><option ngValue="CONFIRMADA">Confirmada</option><option ngValue="ANULADA">Anulada</option></select></label>
          <button class="btn btn--secundario">Buscar</button>
        </form>
        <app-alerta [mensaje]="error()" />
        @if (pagina(); as p) {
          @if (p.total === 0) { <p class="vacio">No hay ventas con esos filtros.</p> }
          @else {
            <table class="tabla" [class.cargando-suave]="cargando()">
              <thead><tr><th>Venta</th><th>Fecha</th><th>Cliente</th><th>Viaje</th><th class="num">Boletos</th><th class="num">Total</th><th>Cobro</th><th>Estado</th><th></th></tr></thead>
              <tbody>
                @for (v of p.items; track v.idVenta) {
                  <tr>
                    <td data-etiqueta="Venta"><strong>#{{ v.idVenta }}</strong></td>
                    <td data-etiqueta="Fecha">{{ v.fecha | date: 'dd/MM/yyyy HH:mm' }}</td>
                    <td data-etiqueta="Cliente">{{ v.clienteNombre }} <span class="texto-3">{{ v.clienteDocumento }}</span></td>
                    <td data-etiqueta="Viaje">{{ v.origen }} → {{ v.destino }} <span class="texto-3">{{ v.fechaHoraSalida | date: 'dd/MM HH:mm' }}</span></td>
                    <td data-etiqueta="Boletos" class="num">{{ v.boletosVigentes }}/{{ v.boletos }}</td>
                    <td data-etiqueta="Total" class="num">{{ v.total | currency: 'BOB' : 'Bs ' : '1.2-2' }}</td>
                    <td data-etiqueta="Cobro"><span class="insignia">{{ v.origenConfirmacion === 'PAGOS' ? 'QR' : 'Efectivo' }}</span></td>
                    <td data-etiqueta="Estado"><span class="insignia" [class.insignia--ok]="v.estado === 'CONFIRMADA'" [class.insignia--peligro]="v.estado === 'ANULADA'">{{ v.estado }}</span></td>
                    <td class="acciones"><a class="btn btn--secundario btn--sm" [routerLink]="[v.idVenta]">Detalle</a></td>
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
    .filtros { display: grid; grid-template-columns: 2fr 1fr 1fr 1fr auto; align-items: end; }
    .cargando-suave { opacity: .55; }
    @media (max-width: 860px) { .filtros { grid-template-columns: 1fr 1fr; .campo:first-child { grid-column: 1 / -1; } } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class VentasComponent {
  private readonly ventas = inject(VentasService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly pagina = signal<Pagina<VentaResumen> | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected tamano = 10;
  protected readonly form = inject(FormBuilder).group({
    q: [''], desde: [null as string | null], hasta: [null as string | null], estado: [null as EstadoVenta | null]
  });

  constructor() { this.cargar(1); }

  protected cargar(n: number): void {
    const f = this.form.getRawValue();
    this.cargando.set(true);
    this.ventas.listar({ q: f.q?.trim() || null, desde: f.desde || null, hasta: f.hasta || null, estado: f.estado, pagina: n, tamano: this.tamano })
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false)))
      .subscribe({ next: p => { this.pagina.set(p); this.error.set(null); }, error: e => this.error.set(mensajeDeError(e)) });
  }
}
