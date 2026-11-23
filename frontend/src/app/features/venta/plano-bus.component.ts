import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { AsientoViaje, PlanoViaje } from '../../core/models/ventas';

interface PisoDibujo {
  piso: number;
  filas: number;
  asientos: AsientoViaje[];
}

/**
 * Dibujo del plano real del bus: cada piso es una carrocería con su frente, y cada asiento ocupa su
 * fila y columna exactas de la grilla (las celdas sin asiento son el pasillo). Colores por estado:
 * libre, seleccionado, reservado y vendido. Solo los libres se pueden tocar.
 */
@Component({
  selector: 'app-plano-bus',
  template: `
    @if (pisos().length > 1) {
      <div class="pestanas" role="tablist" aria-label="Pisos del bus">
        @for (p of pisos(); track p.piso) {
          <button type="button" role="tab" [attr.aria-selected]="pisoVisible() === p.piso" [class.activa]="pisoVisible() === p.piso"
                  (click)="pisoVisible.set(p.piso)">Piso {{ p.piso }} <small>{{ libresEn(p) }} libres</small></button>
        }
      </div>
    }
    <div class="pisos">
      @for (p of pisos(); track p.piso) {
        <section class="bus" [class.bus--oculto]="pisos().length > 1 && pisoVisible() !== p.piso" [attr.aria-label]="'Piso ' + p.piso">
          <header class="bus__frente">
            @if (p.piso === 1) {
              <span class="volante" title="Conductor" aria-hidden="true">
                <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="9" /><circle cx="12" cy="12" r="2.2" /><path d="M3.5 10.5h6.3M14.2 10.5h6.3M12 14.2v6.3" /></svg>
              </span>
              <span class="bus__etiqueta">Frente</span>
            } @else {
              <span class="bus__etiqueta">Piso {{ p.piso }} · frente</span>
            }
          </header>
          <div class="bus__asientos" [style.grid-template-columns]="'repeat(' + columnas() + ', var(--asiento))'"
               [style.grid-template-rows]="'repeat(' + p.filas + ', var(--asiento))'">
            @for (a of p.asientos; track a.numero) {
              @let elegido = seleccionados().has(a.numero);
              <button type="button" class="asiento"
                      [class.asiento--libre]="a.estado === 'LIBRE' && !elegido" [class.asiento--elegido]="elegido"
                      [class.asiento--reservado]="a.estado === 'RESERVADO'" [class.asiento--vendido]="a.estado === 'VENDIDO'"
                      [class.asiento--ventana]="a.ubicacion === 'VENTANA'"
                      [style.grid-row]="a.fila" [style.grid-column]="a.columna"
                      [disabled]="a.estado !== 'LIBRE'" [attr.aria-pressed]="a.estado === 'LIBRE' ? elegido : null"
                      [attr.aria-label]="etiqueta(a, elegido)" [title]="etiqueta(a, elegido)"
                      (click)="alternar.emit(a)">
                {{ a.numero }}
              </button>
            }
          </div>
          <footer class="bus__fondo" aria-hidden="true"></footer>
        </section>
      }
    </div>
    <ul class="leyenda-plano" aria-label="Leyenda">
      <li><i class="asiento asiento--libre"></i> Libre <b>{{ plano().libres }}</b></li>
      <li><i class="asiento asiento--elegido"></i> Su selección <b>{{ seleccionados().size }}</b></li>
      <li><i class="asiento asiento--reservado"></i> Reservado <b>{{ plano().reservados }}</b></li>
      <li><i class="asiento asiento--vendido"></i> Vendido <b>{{ plano().vendidos }}</b></li>
      <li><i class="asiento asiento--libre asiento--ventana"></i> Ventana</li>
    </ul>`,
  styleUrl: './plano-bus.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PlanoBusComponent {
  readonly plano = input.required<PlanoViaje>();
  readonly seleccionados = input<ReadonlySet<number>>(new Set());
  readonly alternar = output<AsientoViaje>();

  protected readonly pisoVisible = signal(1);

  protected readonly columnas = computed(() => Math.max(1, ...this.plano().asientos.map(a => a.columna)));
  protected readonly pisos = computed<PisoDibujo[]>(() => {
    const p = this.plano();
    const numeros = [...new Set(p.asientos.map(a => a.piso))].sort();
    return (numeros.length ? numeros : [1]).map(piso => {
      const asientos = p.asientos.filter(a => a.piso === piso);
      return { piso, asientos, filas: Math.max(1, ...asientos.map(a => a.fila)) };
    });
  });

  protected libresEn = (p: PisoDibujo) => p.asientos.filter(a => a.estado === 'LIBRE').length;

  protected etiqueta(a: AsientoViaje, elegido: boolean): string {
    const estado = elegido ? 'seleccionado' : a.estado === 'LIBRE' ? 'libre' : a.estado === 'RESERVADO' ? 'reservado' : 'vendido';
    return `Asiento ${a.numero}, ${a.ubicacion === 'VENTANA' ? 'ventana' : 'pasillo'}, piso ${a.piso}: ${estado}`;
  }
}
