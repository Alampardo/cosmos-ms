import { ChangeDetectionStrategy, Component, HostListener, inject, input } from '@angular/core';
import { ConfirmacionService } from '../core/ui/confirmacion.service';
import { NotificacionesService } from '../core/ui/notificaciones.service';
import { IconoComponent } from './icono.component';

/** Avisos flotantes (éxito / error del backend). Va una sola vez, en AppComponent. */
@Component({
  selector: 'app-avisos',
  imports: [IconoComponent],
  template: `
    <div class="avisos" aria-live="polite">
      @for (a of notif.avisos(); track a.id) {
        <div class="aviso" [class]="'aviso aviso--' + a.tipo" role="status">
          <app-icono [nombre]="a.tipo === 'exito' ? 'check' : a.tipo === 'error' ? 'alerta' : 'info'" />
          <span>{{ a.texto }}</span>
          <button type="button" class="btn btn--icono btn--fantasma" (click)="notif.cerrar(a.id)" aria-label="Cerrar aviso">
            <app-icono nombre="cerrar" [tamano]="16" />
          </button>
        </div>
      }
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AvisosComponent {
  protected readonly notif = inject(NotificacionesService);
}

/** Diálogo de confirmación. Va una sola vez, en AppComponent. */
@Component({
  selector: 'app-dialogo-confirmacion',
  template: `
    @if (conf.pedido(); as p) {
      <div class="velo" (click)="p.responder(false)"></div>
      <div class="dialogo" role="alertdialog" aria-modal="true" aria-labelledby="dlg-titulo" aria-describedby="dlg-texto">
        <h2 id="dlg-titulo">{{ p.titulo }}</h2>
        <p id="dlg-texto">{{ p.mensaje }}</p>
        <div class="dialogo__acciones">
          <button type="button" class="btn btn--secundario" (click)="p.responder(false)">Cancelar</button>
          <button type="button" class="btn" [class.btn--peligro]="p.peligro" (click)="p.responder(true)" autofocus>{{ p.accion }}</button>
        </div>
      </div>
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DialogoConfirmacionComponent {
  protected readonly conf = inject(ConfirmacionService);

  @HostListener('document:keydown.escape')
  protected escape(): void {
    this.conf.pedido()?.responder(false);
  }
}

/** Mensaje de error destacado (p. ej. el que devolvió el backend al guardar). */
@Component({
  selector: 'app-alerta',
  imports: [IconoComponent],
  template: `
    @if (mensaje(); as m) {
      <div class="alerta" [class]="'alerta alerta--' + tipo()" role="alert">
        <app-icono [nombre]="tipo() === 'info' ? 'info' : 'alerta'" />
        <span>{{ m }}</span>
      </div>
    }`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AlertaComponent {
  readonly mensaje = input<string | null | undefined>();
  readonly tipo = input<'error' | 'info'>('error');
}

/** Título de la página con acciones a la derecha. */
@Component({
  selector: 'app-encabezado',
  template: `
    <header class="encabezado">
      <div>
        <h1>{{ titulo() }}</h1>
        @if (subtitulo()) { <p>{{ subtitulo() }}</p> }
      </div>
      <div class="encabezado__acciones"><ng-content /></div>
    </header>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EncabezadoComponent {
  readonly titulo = input.required<string>();
  readonly subtitulo = input<string>();
}

/** Estado activo / inactivo. */
@Component({
  selector: 'app-estado',
  template: `<span class="insignia" [class.insignia--ok]="activo()" [class.insignia--apagada]="!activo()">{{ activo() ? si() : no() }}</span>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class EstadoComponent {
  readonly activo = input.required<boolean>();
  readonly si = input('Activo');
  readonly no = input('Inactivo');
}
