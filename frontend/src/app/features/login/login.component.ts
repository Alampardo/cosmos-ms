import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { mensajeDeError } from '../../core/http/api';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { AlertaComponent } from '../../shared/ui.components';
import { SalidasPublicasComponent } from './salidas-publicas.component';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule, ErrorCampoComponent, AlertaComponent, IconoComponent, SalidasPublicasComponent],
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
        <app-salidas-publicas [vencida]="motivo === 'invitado-expirada'" />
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
    @media (max-width: 820px) {
      .login { grid-template-columns: 1fr; }
      .login__arte { background: linear-gradient(150deg, #23266b 0%, #171a35 70%); }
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
