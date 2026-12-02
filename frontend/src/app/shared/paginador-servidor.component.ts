import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { IconoComponent } from './icono.component';

/**
 * Paginador para listas paginadas en el BACKEND (viajes, ventas, boletos): solo informa la página
 * pedida; el componente vuelve a consultar al servidor.
 */
@Component({
  selector: 'app-paginador-servidor',
  imports: [IconoComponent],
  template: `
    <div class="paginador">
      <span class="paginador__info">
        @if (total() === 0) { Sin resultados } @else { {{ desde() }}–{{ hasta() }} de {{ total() }} }
      </span>
      <label class="paginador__tamano">
        Por página
        <select (change)="cambioTamano.emit(+$any($event.target).value)">
          @for (t of [5, 10, 20, 50]; track t) { <option [value]="t" [selected]="t === tamano()">{{ t }}</option> }
        </select>
      </label>
      <div class="paginador__botones">
        <button type="button" class="btn btn--icono" [disabled]="pagina() <= 1 || cargando()" (click)="cambio.emit(pagina() - 1)" aria-label="Página anterior">
          <app-icono nombre="izquierda" />
        </button>
        <span>{{ pagina() }} / {{ paginas() || 1 }}</span>
        <button type="button" class="btn btn--icono" [disabled]="pagina() >= paginas() || cargando()" (click)="cambio.emit(pagina() + 1)" aria-label="Página siguiente">
          <app-icono nombre="derecha" />
        </button>
      </div>
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PaginadorServidorComponent {
  readonly pagina = input.required<number>();
  readonly tamano = input.required<number>();
  readonly total = input.required<number>();
  readonly paginas = input.required<number>();
  readonly cargando = input(false);
  readonly cambio = output<number>();
  readonly cambioTamano = output<number>();

  protected readonly desde = computed(() => (this.pagina() - 1) * this.tamano() + 1);
  protected readonly hasta = computed(() => Math.min(this.total(), this.pagina() * this.tamano()));
}
