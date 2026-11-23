import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Reserva } from '../../core/models/ventas';
import { MayusculaPipe } from '../../shared/mayuscula.pipe';

/** Resumen de la reserva: viaje, comprador, cada asiento con su pasajero y precio, y el total. */
@Component({
  selector: 'app-resumen-reserva',
  imports: [CurrencyPipe, DatePipe, MayusculaPipe],
  template: `
    @let r = reserva();
    <section class="tarjeta tarjeta__cuerpo resumen">
      <div class="fila"><h2>Reserva {{ r.idReserva }}</h2><span class="insignia" [class.insignia--primaria]="r.estado === 'PENDIENTE'">{{ r.estado }}</span></div>
      <p><strong>{{ r.origen }} → {{ r.destino }}</strong><br /><span class="texto-2">{{ r.fechaHoraSalida | date: "EEEE d 'de' MMMM, HH:mm" | mayuscula }}</span></p>
      <p class="texto-2">Comprador: {{ r.cliente.nombres }} {{ r.cliente.apellidos }} ({{ r.cliente.documento }})</p>
      <ul>
        @for (a of r.asientos; track a.numeroAsiento) {
          <li><span class="num">{{ a.numeroAsiento }}</span><span>{{ a.pasajero.nombres }} {{ a.pasajero.apellidos }}</span><span>{{ a.precio | currency: 'BOB' : 'Bs ' : '1.0-2' }}</span></li>
        }
      </ul>
      <div class="fila total"><span>Total</span><strong>{{ r.total | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong></div>
    </section>`,
  styles: `
    .resumen { display: grid; gap: .6rem; h2 { margin: 0; } p { margin: 0; } }
    .fila { display: flex; justify-content: space-between; align-items: center; gap: .5rem; }
    ul { list-style: none; margin: 0; padding: 0; display: grid; gap: .35rem; }
    li { display: grid; grid-template-columns: auto 1fr auto; gap: .6rem; align-items: center; font-size: .9rem; }
    .num { width: 28px; height: 28px; display: grid; place-items: center; border-radius: 7px 7px 5px 5px; background: var(--c-primario-suave); color: var(--c-primario); font-weight: 700; font-size: .8rem; border-top: 3px solid #8f91e0; }
    .total { padding-top: .6rem; border-top: 1px solid var(--c-borde); strong { font-size: 1.25rem; color: var(--c-primario); } }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ResumenReservaComponent {
  readonly reserva = input.required<Reserva>();
}
