import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { map, Observable } from 'rxjs';
import { api } from '../http/api';
import { LoginRespuesta } from '../models/seguridad';
import { comoLista, leerClaims } from './jwt';

export interface Sesion {
  token: string;
  /** Vencimiento del token en ms (epoch). */
  expira: number;
  idUsuario: number;
  username: string;
  nombre: string;
  email: string;
  roles: string[];
  /** Permisos tal como vienen en el token. Menú y guards se basan solo en esto. */
  permisos: string[];
  /** Sucursal donde vende en ventanilla (claim "sucursal"); null si no tiene. */
  sucursal: string | null;
}

export const RolInvitado = 'INVITADO';

export type MotivoCierre = 'manual' | 'expirada';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private static readonly Clave = 'cosmos.sesion';
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly sesion = signal<Sesion | null>(null);
  private temporizador?: ReturnType<typeof setTimeout>;

  readonly usuario = this.sesion.asReadonly();
  readonly autenticado = computed(() => this.sesion() !== null);
  readonly permisos = computed(() => new Set(this.sesion()?.permisos ?? []));
  /** Compra sin cuenta: token corto de Seguridad con rol INVITADO (solo reservar y pagar con QR). */
  readonly esInvitado = computed(() => this.sesion()?.roles.includes(RolInvitado) ?? false);

  constructor() {
    this.restaurar();
  }

  login(usuario: string, password: string): Observable<Sesion> {
    return this.http.post<LoginRespuesta>(api('/api/auth/login'), { usuario, password }).pipe(
      map(r => {
        const sesion = this.desdeToken(r.token);
        if (!sesion) throw new Error('El servidor devolvió un token ilegible.');
        this.guardar(sesion);
        return sesion;
      })
    );
  }

  /** Pide a Seguridad un token de invitado para comprar sin iniciar sesión. */
  entrarComoInvitado(): Observable<Sesion> {
    return this.http.post<{ token: string }>(api('/api/auth/invitado'), {}).pipe(
      map(r => {
        const sesion = this.desdeToken(r.token);
        if (!sesion) throw new Error('El servidor devolvió un token ilegible.');
        this.guardar(sesion);
        return sesion;
      })
    );
  }

  /** Token vigente, o null si no hay sesión o ya venció. */
  token(): string | null {
    const s = this.sesion();
    if (!s) return null;
    if (Date.now() >= s.expira) {
      this.cerrarSesion('expirada');
      return null;
    }
    return s.token;
  }

  tiene(permiso: string | undefined | null): boolean {
    return !permiso || this.permisos().has(permiso);
  }

  cerrarSesion(motivo: MotivoCierre = 'manual'): void {
    const invitado = this.sesion()?.roles.includes(RolInvitado);
    clearTimeout(this.temporizador);
    this.sesion.set(null);
    try { localStorage.removeItem(AuthService.Clave); } catch { /* almacenamiento bloqueado */ }
    const queryParams = motivo === 'expirada' && !invitado
      ? { motivo, volver: this.router.url.startsWith('/login') ? null : this.router.url }
      : motivo === 'expirada' ? { motivo: 'invitado-expirada' } : {};
    void this.router.navigate(['/login'], { queryParams });
  }

  private desdeToken(token: string): Sesion | null {
    const c = leerClaims(token);
    if (!c) return null;
    return {
      token,
      expira: c.exp * 1000,
      idUsuario: Number(c.sub),
      username: c.username ?? '',
      nombre: c.nombre ?? c.username ?? '',
      email: c.email ?? '',
      roles: comoLista(c.role),
      permisos: comoLista(c.permiso),
      sucursal: c.sucursal || null
    };
  }

  private guardar(sesion: Sesion): void {
    this.sesion.set(sesion);
    try { localStorage.setItem(AuthService.Clave, sesion.token); } catch { /* sin persistencia */ }
    this.programarVencimiento(sesion);
  }

  private restaurar(): void {
    let token: string | null = null;
    try { token = localStorage.getItem(AuthService.Clave); } catch { /* sin persistencia */ }
    const sesion = token ? this.desdeToken(token) : null;
    if (sesion && sesion.expira > Date.now()) {
      this.sesion.set(sesion);
      this.programarVencimiento(sesion);
    } else if (token) {
      try { localStorage.removeItem(AuthService.Clave); } catch { /* nada */ }
    }
  }

  /** Cierra la sesión justo cuando vence el token, aunque el usuario no haga ninguna petición. */
  private programarVencimiento(sesion: Sesion): void {
    clearTimeout(this.temporizador);
    const faltan = sesion.expira - Date.now();
    if (faltan < 2_147_000_000) this.temporizador = setTimeout(() => this.cerrarSesion('expirada'), Math.max(0, faltan));
  }
}
