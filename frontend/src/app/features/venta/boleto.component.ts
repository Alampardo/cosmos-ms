import { CurrencyPipe, DatePipe, formatDate } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Boleto, Venta } from '../../core/models/ventas';

/** Boleto impreso / descargable: datos del viaje y del pasajero, y el talón con el QR y el código de verificación. */
@Component({
  selector: 'app-boleto',
  imports: [DatePipe, CurrencyPipe],
  template: `
    @let v = venta();
    @let b = boleto();
    @let vj = b.viaje ?? v.viaje;
    <article class="boleto" [class.boleto--anulado]="b.estado !== 'VIGENTE'">
      <div class="boleto__cuerpo">
        <header><span class="marca">FLOTA COSMOS</span><span class="servicio">{{ vj.tipoServicio }}</span></header>
        <div class="ruta">
          <div><small>Origen</small><strong>{{ vj.origen }}</strong></div>
          <span aria-hidden="true">→</span>
          <div><small>Destino</small><strong>{{ vj.destino }}</strong></div>
        </div>
        <div class="datos">
          <div><small>Salida</small><b>{{ vj.fechaHoraSalida | date: 'dd/MM/yyyy HH:mm' }}</b></div>
          <div><small>Asiento</small><b class="asiento">{{ b.numeroAsiento }}</b></div>
          <div><small>Ubicación</small><b>{{ b.ubicacion === 'VENTANA' ? 'Ventana' : 'Pasillo' }} · piso {{ b.piso }}</b></div>
          <div><small>Bus</small><b>{{ vj.busNumeroInterno }}</b></div>
          <div class="ancho"><small>Pasajero</small><b>{{ b.pasajero.nombres }} {{ b.pasajero.apellidos }} · {{ b.pasajero.documento }}</b></div>
          <div><small>Precio</small><b>{{ b.precio | currency: 'BOB' : 'Bs ' : '1.2-2' }}</b></div>
        </div>
        @if (b.estado === 'ANULADO') { <p class="anulado">ANULADO{{ b.motivoAnulacion ? ': ' + b.motivoAnulacion : '' }}</p> }
        @if (b.estado === 'REPROGRAMADO') { <p class="anulado">REPROGRAMADO a otro viaje{{ b.motivoReprogramacion ? ': ' + b.motivoReprogramacion : '' }}</p> }
        @if (b.idBoletoOrigen) { <p class="reprogramado">Reprogramado desde otro viaje</p> }
      </div>
      <div class="boleto__talon">
        <img [src]="b.qr" alt="QR del boleto {{ b.codigo }}" width="132" height="132" />
        <small>Código de verificación</small>
        <strong class="mono">{{ b.codigo }}</strong>
      </div>
    </article>`,
  styles: `
    .boleto { display: grid; grid-template-columns: 1fr 190px; background: #fff; border: 1px solid var(--c-borde); border-radius: 14px; overflow: hidden; box-shadow: var(--sombra); break-inside: avoid; }
    .boleto__cuerpo { padding: 1.1rem 1.3rem; display: grid; gap: .85rem; border-left: 6px solid var(--c-primario); }
    header { display: flex; justify-content: space-between; align-items: center; }
    .marca { font-weight: 800; letter-spacing: .12em; color: var(--c-primario); font-size: .85rem; }
    .servicio { font-size: .75rem; font-weight: 700; padding: .1rem .55rem; border-radius: 999px; background: var(--c-primario-suave); color: var(--c-primario); }
    .ruta { display: flex; align-items: center; gap: 1rem; strong { display: block; font-size: 1.15rem; } span { color: var(--c-texto-3); font-size: 1.3rem; } }
    small { display: block; color: var(--c-texto-3); font-size: .72rem; text-transform: uppercase; letter-spacing: .05em; }
    .datos { display: grid; grid-template-columns: repeat(auto-fill, minmax(130px, 1fr)); gap: .6rem 1rem; b { font-size: .92rem; } .ancho { grid-column: 1 / -1; } }
    .asiento { font-size: 1.3rem !important; color: var(--c-primario); }
    .boleto__talon { display: grid; justify-items: center; align-content: center; gap: .3rem; padding: 1rem; border-left: 2px dashed var(--c-borde-fuerte); background: var(--c-superficie-2); text-align: center;
      img { image-rendering: pixelated; } strong { font-size: .9rem; } }
    .boleto--anulado { opacity: .7; .boleto__cuerpo { border-left-color: var(--c-peligro); } }
    .anulado { margin: 0; color: var(--c-peligro); font-weight: 700; font-size: .85rem; }
    .reprogramado { margin: 0; color: var(--c-texto-2); font-weight: 600; font-size: .8rem; }
    @media (max-width: 560px) {
      .boleto { grid-template-columns: 1fr; }
      .boleto__talon { border-left: 0; border-top: 2px dashed var(--c-borde-fuerte); }
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class BoletoComponent {
  readonly venta = input.required<Venta>();
  readonly boleto = input.required<Boleto>();
}

/**
 * Dibuja el boleto en un canvas (datos + QR) y lo descarga como PNG. Todo ocurre en el navegador con
 * los datos que ya devolvió Ventas: no hace falta otra llamada ni una librería de PDF.
 */
export async function descargarBoleto(venta: Venta, b: Boleto): Promise<void> {
  const viaje = b.viaje ?? venta.viaje;
  const W = 960, H = 400, escala = 2;
  const canvas = document.createElement('canvas');
  canvas.width = W * escala; canvas.height = H * escala;
  const g = canvas.getContext('2d')!;
  g.scale(escala, escala);

  const fuente = (peso: number, px: number) => `${peso} ${px}px system-ui, "Segoe UI", Roboto, Arial, sans-serif`;
  g.fillStyle = '#ffffff'; g.fillRect(0, 0, W, H);
  g.fillStyle = b.estado !== 'VIGENTE' ? '#c8364a' : '#3d3fbf'; g.fillRect(0, 0, 12, H);
  g.fillStyle = '#f4f5fa'; g.fillRect(700, 0, W - 700, H);
  g.setLineDash([8, 8]); g.strokeStyle = '#c9cedd'; g.lineWidth = 2;
  g.beginPath(); g.moveTo(700, 0); g.lineTo(700, H); g.stroke(); g.setLineDash([]);

  g.fillStyle = '#3d3fbf'; g.font = fuente(800, 18); g.fillText('FLOTA COSMOS', 40, 48);
  g.fillStyle = '#5b6178'; g.font = fuente(700, 15); g.fillText(viaje.tipoServicio, 560, 48);
  g.fillStyle = '#1c2033'; g.font = fuente(700, 30); g.fillText(`${viaje.origen}  →  ${viaje.destino}`, 40, 105, 640);

  const campo = (etq: string, valor: string, x: number, y: number, grande = false) => {
    g.fillStyle = '#8a90a6'; g.font = fuente(600, 12); g.fillText(etq.toUpperCase(), x, y);
    g.fillStyle = grande ? '#3d3fbf' : '#1c2033'; g.font = fuente(700, grande ? 34 : 18); g.fillText(valor, x, y + (grande ? 38 : 26), 620 - x + 40);
  };
  campo('Salida', formatDate(viaje.fechaHoraSalida, 'dd/MM/yyyy HH:mm', 'es-BO'), 40, 160);
  campo('Asiento', String(b.numeroAsiento), 300, 160, true);
  campo('Ubicación', `${b.ubicacion === 'VENTANA' ? 'Ventana' : 'Pasillo'} · piso ${b.piso}`, 430, 160);
  campo('Pasajero', `${b.pasajero.nombres} ${b.pasajero.apellidos} · ${b.pasajero.documento}`, 40, 240);
  campo('Bus', `${viaje.busNumeroInterno} (${viaje.busPlaca})`, 40, 310);
  campo('Precio', `Bs ${b.precio.toFixed(2)}`, 300, 310);
  campo('Venta', `#${venta.idVenta}`, 430, 310);
  if (b.estado === 'ANULADO') { g.fillStyle = '#c8364a'; g.font = fuente(800, 20); g.fillText(`ANULADO${b.motivoAnulacion ? ': ' + b.motivoAnulacion : ''}`, 40, 380, 640); }
  if (b.estado === 'REPROGRAMADO') { g.fillStyle = '#c8364a'; g.font = fuente(800, 20); g.fillText(`REPROGRAMADO${b.motivoReprogramacion ? ': ' + b.motivoReprogramacion : ''}`, 40, 380, 640); }

  const qr = new Image();
  qr.src = b.qr;
  await qr.decode();
  g.imageSmoothingEnabled = false;
  g.drawImage(qr, 740, 70, 180, 180);
  g.fillStyle = '#8a90a6'; g.font = fuente(600, 12); g.textAlign = 'center'; g.fillText('CÓDIGO DE VERIFICACIÓN', 830, 290);
  g.fillStyle = '#1c2033'; g.font = fuente(700, 20); g.fillText(b.codigo, 830, 320);

  const a = document.createElement('a');
  a.href = canvas.toDataURL('image/png');
  a.download = `boleto-${b.codigo}.png`;
  a.click();
}
