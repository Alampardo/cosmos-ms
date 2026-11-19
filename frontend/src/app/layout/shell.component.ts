import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { pantallas } from '../app.routes';
import { AuthService } from '../core/auth/auth.service';
import { IconoComponent } from '../shared/icono.component';
import { menuDesdeRutas, OpcionMenu } from './menu';

interface SeccionVisible {
  titulo: string;
  opciones: OpcionMenu[];
}

/**
 * Estructura de la aplicación: menú lateral + barra superior + contenido.
 * El menú se arma con las pantallas declaradas en app.routes.ts, filtradas por los permisos del
 * JWT. No se mira el nombre del rol: si a un VENDEDOR le conceden CATALOGO_GESTIONAR, ve Catálogo.
 */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, IconoComponent],
  templateUrl: './shell.component.html',
  styleUrl: './shell.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ShellComponent {
  protected readonly auth = inject(AuthService);
  protected readonly abierto = signal(false);

  private readonly todas = menuDesdeRutas(pantallas);

  protected readonly secciones = computed<SeccionVisible[]>(() => {
    const permisos = this.auth.permisos();
    const visibles = this.todas.filter(o => !o.permiso || permisos.has(o.permiso));
    const titulos = [...new Set(visibles.map(o => o.seccion))];
    return titulos.map(titulo => ({ titulo, opciones: visibles.filter(o => o.seccion === titulo) }));
  });

  protected readonly iniciales = computed(() => {
    const n = this.auth.usuario()?.nombre ?? '';
    return n.split(/\s+/).filter(Boolean).slice(0, 2).map(p => p[0]!.toUpperCase()).join('') || '?';
  });

  constructor() {
    // En el celular el menú es un panel: se cierra al navegar.
    inject(Router).events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe(() => this.abierto.set(false));
  }
}
