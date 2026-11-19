import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AccesoUsuario, Permiso, Usuario } from '../../core/models/seguridad';
import { PermisosService, UsuariosService } from '../../core/services/seguridad.services';
import { ConfirmacionService } from '../../core/ui/confirmacion.service';
import { IconoComponent } from '../../shared/icono.component';
import { PaginaFormulario } from '../../shared/pagina-formulario';
import { AlertaComponent, EncabezadoComponent } from '../../shared/ui.components';

interface GrupoRol {
  idRol: number;
  rol: string;
  accesos: AccesoUsuario[];
}

/**
 * Conceder y revocar permisos sueltos a UN usuario (tabla rol_permiso_usuario). Revocar no toca el
 * rol ni a los demás usuarios que lo tienen. Si un permiso llega por dos roles, hay que revocarlo
 * en ambos para que el usuario lo pierda.
 */
@Component({
  selector: 'app-accesos',
  imports: [RouterLink, DatePipe, IconoComponent, AlertaComponent, EncabezadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="'Permisos de ' + (usuario()?.username ?? '…')"
                      [subtitulo]="usuario() ? usuario()!.nombre + ' ' + usuario()!.apellido + ' · roles: ' + (usuario()!.roles.join(', ') || 'ninguno') : ''">
        <a class="btn btn--secundario" routerLink="/seguridad/usuarios"><app-icono nombre="volver" /> Usuarios</a>
      </app-encabezado>

      <app-alerta [mensaje]="error()" />
      <app-alerta tipo="info" mensaje="Los cambios se aplican en el próximo inicio de sesión del usuario: un token ya emitido conserva sus permisos hasta que vence." />

      <section class="tarjeta tarjeta__cuerpo">
        <h2>Permisos efectivos</h2>
        <p class="texto-3">Los que irán en su token: concedidos en al menos uno de sus roles activos.</p>
        <div class="insignias">
          @for (p of efectivos(); track p) { <span class="insignia insignia--ok mono">{{ p }}</span> }
          @empty { <span class="texto-2">Ninguno.</span> }
        </div>
      </section>

      @if (cargando()) { <p class="cargando">Cargando…</p> }
      @for (g of grupos(); track g.idRol) {
        <section class="tarjeta">
          <div class="tarjeta__titulo"><h2>Rol {{ g.rol }}</h2><span class="texto-3">{{ concedidos(g) }} de {{ g.accesos.length }} concedidos</span></div>
          <table class="tabla">
            <thead><tr><th>Permiso</th><th>Descripción</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (a of g.accesos; track a.idPermiso) {
                <tr>
                  <td data-etiqueta="Permiso"><strong class="mono">{{ a.permiso }}</strong></td>
                  <td data-etiqueta="Descripción" class="texto-2">{{ descripcion(a.permiso) }}</td>
                  <td data-etiqueta="Estado">
                    @if (a.concedido) { <span class="insignia insignia--ok">Concedido</span> }
                    @else { <span class="insignia insignia--peligro" [title]="'Revocado el ' + (a.fechaRevocacion | date: 'dd/MM/yyyy HH:mm')">Revocado</span> }
                    @if (porOtroRol(a)) { <span class="texto-3"> · también por otro rol</span> }
                  </td>
                  <td class="acciones">
                    @if (a.concedido) {
                      <button type="button" class="btn btn--secundario btn--sm" [disabled]="ocupado() === clave(a)" (click)="revocar(a)">Revocar</button>
                    } @else {
                      <button type="button" class="btn btn--sm" [disabled]="ocupado() === clave(a)" (click)="conceder(a)">Conceder</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </section>
      } @empty {
        @if (!cargando()) { <div class="tarjeta vacio">El usuario no tiene roles: asígnele uno desde su ficha.</div> }
      }
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AccesosComponent extends PaginaFormulario {
  private readonly usuarios = inject(UsuariosService);
  private readonly confirmacion = inject(ConfirmacionService);

  protected readonly usuario = signal<Usuario | null>(null);
  protected readonly accesos = signal<AccesoUsuario[]>([]);
  private readonly catalogo = signal<Map<string, Permiso>>(new Map());
  protected readonly ocupado = signal<string | null>(null);

  protected readonly grupos = computed<GrupoRol[]>(() => {
    const porRol = new Map<number, GrupoRol>();
    for (const a of this.accesos()) {
      const g = porRol.get(a.idRol) ?? { idRol: a.idRol, rol: a.rol, accesos: [] };
      g.accesos.push(a);
      porRol.set(a.idRol, g);
    }
    return [...porRol.values()].map(g => ({ ...g, accesos: [...g.accesos].sort((x, y) => x.permiso.localeCompare(y.permiso)) }));
  });

  protected readonly efectivos = computed(() =>
    [...new Set(this.accesos().filter(a => a.concedido).map(a => a.permiso))].sort());

  constructor() {
    super();
    this.cargar(forkJoin([this.usuarios.obtener(this.id!), this.usuarios.accesos(this.id!), inject(PermisosService).listar()]), ([u, accesos, permisos]) => {
      this.usuario.set(u);
      this.accesos.set(accesos);
      this.catalogo.set(new Map(permisos.map(p => [p.codigo, p])));
    });
  }

  protected clave = (a: AccesoUsuario) => `${a.idRol}-${a.idPermiso}`;
  protected concedidos = (g: GrupoRol) => g.accesos.filter(a => a.concedido).length;
  protected descripcion = (codigo: string) => this.catalogo().get(codigo)?.nombre ?? '';
  protected porOtroRol = (a: AccesoUsuario) => this.accesos().some(o => o.idPermiso === a.idPermiso && o.idRol !== a.idRol && o.concedido);

  protected async revocar(a: AccesoUsuario): Promise<void> {
    const extra = this.porOtroRol(a) ? ' El usuario lo seguirá teniendo por otro de sus roles.' : '';
    const ok = await this.confirmacion.preguntar('Revocar permiso',
      `¿Quitar ${a.permiso} a ${this.usuario()?.username} en el rol ${a.rol}? El rol y los demás usuarios no cambian.${extra}`, 'Revocar');
    if (ok) this.cambiar(a, false);
  }

  protected conceder(a: AccesoUsuario): void {
    this.cambiar(a, true);
  }

  private cambiar(a: AccesoUsuario, conceder: boolean): void {
    this.ocupado.set(this.clave(a));
    const op = conceder ? this.usuarios.conceder(this.id!, a.idRol, a.idPermiso) : this.usuarios.revocar(this.id!, a.idRol, a.idPermiso);
    op.subscribe({
      next: accesos => {
        this.ocupado.set(null);
        this.accesos.set(accesos);
        this.notif.exito(`${a.permiso} ${conceder ? 'concedido' : 'revocado'} a ${this.usuario()?.username}.`);
      },
      error: e => {
        this.ocupado.set(null);
        this.notif.error(e); // p. ej. "Un administrador no puede revocarse a sí mismo SEGURIDAD_GESTIONAR."
      }
    });
  }
}
