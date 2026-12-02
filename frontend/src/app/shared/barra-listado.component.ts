import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { IconoComponent } from './icono.component';
import { Listado } from './listado';

/** Buscador del listado (arriba) y paginador (abajo). */
@Component({
  selector: 'app-buscador',
  imports: [IconoComponent],
  template: `
    <label class="buscador">
      <app-icono nombre="buscar" />
      <input type="search" [placeholder]="placeholder()" [value]="listado().texto()"
             (input)="listado().buscar($any($event.target).value)" aria-label="Buscar" />
    </label>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BuscadorComponent {
  readonly listado = input.required<Listado<any>>();
  readonly placeholder = input('Buscar…');
}

@Component({
  selector: 'app-paginador',
  imports: [IconoComponent],
  template: `
    @let l = listado();
    <div class="paginador">
      <span class="paginador__info">
        @if (l.total() === 0) { Sin resultados }
        @else { {{ desde() }}–{{ hasta() }} de {{ l.total() }} }
      </span>
      <label class="paginador__tamano">
        Por página
        <select (change)="l.cambiarTamano(+$any($event.target).value)">
          @for (t of [5, 10, 25, 50]; track t) { <option [value]="t" [selected]="t === l.tamano()">{{ t }}</option> }
        </select>
      </label>
      <div class="paginador__botones">
        <button type="button" class="btn btn--icono" [disabled]="l.pagina() <= 1" (click)="l.pagina.set(l.pagina() - 1)" aria-label="Página anterior">
          <app-icono nombre="izquierda" />
        </button>
        <span>{{ l.pagina() }} / {{ l.paginas() }}</span>
        <button type="button" class="btn btn--icono" [disabled]="l.pagina() >= l.paginas()" (click)="l.pagina.set(l.pagina() + 1)" aria-label="Página siguiente">
          <app-icono nombre="derecha" />
        </button>
      </div>
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class PaginadorComponent {
  readonly listado = input.required<Listado<any>>();
  protected desde() { const l = this.listado(); return (Math.min(l.pagina(), l.paginas()) - 1) * l.tamano() + 1; }
  protected hasta() { const l = this.listado(); return Math.min(l.total(), this.desde() + l.tamano() - 1); }
}
