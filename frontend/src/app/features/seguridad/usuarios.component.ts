import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { finalize, forkJoin, of, switchMap } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { mensajeDeError } from '../../core/http/api';
import { Rol, Usuario } from '../../core/models/seguridad';
import { Permiso } from '../../core/permisos';
import { SucursalesService } from '../../core/services/catalogo.services';
import { RolesService, UsuariosService } from '../../core/services/seguridad.services';
import { BuscadorComponent, PaginadorComponent } from '../../shared/barra-listado.component';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { Listado } from '../../shared/listado';
import { PaginaFormulario, vacioANull } from '../../shared/pagina-formulario';
import { PaginaListado } from '../../shared/pagina-listado';
import { AlertaComponent, EncabezadoComponent, EstadoComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-usuarios',
  imports: [RouterLink, DatePipe, IconoComponent, BuscadorComponent, PaginadorComponent, AlertaComponent, EncabezadoComponent, EstadoComponent],
  template: `
    <div class="pagina">
      <app-encabezado titulo="Usuarios" subtitulo="Cuentas del sistema, sus roles y sus permisos sueltos.">
        <a class="btn" routerLink="nuevo"><app-icono nombre="mas" /> Nuevo usuario</a>
      </app-encabezado>
      <section class="tarjeta">
        <div class="barra">
          <app-buscador [listado]="listado" placeholder="Buscar por nombre, usuario, correo o rol" />
          <label class="casilla"><input type="checkbox" [checked]="!!listado.condicion()" (change)="alternarActivos()" /> Solo activos</label>
        </div>
        <app-alerta [mensaje]="listado.error()" />
        @if (listado.cargando()) { <p class="cargando">Cargando…</p> }
        @else if (listado.total() === 0) { <p class="vacio">No hay usuarios que coincidan.</p> }
        @else {
          <table class="tabla">
            <thead><tr><th>Usuario</th><th>Nombre</th><th>Correo</th><th>Roles</th><th>Último acceso</th><th>Estado</th><th></th></tr></thead>
            <tbody>
              @for (u of listado.visibles(); track u.idUsuario) {
                <tr>
                  <td data-etiqueta="Usuario"><strong class="mono">{{ u.username }}</strong></td>
                  <td data-etiqueta="Nombre">{{ u.nombre }} {{ u.apellido }}@if (u.sucursal) { <span class="texto-3"> · {{ u.sucursal }}</span> }</td>
                  <td data-etiqueta="Correo" class="texto-2">{{ u.email }}</td>
                  <td data-etiqueta="Roles"><span class="insignias">@for (r of u.roles; track r) { <span class="insignia insignia--primaria">{{ r }}</span> } @empty { <span class="texto-3">Sin roles</span> }</span></td>
                  <td data-etiqueta="Último acceso" class="texto-2">{{ u.ultimoAcceso ? (u.ultimoAcceso | date: 'dd/MM/yyyy HH:mm') : 'Nunca' }}</td>
                  <td data-etiqueta="Estado">
                    <app-estado [activo]="u.activo" />
                    @if (u.bloqueadoHasta) {
                      <span class="insignia insignia--peligro" title="Bloqueado por intentos fallidos de inicio de sesión">Bloqueado hasta {{ u.bloqueadoHasta | date: 'HH:mm' }}</span>
                    }
                  </td>
                  <td class="acciones">
                    @if (u.bloqueadoHasta) {
                      <button type="button" class="btn btn--icono" (click)="desbloquear(u)" aria-label="Desbloquear" title="Desbloquear"><app-icono nombre="candado" /></button>
                    }
                    <a class="btn btn--icono" [routerLink]="[u.idUsuario, 'accesos']" aria-label="Permisos sueltos" title="Conceder o revocar permisos"><app-icono nombre="llave" /></a>
                    <a class="btn btn--icono" [routerLink]="[u.idUsuario, 'editar']" aria-label="Editar" title="Editar"><app-icono nombre="editar" /></a>
                    @if (u.activo && u.idUsuario !== yo) {
                      <button type="button" class="btn btn--icono btn--peligro-texto" (click)="desactivar(u)" aria-label="Desactivar" title="Desactivar"><app-icono nombre="borrar" /></button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        }
        <app-paginador [listado]="listado" />
      </section>
    </div>`,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class UsuariosComponent extends PaginaListado<Usuario> {
  private readonly usuarios = inject(UsuariosService);
  protected readonly yo = inject(AuthService).usuario()?.idUsuario;
  protected readonly listado = new Listado<Usuario>(u => [u.username, u.nombre, u.apellido, u.email, u.ci, u.sucursal, ...u.roles]);
  protected fuente = () => this.usuarios.listar();

  constructor() { super(); this.recargar(); }

  protected alternarActivos(): void {
    this.listado.condicion.set(this.listado.condicion() ? null : u => u.activo);
    this.listado.pagina.set(1);
  }

  protected desbloquear(u: Usuario): void {
    void this.confirmarYEjecutar('Desbloquear usuario', `${u.username} podrá volver a iniciar sesión de inmediato.`,
      'Desbloquear', () => this.usuarios.desbloquear(u.idUsuario), `${u.username} desbloqueado.`);
  }

  protected desactivar(u: Usuario): void {
    void this.confirmarYEjecutar('Desactivar usuario', `${u.username} ya no podrá iniciar sesión. Sus datos se conservan y se puede reactivar editándolo.`,
      'Desactivar', () => this.usuarios.desactivar(u.idUsuario), `${u.username} desactivado.`);
  }
}

function clavesIguales(g: AbstractControl): ValidationErrors | null {
  const { password, confirmacion } = g.value;
  return password && confirmacion && password !== confirmacion ? { distintas: 'Las contraseñas no coinciden.' } : null;
}

@Component({
  selector: 'app-usuario-form',
  imports: [ReactiveFormsModule, RouterLink, ErrorCampoComponent, AlertaComponent, EncabezadoComponent, IconoComponent],
  template: `
    <div class="pagina">
      <app-encabezado [titulo]="esEdicion ? 'Editar usuario' : 'Nuevo usuario'">
        @if (esEdicion) { <a class="btn btn--secundario" [routerLink]="['/seguridad/usuarios', id, 'accesos']"><app-icono nombre="llave" /> Permisos sueltos</a> }
      </app-encabezado>

      <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="form" (ngSubmit)="guardar()" novalidate>
        <app-alerta [mensaje]="error()" />
        <div class="rejilla">
          <label class="campo"><span>Nombre</span><input formControlName="nombre" maxlength="100" /><app-error-campo [control]="form.controls.nombre" /></label>
          <label class="campo"><span>Apellido</span><input formControlName="apellido" maxlength="100" /><app-error-campo [control]="form.controls.apellido" /></label>
          <label class="campo"><span>CI <span class="opcional">(opcional)</span></span><input formControlName="ci" maxlength="20" /><app-error-campo [control]="form.controls.ci" /></label>
          <label class="campo"><span>Correo electrónico</span><input type="email" formControlName="email" maxlength="150" autocomplete="off" /><app-error-campo [control]="form.controls.email" /></label>
          <label class="campo"><span>Nombre de usuario</span><input formControlName="username" maxlength="50" autocomplete="off" class="mono" /><app-error-campo [control]="form.controls.username" /></label>
          <label class="campo"><span>Sucursal @if (!cobraEfectivo()) { <span class="opcional">(opcional)</span> }</span>
            <select formControlName="sucursal">
              <option value="">{{ cobraEfectivo() ? 'Seleccione…' : 'Sin sucursal' }}</option>
              @for (s of sucursales(); track s) { <option [value]="s">{{ s }}</option> }
            </select>
            @if (faltaSucursal()) {
              <small class="campo__error">Con estos roles cobra en efectivo en ventanilla: elija la sucursal donde vende.</small>
            } @else {
              <small class="campo__ayuda">Las sucursales se administran en Catálogo &gt; Sucursales.</small>
            }
          </label>
        </div>

        @if (!esEdicion) {
          <div class="rejilla" [formGroup]="form.controls.claves">
            <label class="campo"><span>Contraseña</span><input type="password" formControlName="password" autocomplete="new-password" /><app-error-campo [control]="form.controls.claves.controls.password" /></label>
            <label class="campo"><span>Repita la contraseña</span><input type="password" formControlName="confirmacion" autocomplete="new-password" />
              @if (form.controls.claves.errors?.['distintas'] && form.controls.claves.controls.confirmacion.touched) { <small class="campo__error">{{ form.controls.claves.errors?.['distintas'] }}</small> }
            </label>
          </div>
        }

        <fieldset>
          <legend>Roles</legend>
          <div class="lista-casillas">
            @for (r of roles(); track r.idRol) {
              <label class="casilla-tarjeta">
                <input type="checkbox" [checked]="seleccion().has(r.idRol)" (change)="alternarRol(r.idRol)" [disabled]="!r.activo" />
                <span><strong>{{ r.nombre }}</strong><small>{{ r.descripcion }} · {{ r.permisos.length }} permisos{{ r.activo ? '' : ' · inactivo' }}</small></span>
              </label>
            }
          </div>
        </fieldset>

        @if (esEdicion) {
          <label class="casilla"><input type="checkbox" formControlName="activo" /> Usuario activo (puede iniciar sesión)</label>
        }
        <div class="pie-formulario">
          <a class="btn btn--secundario" routerLink="/seguridad/usuarios">Cancelar</a>
          <button class="btn" [disabled]="guardando() || cargando()">{{ guardando() ? 'Guardando…' : 'Guardar' }}</button>
        </div>
      </form>

      @if (esEdicion) {
        <form class="tarjeta tarjeta__cuerpo formulario" [formGroup]="cambio" (ngSubmit)="cambiarPassword()" novalidate>
          <h2>Cambiar contraseña</h2>
          <app-alerta [mensaje]="errorClave()" />
          <div class="rejilla">
            <label class="campo"><span>Nueva contraseña</span><input type="password" formControlName="password" autocomplete="new-password" /><app-error-campo [control]="cambio.controls.password" /></label>
            <label class="campo"><span>Repita la contraseña</span><input type="password" formControlName="confirmacion" autocomplete="new-password" />
              @if (cambio.errors?.['distintas'] && cambio.controls.confirmacion.touched) { <small class="campo__error">{{ cambio.errors?.['distintas'] }}</small> }
            </label>
          </div>
          <div class="pie-formulario"><button class="btn btn--secundario" [disabled]="guardandoClave()">{{ guardandoClave() ? 'Cambiando…' : 'Cambiar contraseña' }}</button></div>
        </form>
      }
    </div>`
})
export class UsuarioFormComponent extends PaginaFormulario {
  private readonly usuarios = inject(UsuariosService);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly roles = signal<Rol[]>([]);
  /** Sucursales activas del catálogo (más la actual del usuario, si se desactivó). */
  protected readonly sucursales = signal<string[]>([]);
  protected readonly seleccion = signal(new Set<number>());
  /** Algún rol elegido da VENTAS_EFECTIVO: entonces la sucursal es obligatoria (sin ella Ventas no cobra). */
  protected readonly cobraEfectivo = computed(() =>
    this.roles().some(r => this.seleccion().has(r.idRol) && r.permisos.some(p => p.codigo === Permiso.VentasEfectivo)));
  private readonly sucursalElegida = signal('');
  protected readonly faltaSucursal = computed(() => this.cobraEfectivo() && !this.sucursalElegida() && this.intentoGuardar());
  private readonly intentoGuardar = signal(false);
  private rolesOriginales = new Set<string>();

  protected readonly form = this.fb.group({
    nombre: ['', [Validators.required, Validators.maxLength(100)]],
    apellido: ['', [Validators.required, Validators.maxLength(100)]],
    ci: ['', Validators.maxLength(20)],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
    username: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(50)]],
    sucursal: ['', Validators.maxLength(80)],
    activo: [true],
    claves: this.fb.group({
      password: ['', [Validators.required, Validators.minLength(6), Validators.maxLength(100)]],
      confirmacion: ['', Validators.required]
    }, { validators: clavesIguales })
  });

  protected readonly cambio = this.fb.group({
    password: ['', [Validators.required, Validators.minLength(6), Validators.maxLength(100)]],
    confirmacion: ['', Validators.required]
  }, { validators: clavesIguales });
  protected readonly guardandoClave = signal(false);
  protected readonly errorClave = signal<string | null>(null);

  constructor() {
    super();
    if (this.esEdicion) this.form.controls.claves.disable(); // la contraseña se cambia aparte
    this.form.controls.sucursal.valueChanges.subscribe(v => this.sucursalElegida.set(v));
    this.cargar(forkJoin([inject(RolesService).listar(), this.id ? this.usuarios.obtener(this.id) : of(null), inject(SucursalesService).activas()]), ([roles, u, activas]) => {
      this.roles.set(roles);
      const nombres = activas.map(x => x.nombre);
      if (u?.sucursal && !nombres.includes(u.sucursal)) nombres.push(u.sucursal);
      this.sucursales.set(nombres.sort((a, b) => a.localeCompare(b)));
      if (u) {
        this.form.patchValue({ ...u, ci: u.ci ?? '', sucursal: u.sucursal ?? '' });
        this.rolesOriginales = new Set(u.roles);
        this.seleccion.set(new Set(roles.filter(r => u.roles.includes(r.nombre)).map(r => r.idRol)));
      }
    });
  }

  protected alternarRol(id: number): void {
    const s = new Set(this.seleccion());
    if (!s.delete(id)) s.add(id);
    this.seleccion.set(s);
  }

  protected guardar(): void {
    this.intentoGuardar.set(true);
    if (this.cobraEfectivo() && !this.form.controls.sucursal.value) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    const datos = { nombre: v.nombre.trim(), apellido: v.apellido.trim(), ci: vacioANull(v.ci), email: v.email.trim(), username: v.username.trim(),
      sucursal: vacioANull(v.sucursal) };
    const idRoles = [...this.seleccion()];

    if (!this.id) {
      this.enviar(this.form, () => this.usuarios.crear({ ...datos, password: v.claves.password, idRoles }),
        u => this.volver('/seguridad/usuarios', `Usuario ${u.username} creado.`));
      return;
    }
    const id = this.id;
    const nombresElegidos = new Set(this.roles().filter(r => this.seleccion().has(r.idRol)).map(r => r.nombre));
    const rolesCambiaron = nombresElegidos.size !== this.rolesOriginales.size || [...nombresElegidos].some(n => !this.rolesOriginales.has(n));
    this.enviar(this.form,
      () => this.usuarios.actualizar(id, { ...datos, activo: v.activo }).pipe(
        switchMap(u => rolesCambiaron ? this.usuarios.asignarRoles(id, idRoles) : of(u))),
      u => this.volver('/seguridad/usuarios', `Usuario ${u.username} guardado.`));
  }

  protected cambiarPassword(): void {
    this.cambio.markAllAsTouched();
    if (this.cambio.invalid || !this.id) return;
    this.errorClave.set(null);
    this.guardandoClave.set(true);
    this.usuarios.cambiarPassword(this.id, this.cambio.getRawValue().password).pipe(finalize(() => this.guardandoClave.set(false))).subscribe({
      next: () => { this.cambio.reset(); this.notif.exito('Contraseña cambiada.'); },
      error: e => this.errorClave.set(mensajeDeError(e))
    });
  }
}
