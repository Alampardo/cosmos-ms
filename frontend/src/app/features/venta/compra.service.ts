import { Injectable, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { Viaje } from '../../core/models/ventas';

/** Venta en línea (paga con QR) o en ventanilla (el vendedor cobra en efectivo). */
export type ModoVenta = 'linea' | 'ventanilla';

export const modoDe = (ruta: ActivatedRoute): ModoVenta => (ruta.snapshot.data['modo'] as ModoVenta) ?? 'linea';
/** Prefijo de las rutas del recorrido según el modo. */
export const baseDe = (modo: ModoVenta): string => (modo === 'ventanilla' ? '/ventanilla' : '/comprar');

export interface AsientoElegido {
  numero: number;
  piso: number;
  ubicacion: 'VENTANA' | 'PASILLO';
  /** Precio mostrado al elegir (tarifa vigente); el definitivo lo cotiza Ventas al reservar. */
  precio: number | null;
}

export interface CompraEnCurso {
  viaje: Viaje;
  asientos: AsientoElegido[];
}

/**
 * Lo elegido entre pantallas del recorrido (viaje y asientos). Se guarda en sessionStorage para que
 * una recarga del navegador no pierda la selección. La reserva y el pago no se guardan aquí: viven
 * en el backend y cada pantalla los pide por su id.
 */
@Injectable({ providedIn: 'root' })
export class CompraService {
  private static readonly Clave = 'cosmos.compra';
  readonly actual = signal<CompraEnCurso | null>(this.leer());

  elegir(viaje: Viaje, asientos: AsientoElegido[]): void {
    const c = { viaje, asientos: [...asientos].sort((a, b) => a.numero - b.numero) };
    this.actual.set(c);
    try { sessionStorage.setItem(CompraService.Clave, JSON.stringify(c)); } catch { /* sin almacenamiento */ }
  }

  /** La compra en curso solo si corresponde a ese viaje. */
  de(idViaje: number): CompraEnCurso | null {
    const c = this.actual();
    return c && c.viaje.idViaje === idViaje ? c : null;
  }

  limpiar(): void {
    this.actual.set(null);
    try { sessionStorage.removeItem(CompraService.Clave); } catch { /* nada */ }
  }

  private leer(): CompraEnCurso | null {
    try { return JSON.parse(sessionStorage.getItem(CompraService.Clave) ?? 'null'); } catch { return null; }
  }
}
