import { Component, input } from '@angular/core';
import { AbstractControl } from '@angular/forms';

/** Mensajes de validación en español para un control de formulario reactivo. */
export function mensajeValidacion(errores: Record<string, any> | null): string | null {
  if (!errores) return null;
  const [clave, valor] = Object.entries(errores)[0];
  switch (clave) {
    case 'required': return 'Este campo es obligatorio.';
    case 'minlength': return `Debe tener al menos ${valor.requiredLength} caracteres.`;
    case 'maxlength': return `No puede superar ${valor.requiredLength} caracteres.`;
    case 'min': return `El valor mínimo es ${valor.min}.`;
    case 'max': return `El valor máximo es ${valor.max}.`;
    case 'email': return 'Ingrese un correo electrónico válido.';
    case 'pattern': return 'El formato no es válido.';
    default: return typeof valor === 'string' ? valor : 'Valor no válido.';
  }
}

/**
 * Error del campo, visible cuando ya fue tocado (o se intentó enviar el formulario, que marca todo
 * como tocado). Los validadores propios devuelven el mensaje como valor: { clave: 'mensaje' }.
 * Usa la detección de cambios por defecto: el estado de un control reactivo no es una signal.
 */
@Component({
  selector: 'app-error-campo',
  template: `@if (mensaje; as m) { <small class="campo__error" role="alert">{{ m }}</small> }`
})
export class ErrorCampoComponent {
  readonly control = input.required<AbstractControl>();
  /** Mensaje propio para el error "pattern" (p. ej. el formato de la placa). */
  readonly patron = input<string>();

  protected get mensaje(): string | null {
    const c = this.control();
    if (!c.invalid || !c.touched) return null;
    if (c.errors?.['pattern'] && this.patron()) return this.patron()!;
    return mensajeValidacion(c.errors);
  }
}
