import { Injectable, signal } from '@angular/core';

export interface PedidoConfirmacion {
  titulo: string;
  mensaje: string;
  accion: string;
  peligro: boolean;
  responder: (ok: boolean) => void;
}

/** Diálogo de confirmación propio (sin window.confirm), para borrar, dar de baja o revocar. */
@Injectable({ providedIn: 'root' })
export class ConfirmacionService {
  readonly pedido = signal<PedidoConfirmacion | null>(null);

  preguntar(titulo: string, mensaje: string, accion = 'Confirmar', peligro = true): Promise<boolean> {
    return new Promise(resolve => {
      this.pedido.set({
        titulo, mensaje, accion, peligro,
        responder: ok => {
          this.pedido.set(null);
          resolve(ok);
        }
      });
    });
  }
}
