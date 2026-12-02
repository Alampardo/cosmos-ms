import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Íconos propios de trazo (24×24). Sin librerías externas. */
const TRAZOS: Record<string, string> = {
  inicio: 'M3 11l9-7 9 7v9a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z',
  ciudad: 'M12 21s-7-6.2-7-11a7 7 0 0 1 14 0c0 4.8-7 11-7 11zM12 12.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5z',
  ruta: 'M6 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM18 9a2 2 0 1 0 0-4 2 2 0 0 0 0 4zM8 17h7a3 3 0 0 0 0-6H9a3 3 0 0 1 0-6h7',
  reloj: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 7v5l3 2',
  tarifa: 'M3 12V4a1 1 0 0 1 1-1h8l9 9-9 9zM7.5 8.5h.01',
  capas: 'M12 3l9 5-9 5-9-5zM3 13l9 5 9-5',
  bus: 'M5 17V6a3 3 0 0 1 3-3h8a3 3 0 0 1 3 3v11M5 17h14M5 11h14M7 20v-3M17 20v-3M8 14h.01M16 14h.01',
  asiento: 'M7 4h7a2 2 0 0 1 2 2v7H8a2 2 0 0 1-2-2V5a1 1 0 0 1 1-1zM5 13h14v3H5zM7 16v4M17 16v4',
  usuarios: 'M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM2 21v-1a6 6 0 0 1 12 0v1M16 3.5a4 4 0 0 1 0 7.5M22 21v-1a6 6 0 0 0-4-5.6',
  escudo: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6zM9 12l2 2 4-4',
  llave: 'M15 9a4 4 0 1 0-3.9 4H12v2h2v2h2v2h3v-3l-4.6-4.6A4 4 0 0 0 15 9zM8.5 8.5h.01',
  salir: 'M15 4h3a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-3M10 16l-4-4 4-4M6 12h10',
  menu: 'M4 6h16M4 12h16M4 18h16',
  cerrar: 'M6 6l12 12M18 6L6 18',
  buscar: 'M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14zM20 20l-4-4',
  mas: 'M12 5v14M5 12h14',
  editar: 'M4 20h4L19 9l-4-4L4 16zM13.5 6.5l4 4',
  borrar: 'M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v6M14 11v6',
  check: 'M5 12l5 5 9-10',
  alerta: 'M12 3l10 18H2zM12 10v4M12 17h.01',
  info: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 11v5M12 8h.01',
  izquierda: 'M15 18l-6-6 6-6',
  derecha: 'M9 18l6-6-6-6',
  volver: 'M10 6l-6 6 6 6M4 12h16',
  descargar: 'M12 4v11M7 10l5 5 5-5M5 20h14',
  boleto: 'M4 7a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v2a2 2 0 0 0 0 4v2a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2v-2a2 2 0 0 0 0-4zM14 5v12',
  tienda: 'M4 10v10h16V10M3 10l2-6h14l2 6zM9 20v-5h6v5',
  cliente: 'M12 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM5 21v-1a7 7 0 0 1 14 0v1',
  caja: 'M3 7h18v12H3zM3 11h18M8 15h3',
  lista: 'M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01',
  candado: 'M6 11h12v10H6zM8 11V7a4 4 0 0 1 8 0v4',
  grafico: 'M4 20V4M4 20h16M8 16v-4M12 16V8M16 16v-6M20 16V6',
  ojo: 'M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z'
};

@Component({
  selector: 'app-icono',
  template: `<svg viewBox="0 0 24 24" [attr.width]="tamano()" [attr.height]="tamano()" fill="none" stroke="currentColor"
      stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="trazo()" /></svg>`,
  styles: `:host { display: inline-flex; flex: none; line-height: 0; }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class IconoComponent {
  readonly nombre = input.required<string>();
  readonly tamano = input(18);
  protected readonly trazo = computed(() => TRAZOS[this.nombre()] ?? TRAZOS['info']);
}
