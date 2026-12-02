import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { finalize, map, Observable } from 'rxjs';
import { mensajeDeError } from '../../core/http/api';
import { Agrupacion } from '../../core/models/reportes';
import { ReportesService } from '../../core/services/reportes.services';
import { IconoComponent } from '../../shared/icono.component';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

type TipoReporte = 'ventas' | 'ocupacion' | 'ingresos' | 'anulados';
type TipoColumna = 'texto' | 'entero' | 'moneda' | 'porcentaje';

/** Una columna sirve a la vez para la tabla y para el CSV: lo que se ve es lo que se exporta. */
interface Columna<T> { titulo: string; tipo: TipoColumna; valor: (fila: T) => string | number; }

interface Resultado {
  reporte: TipoReporte;
  titulo: string;
  desde: string;
  hasta: string;
  columnas: Columna<any>[];
  filas: any[];
  totales: any;
  nota: string | null;
}

const enteros = new Intl.NumberFormat('es-BO', { maximumFractionDigits: 0 });
const decimales = new Intl.NumberFormat('es-BO', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const unDecimal = new Intl.NumberFormat('es-BO', { minimumFractionDigits: 1, maximumFractionDigits: 1 });

function hoy(): string { return fechaIso(new Date()); }
function inicioDeMes(): string { const d = new Date(); return fechaIso(new Date(d.getFullYear(), d.getMonth(), 1)); }
function fechaIso(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}
const dma = (iso: string) => iso.split('-').reverse().join('/');
const fechaHora = new Intl.DateTimeFormat('es-BO', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
const fh = (iso: string) => iso ? fechaHora.format(new Date(iso)) : '';

/**
 * Reportes (REPORTES_VER) sobre el modelo de lectura de Cosmos.Reportes: ventas por sucursal y vendedor,
 * ocupación por ruta, ingresos por período y boletos anulados y reprogramados. Filtros por rango de fechas, tabla con fila de totales y
 * exportación a CSV (Excel en español: separador ";" y coma decimal).
 */
@Component({
  selector: 'app-reportes',
  imports: [ReactiveFormsModule, AlertaComponent, EncabezadoComponent, IconoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Reportes" subtitulo="Calculados con los eventos de Ventas y Pagos. Una venta recién hecha aparece en pocos segundos.">
        <button type="button" class="btn btn--secundario" (click)="exportar()" [disabled]="!resultado()?.filas?.length">
          <app-icono nombre="descargar" /> Exportar CSV</button>
      </app-encabezado>

      <section class="tarjeta">
        <div class="barra">
          <div class="opciones" role="radiogroup" aria-label="Reporte">
            @for (r of reportes; track r.id) {
              <label class="opcion-chip"><input type="radio" name="reporte" [checked]="reporte() === r.id" (change)="elegir(r.id)" />{{ r.texto }}</label>
            }
          </div>
        </div>

        <form class="barra filtros" [formGroup]="form" (ngSubmit)="consultar()">
          <label class="campo"><span>Desde</span><input type="date" formControlName="desde" required /></label>
          <label class="campo"><span>Hasta</span><input type="date" formControlName="hasta" required /></label>
          @if (reporte() === 'ventas') {
            <label class="campo"><span>Sucursal <span class="opcional">(opcional)</span></span>
              <input formControlName="sucursal" placeholder="Todas" list="sucursales-reporte" maxlength="80" />
              <datalist id="sucursales-reporte">@for (s of sucursales(); track s) { <option [value]="s"></option> }</datalist></label>
          }
          @if (reporte() === 'ingresos') {
            <label class="campo"><span>Agrupar por</span>
              <select formControlName="agrupacion"><option value="dia">Día</option><option value="semana">Semana</option><option value="mes">Mes</option></select></label>
          }
          <button class="btn" [disabled]="cargando()">{{ cargando() ? 'Consultando…' : 'Consultar' }}</button>
        </form>

        <app-alerta [mensaje]="error()" />
        @if (resultado(); as r) {
          <p class="rango texto-2">{{ r.titulo }} · del {{ dma(r.desde) }} al {{ dma(r.hasta) }}</p>
          @if (r.nota) { <app-alerta tipo="info" [mensaje]="r.nota" /> }
          @if (r.filas.length === 0) { <p class="vacio">No hay datos en ese rango.</p> }
          @else {
            <div class="desplazable">
              <table class="tabla" [class.cargando-suave]="cargando()">
                <thead><tr>@for (c of r.columnas; track c.titulo) { <th [class.num]="c.tipo !== 'texto'">{{ c.titulo }}</th> }</tr></thead>
                <tbody>
                  @for (f of r.filas; track $index) {
                    <tr>@for (c of r.columnas; track c.titulo) {
                      <td [attr.data-etiqueta]="c.titulo" [class.num]="c.tipo !== 'texto'">{{ mostrar(c, f) }}</td>
                    }</tr>
                  }
                </tbody>
                <tfoot>
                  <tr>@for (c of r.columnas; track c.titulo; let i = $index) {
                    <td [attr.data-etiqueta]="c.titulo" [class.num]="c.tipo !== 'texto'">{{ i === 0 ? 'Total' : c.tipo === 'texto' ? '' : mostrar(c, r.totales) }}</td>
                  }</tr>
                </tfoot>
              </table>
            </div>
          }
        } @else if (cargando()) { <p class="cargando">Consultando…</p> }
      </section>
    </div>`,
  styles: `
    .pagina { grid-template-columns: minmax(0, 1fr); } /* la tabla ancha se desplaza dentro de la tarjeta, no la estira */
    .filtros { display: grid; grid-template-columns: repeat(3, minmax(0, 12rem)) auto; align-items: end; justify-content: start; }
    .rango { padding: .75rem 1.25rem 0; margin: 0; font-size: .9rem; }
    .desplazable { overflow-x: auto; }
    .cargando-suave { opacity: .55; }
    tfoot td { font-weight: 700; background: var(--c-superficie-2); border-top: 2px solid var(--c-borde-fuerte); }
    @media (max-width: 760px) {
      .filtros { grid-template-columns: 1fr 1fr; .btn { grid-column: 1 / -1; } }
      tfoot, tfoot tr, tfoot td { display: block; width: 100%; }
      tfoot tr { padding: .75rem 1rem; }
      tfoot td { border: 0; padding: .2rem 0; display: flex; gap: 1rem; justify-content: space-between; text-align: right; }
      tfoot td::before { content: attr(data-etiqueta); color: var(--c-texto-3); font-size: .82rem; font-weight: 400; text-align: left; }
      tfoot td:first-child { font-size: 1rem; &::before { content: none; } }
      tfoot td:empty { display: none; }
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ReportesComponent {
  private readonly api = inject(ReportesService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly dma = dma;
  protected readonly reportes = [
    { id: 'ventas', texto: 'Ventas por sucursal y vendedor' },
    { id: 'ocupacion', texto: 'Ocupación por ruta' },
    { id: 'ingresos', texto: 'Ingresos por período' },
    { id: 'anulados', texto: 'Anulados y reprogramados' }
  ] as const;
  protected readonly reporte = signal<TipoReporte>('ventas');
  protected readonly resultado = signal<Resultado | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Sucursales vistas en el último reporte de ventas sin filtro (sugerencias del filtro). */
  protected readonly sucursales = signal<string[]>([]);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    desde: [inicioDeMes()], hasta: [hoy()], sucursal: [''], agrupacion: ['dia' as Agrupacion]
  });

  constructor() { this.consultar(); }

  protected elegir(r: TipoReporte): void {
    this.reporte.set(r);
    this.resultado.set(null);
    this.consultar();
  }

  protected consultar(): void {
    const { desde, hasta, sucursal, agrupacion } = this.form.getRawValue();
    if (!desde || !hasta) { this.error.set('Indique el rango de fechas (desde y hasta).'); return; }
    if (desde > hasta) { this.error.set('La fecha "desde" no puede ser posterior a "hasta".'); return; }
    this.cargando.set(true);
    this.peticion(this.reporte(), desde, hasta, sucursal.trim() || null, agrupacion)
      .pipe(takeUntilDestroyed(this.destroyRef), finalize(() => this.cargando.set(false)))
      .subscribe({ next: r => { this.resultado.set(r); this.error.set(null); }, error: e => this.error.set(mensajeDeError(e)) });
  }

  private peticion(reporte: TipoReporte, desde: string, hasta: string, sucursal: string | null, agrupacion: Agrupacion): Observable<Resultado> {
    switch (reporte) {
      case 'ventas':
        return this.api.ventasPorVendedor({ desde, hasta, sucursal }).pipe(map(r => {
          if (!sucursal) this.sucursales.set([...new Set(r.filas.map(f => f.sucursal))].sort());
          return {
            reporte, titulo: 'Ventas por sucursal y vendedor' + (sucursal ? ` (${sucursal})` : ''), desde, hasta,
            filas: r.filas, totales: r.totales, nota: null,
            columnas: [
              { titulo: 'Sucursal', tipo: 'texto', valor: f => f.sucursal },
              { titulo: 'Vendedor', tipo: 'texto', valor: f => f.vendedor },
              { titulo: 'Canal', tipo: 'texto', valor: f => f.canal === 'EN_LINEA' ? 'En línea' : f.canal === 'VENTANILLA' ? 'Ventanilla' : f.canal },
              { titulo: 'Ventas', tipo: 'entero', valor: f => f.ventas },
              { titulo: 'Boletos', tipo: 'entero', valor: f => f.boletosEmitidos },
              { titulo: 'Vendido (Bs)', tipo: 'moneda', valor: f => f.montoEmitido },
              { titulo: 'Anulados', tipo: 'entero', valor: f => f.boletosAnulados },
              { titulo: 'Anulado (Bs)', tipo: 'moneda', valor: f => f.montoAnulado },
              { titulo: 'Neto (Bs)', tipo: 'moneda', valor: f => f.montoNeto }
            ] as Columna<typeof r.totales>[]
          };
        }));
      case 'ocupacion':
        return this.api.ocupacionPorRuta({ desde, hasta }).pipe(map(r => ({
          reporte, titulo: 'Ocupación por ruta (por fecha de salida)', desde, hasta, filas: r.filas, totales: r.totales,
          nota: r.viajesSinCapacidad
            ? `${r.viajesSinCapacidad} viaje(s) con ventas no entran en el cálculo: se programaron antes de que Reportes registrara su capacidad.` : null,
          columnas: [
            { titulo: 'Ruta', tipo: 'texto', valor: f => f.ruta },
            { titulo: 'Viajes', tipo: 'entero', valor: f => f.viajes },
            { titulo: 'Asientos ofrecidos', tipo: 'entero', valor: f => f.asientosOfrecidos },
            { titulo: 'Asientos vendidos', tipo: 'entero', valor: f => f.asientosVendidos },
            { titulo: 'Ocupación (%)', tipo: 'porcentaje', valor: f => f.ocupacionPorcentaje },
            { titulo: 'Ingresos (Bs)', tipo: 'moneda', valor: f => f.ingresos }
          ] as Columna<typeof r.totales>[]
        })));
      case 'ingresos':
        return this.api.ingresos({ desde, hasta, agrupacion }).pipe(map(r => ({
          reporte, titulo: `Ingresos por ${agrupacion === 'dia' ? 'día' : agrupacion}`, desde, hasta, filas: r.filas, totales: r.totales,
          nota: 'Lo anulado se descuenta en la fecha de la anulación. "Pagos acreditados" es lo que confirmó la pasarela en el período.',
          columnas: [
            { titulo: 'Período', tipo: 'texto', valor: f => f.periodo },
            { titulo: 'Boletos', tipo: 'entero', valor: f => f.boletosEmitidos },
            { titulo: 'Ventanilla (Bs)', tipo: 'moneda', valor: f => f.ventanilla },
            { titulo: 'En línea (Bs)', tipo: 'moneda', valor: f => f.enLinea },
            { titulo: 'Vendido (Bs)', tipo: 'moneda', valor: f => f.montoEmitido },
            { titulo: 'Anulados', tipo: 'entero', valor: f => f.boletosAnulados },
            { titulo: 'Anulado (Bs)', tipo: 'moneda', valor: f => f.montoAnulado },
            { titulo: 'Neto (Bs)', tipo: 'moneda', valor: f => f.montoNeto },
            { titulo: 'Pagos acreditados (Bs)', tipo: 'moneda', valor: f => f.pagosAcreditados }
          ] as Columna<typeof r.totales>[]
        })));
      case 'anulados':
        return this.api.anuladosReprogramados({ desde, hasta }).pipe(map(r => {
          // "Anulado (Bs)" solo suma los anulados: un reprogramado no devuelve dinero (el boleto nuevo conserva la venta).
          const filas = r.filas.map(f => ({ ...f, anulado: f.tipo === 'ANULADO' ? f.precio : 0 }));
          return {
            reporte, titulo: 'Boletos anulados y reprogramados (por fecha de la operación)', desde, hasta, filas,
            totales: { numeroAsiento: '', precio: filas.reduce((s, f) => s + f.precio, 0), anulado: r.montoAnulado },
            nota: `${r.anulados} anulado(s) por Bs ${decimales.format(r.montoAnulado)} y ${r.reprogramados} reprogramado(s). ` +
                  'Un boleto reprogramado no descuenta dinero: el boleto nuevo conserva la venta y su precio.',
            columnas: [
              { titulo: 'Fecha', tipo: 'texto', valor: f => fh(f.fecha) },
              { titulo: 'Tipo', tipo: 'texto', valor: f => f.tipo === 'ANULADO' ? 'Anulado' : 'Reprogramado' },
              { titulo: 'Código', tipo: 'texto', valor: f => f.codigo },
              { titulo: 'Ruta', tipo: 'texto', valor: f => f.ruta },
              { titulo: 'Salida', tipo: 'texto', valor: f => fh(f.fechaHoraSalida) },
              { titulo: 'Asiento', tipo: 'entero', valor: f => f.numeroAsiento },
              { titulo: 'Cliente', tipo: 'texto', valor: f => f.cliente },
              { titulo: 'Vendedor', tipo: 'texto', valor: f => f.vendedor },
              { titulo: 'Precio (Bs)', tipo: 'moneda', valor: f => f.precio },
              { titulo: 'Anulado (Bs)', tipo: 'moneda', valor: f => f.anulado },
              { titulo: 'Motivo', tipo: 'texto', valor: f => f.motivo ?? '' },
              { titulo: 'Responsable', tipo: 'texto', valor: f => f.responsable ?? '—' },
              { titulo: 'Reprogramado a', tipo: 'texto', valor: f => f.reprogramadoA ?? '' }
            ] as Columna<any>[]
          };
        }));
    }
  }

  protected mostrar(c: Columna<any>, fila: unknown): string {
    const v = c.valor(fila);
    if (typeof v !== 'number') return v ?? '';
    return c.tipo === 'moneda' ? decimales.format(v) : c.tipo === 'porcentaje' ? unDecimal.format(v) + ' %' : enteros.format(v);
  }

  /** CSV para Excel en español (Bolivia): BOM UTF-8, ";" como separador, coma decimal y sin separador de miles. */
  protected exportar(): void {
    const r = this.resultado();
    if (!r?.filas.length) return;
    const celda = (c: Columna<any>, fila: unknown, total = false): string => {
      if (total && c.tipo === 'texto') return '';
      const v = c.valor(fila);
      const texto = typeof v === 'number' ? (c.tipo === 'entero' ? String(v) : v.toFixed(c.tipo === 'porcentaje' ? 1 : 2).replace('.', ',')) : String(v ?? '');
      return /[";\n\r]/.test(texto) ? `"${texto.replace(/"/g, '""')}"` : texto;
    };
    const lineas = [
      [`${r.titulo} - del ${dma(r.desde)} al ${dma(r.hasta)}`],
      r.columnas.map(c => c.titulo),
      ...r.filas.map(f => r.columnas.map(c => celda(c, f))),
      r.columnas.map((c, i) => i === 0 ? 'Total' : celda(c, r.totales, true))
    ].map(l => l.join(';'));
    const blob = new Blob(['﻿' + lineas.join('\r\n')], { type: 'text/csv;charset=utf-8' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `reporte-${r.reporte}-${r.desde}_${r.hasta}.csv`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  }
}
