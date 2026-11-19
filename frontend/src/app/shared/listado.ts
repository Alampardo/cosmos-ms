import { computed, signal } from '@angular/core';

/** Normaliza para buscar sin distinguir mayúsculas ni tildes ("Potosí" = "potosi"). */
export const normalizar = (s: unknown): string =>
  String(s ?? '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();

/**
 * Estado de un listado: búsqueda por texto y paginación sobre los datos ya cargados.
 * Los endpoints del backend devuelven la colección completa (catálogos pequeños), así que la
 * búsqueda y la paginación son del lado del cliente.
 */
export class Listado<T> {
  readonly items = signal<T[]>([]);
  readonly cargando = signal(true);
  readonly error = signal<string | null>(null);
  readonly texto = signal('');
  readonly pagina = signal(1);
  readonly tamano = signal(10);
  /** Filtro adicional al texto (p. ej. "solo vigentes"); null = sin filtro. */
  readonly condicion = signal<((item: T) => boolean) | null>(null);

  /** @param campos texto de cada item en el que se busca */
  constructor(private readonly campos: (item: T) => unknown[]) {}

  readonly filtrados = computed(() => {
    const q = normalizar(this.texto().trim());
    const extra = this.condicion();
    const lista = extra ? this.items().filter(extra) : this.items();
    if (!q) return lista;
    const palabras = q.split(/\s+/);
    return lista.filter(i => {
      const texto = this.campos(i).map(normalizar).join(' ');
      return palabras.every(p => texto.includes(p));
    });
  });

  readonly total = computed(() => this.filtrados().length);
  readonly paginas = computed(() => Math.max(1, Math.ceil(this.total() / this.tamano())));
  readonly visibles = computed(() => {
    const p = Math.min(this.pagina(), this.paginas());
    return this.filtrados().slice((p - 1) * this.tamano(), p * this.tamano());
  });

  buscar(texto: string): void {
    this.texto.set(texto);
    this.pagina.set(1);
  }

  cambiarTamano(tamano: number): void {
    this.tamano.set(tamano);
    this.pagina.set(1);
  }

  cargar(datos: T[]): void {
    this.items.set(datos);
    this.cargando.set(false);
    this.error.set(null);
    if (this.pagina() > this.paginas()) this.pagina.set(this.paginas());
  }

  fallo(mensaje: string): void {
    this.cargando.set(false);
    this.error.set(mensaje);
  }
}
