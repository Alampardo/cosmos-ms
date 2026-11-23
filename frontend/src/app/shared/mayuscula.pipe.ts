import { Pipe, PipeTransform } from '@angular/core';

/** "martes 24 de noviembre" → "Martes 24 de noviembre" (CSS capitalize pondría "De Noviembre"). */
@Pipe({ name: 'mayuscula' })
export class MayusculaPipe implements PipeTransform {
  transform(valor: string | null | undefined): string {
    return valor ? valor.charAt(0).toUpperCase() + valor.slice(1) : '';
  }
}
