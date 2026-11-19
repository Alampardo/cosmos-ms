import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { pantallas } from '../../app.routes';
import { AuthService } from '../../core/auth/auth.service';
import { menuDesdeRutas } from '../../layout/menu';
import { IconoComponent } from '../../shared/icono.component';
import { EncabezadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-inicio',
  imports: [RouterLink, IconoComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="'Hola, ' + (auth.usuario()?.nombre ?? '')" subtitulo="Estas son las secciones a las que tiene acceso." />

      @if (accesos().length) {
        <div class="accesos">
          @for (o of accesos(); track o.ruta) {
            <a class="tarjeta acceso" [routerLink]="o.ruta">
              <span class="acceso__icono"><app-icono [nombre]="o.icono" [tamano]="22" /></span>
              <span><strong>{{ o.etiqueta }}</strong><small>{{ o.seccion }}</small></span>
            </a>
          }
        </div>
      } @else {
        <div class="tarjeta vacio">
          Su usuario todavía no tiene pantallas de administración. Las pantallas de venta llegarán en la próxima etapa.
        </div>
      }

      <section class="tarjeta tarjeta__cuerpo">
        <h2>Sus permisos</h2>
        <p class="texto-3">Vienen en su token de sesión y deciden qué opciones ve en el menú.</p>
        <div class="insignias">
          @for (p of auth.usuario()?.permisos ?? []; track p) { <span class="insignia insignia--primaria mono">{{ p }}</span> }
          @empty { <span class="texto-2">Ninguno.</span> }
        </div>
      </section>
    </div>`,
  styles: `
    .accesos { display: grid; gap: .9rem; grid-template-columns: repeat(auto-fill, minmax(210px, 1fr)); }
    .acceso { display: flex; gap: .85rem; align-items: center; padding: 1rem 1.1rem; text-decoration: none; color: var(--c-texto); transition: border-color .15s, transform .15s;
      &:hover { border-color: var(--c-primario); transform: translateY(-1px); }
      strong { display: block; } small { color: var(--c-texto-3); } }
    .acceso__icono { width: 42px; height: 42px; border-radius: 10px; display: grid; place-items: center; background: var(--c-primario-suave); color: var(--c-primario); flex: none; }
    h2 { margin-bottom: .2rem; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class InicioComponent {
  protected readonly auth = inject(AuthService);
  private readonly todas = menuDesdeRutas(pantallas).filter(o => o.ruta !== '/');
  protected readonly accesos = computed(() => this.todas.filter(o => this.auth.tiene(o.permiso)));
}

@Component({
  selector: 'app-sin-acceso',
  imports: [RouterLink, IconoComponent],
  template: `
    <div class="tarjeta tarjeta__cuerpo sin-acceso">
      <span class="sin-acceso__icono"><app-icono nombre="candado" [tamano]="28" /></span>
      <h1>No tiene acceso a esta pantalla</h1>
      <p class="texto-2">
        Hace falta el permiso @if (permiso) { <span class="insignia insignia--peligro mono">{{ permiso }}</span> }.
        Pídale a un administrador que se lo conceda.
      </p>
      <a class="btn" routerLink="/">Volver al inicio</a>
    </div>`,
  styles: `
    .sin-acceso { max-width: 520px; margin: 3rem auto; text-align: center; display: grid; justify-items: center; gap: .75rem; }
    .sin-acceso__icono { width: 60px; height: 60px; border-radius: 50%; display: grid; place-items: center; background: var(--c-peligro-suave); color: var(--c-peligro); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class SinAccesoComponent {
  protected readonly permiso = inject(ActivatedRoute).snapshot.queryParamMap.get('permiso');
}
