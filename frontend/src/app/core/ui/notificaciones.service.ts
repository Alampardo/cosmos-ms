import { Injectable, signal } from '@angular/core';
import { mensajeDeError } from '../http/api';

export type TipoAviso = 'exito' | 'error' | 'info';

export interface Aviso {
  id: number;
  tipo: TipoAviso;
  texto: string;
}

/** Avisos breves en la esquina (éxito de una operación, error del backend). */
@Injectable({ providedIn: 'root' })
export class NotificacionesService {
  private siguiente = 1;
  readonly avisos = signal<Aviso[]>([]);

  exito(texto: string): void { this.mostrar('exito', texto, 3500); }
  info(texto: string): void { this.mostrar('info', texto, 4500); }

  /** Muestra el mensaje que devolvió el backend (no un código genérico). */
  error(error: unknown): void { this.mostrar('error', mensajeDeError(error), 7000); }

  cerrar(id: number): void {
    this.avisos.update(l => l.filter(a => a.id !== id));
  }

  private mostrar(tipo: TipoAviso, texto: string, ms: number): void {
    const id = this.siguiente++;
    this.avisos.update(l => [...l.slice(-3), { id, tipo, texto }]);
    setTimeout(() => this.cerrar(id), ms);
  }
}
