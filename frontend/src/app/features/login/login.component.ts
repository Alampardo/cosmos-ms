import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { api, mensajeDeError } from '../../core/http/api';
import { Viaje } from '../../core/models/ventas';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { AlertaComponent } from '../../shared/ui.components';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, ErrorCampoComponent, AlertaComponent, IconoComponent, DatePipe, DecimalPipe],
  template: `
    <div class="login">
      <section class="login__panel">
        <div class="login__marca">
          <span class="login__logo" aria-hidden="true">
            <svg viewBox="0 0 32 32"><circle cx="16" cy="16" r="6" /><ellipse cx="16" cy="16" rx="14" ry="5.5" transform="rotate(-24 16 16)" /></svg>
          </span>
          <div><strong>Flota Cosmos</strong><small>Transporte interdepartamental</small></div>
        </div>

        <h1>Iniciar sesión</h1>
        <p class="texto-2">Ingrese con su usuario o correo electrónico.</p>

        @if (motivo === 'expirada') {
          <app-alerta tipo="info" mensaje="Su sesión expiró. Vuelva a iniciar sesión para continuar." />
        }
        <app-alerta [mensaje]="error()" />

        <form class="formulario" [formGroup]="form" (ngSubmit)="entrar()" novalidate>
          <label class="campo">
            <span>Usuario o correo</span>
            <input formControlName="usuario" autocomplete="username" autofocus />
            <app-error-campo [control]="form.controls.usuario" />
          </label>
          <label class="campo">
            <span>Contraseña</span>
            <div class="clave">
              <input formControlName="password" [type]="ver() ? 'text' : 'password'" autocomplete="current-password" />
              <button type="button" class="btn btn--icono btn--fantasma" (click)="ver.set(!ver())"
                      [attr.aria-label]="ver() ? 'Ocultar contraseña' : 'Mostrar contraseña'"><app-icono nombre="ojo" /></button>
            </div>
            <app-error-campo [control]="form.controls.password" />
          </label>
          <button class="btn login__boton" [disabled]="enviando()">
            {{ enviando() ? 'Ingresando…' : 'Ingresar' }}
          </button>
        </form>
      </section>
      <section class="login__arte" aria-labelledby="titulo-salidas">
        <div class="salidas">
          <h2 id="titulo-salidas">Próximas salidas</h2>
          <p class="salidas__ayuda">Elija una salida y compre su pasaje sin crear cuenta: asiento, datos del pasajero y pago con QR.</p>
          @if (motivo === 'invitado-expirada') {
            <p class="salidas__aviso" role="status">El tiempo para completar la compra terminó. Elija la salida otra vez.</p>
          }
          @if (errorSalidas()) {
            <p class="salidas__aviso" role="alert">{{ errorSalidas() }}</p>
          }
          @if (salidas(); as lista) {
            @if (lista.length) {
              <ul class="salidas__lista">
                @for (v of lista; track v.idViaje) {
                  <li>
                    <button type="button" class="salida" (click)="comprar(v)" [disabled]="!v.asientosLibres || entrandoA() !== null"
                            [attr.aria-label]="'Comprar pasaje de ' + v.origen + ' a ' + v.destino + ', ' + (v.fechaHoraSalida | date: 'EEEE d MMMM, HH:mm')">
                      <span class="salida__hora">
                        <strong>{{ v.fechaHoraSalida | date: 'HH:mm' }}</strong>
                        <small>{{ v.fechaHoraSalida | date: 'EEE d MMM' }}</small>
                      </span>
                      <span class="salida__ruta">
                        <strong>{{ v.origen }} <span aria-hidden="true">→</span> {{ v.destino }}</strong>
                        <small>{{ v.tipoServicio }} · {{ v.asientosLibres ? v.asientosLibres + (v.asientosLibres === 1 ? ' asiento libre' : ' asientos libres') : 'Agotado' }}</small>
                      </span>
                      <span class="salida__precio">
                        @if (entrandoA() === v.idViaje) { <small>Abriendo…</small> }
                        @else if (v.precio !== null) { <strong>Bs {{ v.precio | number: '1.2-2' }}</strong> }
                        <app-icono nombre="derecha" />
                      </span>
                    </button>
                  </li>
                }
              </ul>
            } @else {
              <p class="salidas__vacio">No hay salidas programadas por ahora.</p>
            }
          } @else if (!errorSalidas()) {
            <p class="salidas__vacio">Cargando salidas…</p>
          }
        </div>
      </section>
    </div>`,
  styles: `
    .login { min-height: 100vh; display: grid; grid-template-columns: minmax(340px, 480px) 1fr; background: var(--c-superficie); }
    .login__panel { padding: clamp(1.5rem, 6vw, 3.5rem); display: flex; flex-direction: column; justify-content: center; gap: 1rem; }
    .login__marca { display: flex; align-items: center; gap: .75rem; margin-bottom: 1.5rem;
      strong { display: block; font-size: 1.1rem; } small { color: var(--c-texto-2); } }
    .login__logo { width: 42px; height: 42px; border-radius: 11px; display: grid; place-items: center; background: linear-gradient(135deg, #5557e0, #3d3fbf);
      svg { width: 28px; height: 28px; fill: none; stroke: #fff; stroke-width: 1.8; } circle { fill: var(--c-acento); stroke: none; } }
    h1 { font-size: 1.7rem; }
    p { margin: -.5rem 0 .5rem; }
    .clave { position: relative; display: flex;
      input { padding-right: 2.6rem !important; }
      button { position: absolute; right: 3px; top: 3px; } }
    .login__boton { min-height: 44px; margin-top: .25rem; }
    .login__arte {
      background:
        radial-gradient(circle at 94% 7%, rgba(242, 165, 65, .9) 0 4%, transparent 4.3%),
        radial-gradient(ellipse at 94% 7%, transparent 0 18%, rgba(255, 255, 255, .12) 18.2% 18.7%, transparent 19%),
        radial-gradient(ellipse at 94% 7%, transparent 0 32%, rgba(255, 255, 255, .07) 32.2% 32.6%, transparent 33%),
        linear-gradient(150deg, #23266b 0%, #171a35 70%);
      display: flex; align-items: center; justify-content: center; padding: clamp(1.5rem, 5vw, 3rem); color: #d9dbf0; }
    .salidas { width: 100%; max-width: 560px; display: grid; gap: .75rem;
      h2 { color: #fff; font-size: 1.4rem; margin: 0; }
      p { margin: 0; } }
    .salidas__ayuda { color: #c3c6e6; line-height: 1.5; }
    .salidas__aviso { background: rgba(242, 165, 65, .15); border: 1px solid rgba(242, 165, 65, .5); color: #ffe2b8; padding: .6rem .8rem; border-radius: 10px; }
    .salidas__vacio { color: #c3c6e6; padding: 1rem 0; }
    .salidas__lista { list-style: none; margin: .25rem 0 0; padding: 0; display: grid; gap: .5rem; max-height: min(62vh, 560px); overflow-y: auto; }
    .salida { width: 100%; display: grid; grid-template-columns: 4.5rem minmax(0, 1fr) auto; gap: .9rem; align-items: center; text-align: left;
      padding: .75rem .9rem; border-radius: 12px; border: 1px solid rgba(255, 255, 255, .12); background: rgba(255, 255, 255, .06);
      color: inherit; font: inherit; cursor: pointer; transition: background .15s, border-color .15s;
      strong { color: #fff; display: block; } small { color: #b7bade; display: block; font-size: .8rem; }
      &:hover:not(:disabled), &:focus-visible { background: rgba(255, 255, 255, .12); border-color: rgba(242, 165, 65, .7); }
      &:focus-visible { outline: 2px solid var(--c-acento); outline-offset: 2px; }
      &:disabled { cursor: default; opacity: .55; } }
    .salida__hora strong { font-size: 1.2rem; font-variant-numeric: tabular-nums; }
    .salida__hora small { text-transform: capitalize; }
    .salida__ruta strong { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .salida__precio { display: flex; align-items: center; gap: .4rem; white-space: nowrap; strong { color: var(--c-acento); } }
    @media (max-width: 820px) {
      .login { grid-template-columns: 1fr; }
      .login__arte { background: linear-gradient(150deg, #23266b 0%, #171a35 70%); }
      .salidas__lista { max-height: none; }
    }
    @media (max-width: 420px) {
      .salida { grid-template-columns: 3.6rem minmax(0, 1fr); }
      .salida__precio { grid-column: 2; }
      .salida__ruta strong { white-space: normal; }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class LoginComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly params = inject(ActivatedRoute).snapshot.queryParamMap;

  protected readonly motivo = this.params.get('motivo');
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly ver = signal(false);

  /** Próximas salidas (público, GET /api/salidas). null mientras carga. */
  protected readonly salidas = signal<Viaje[] | null>(null);
  protected readonly errorSalidas = signal<string | null>(null);
  /** Viaje que se está abriendo como invitado (deshabilita la lista mientras tanto). */
  protected readonly entrandoA = signal<number | null>(null);

  constructor() {
    inject(HttpClient).get<Viaje[]>(api('/api/salidas'), { params: { cantidad: 12 } }).subscribe({
      next: l => this.salidas.set(l),
      error: () => this.errorSalidas.set('No se pudieron cargar las salidas. Intente de nuevo en un momento.')
    });
  }

  /**
   * Compra sin cuenta: pide un token de invitado y va directo al plano de asientos de la salida.
   * Si ya hay una sesión de invitado vigente, la reutiliza (su reserva pendiente sigue siendo suya).
   */
  protected comprar(v: Viaje): void {
    const ir = () => void this.router.navigate(['/comprar/viajes', v.idViaje, 'asientos']);
    if (this.auth.esInvitado() && this.auth.token()) { ir(); return; }
    this.errorSalidas.set(null);
    this.entrandoA.set(v.idViaje);
    this.auth.entrarComoInvitado().subscribe({
      next: ir,
      error: e => {
        this.entrandoA.set(null);
        this.errorSalidas.set(mensajeDeError(e));
      }
    });
  }

  protected readonly form = inject(FormBuilder).nonNullable.group({
    usuario: ['', [Validators.required, Validators.maxLength(150)]],
    password: ['', [Validators.required, Validators.maxLength(100)]]
  });

  protected entrar(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid) return;
    this.error.set(null);
    this.enviando.set(true);
    const { usuario, password } = this.form.getRawValue();
    this.auth.login(usuario.trim(), password).subscribe({
      next: () => {
        const volver = this.params.get('volver');
        void this.router.navigateByUrl(volver && volver.startsWith('/') && !volver.startsWith('//') ? volver : '/');
      },
      error: e => {
        this.enviando.set(false);
        this.error.set(mensajeDeError(e));
      }
    });
  }
}
