import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { AbstractControl, FormArray, FormBuilder, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, debounceTime, distinctUntilChanged, filter, finalize, map, of, switchMap, tap } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { mensajeDeError } from '../../core/http/api';
import { ClienteFicha, CrearReserva } from '../../core/models/ventas';
import { Permiso } from '../../core/permisos';
import { ClientesService, ReservasService } from '../../core/services/ventas.services';
import { ErrorCampoComponent } from '../../shared/error-campo.component';
import { IconoComponent } from '../../shared/icono.component';
import { vacioANull } from '../../shared/pagina-formulario';
import { AlertaComponent } from '../../shared/ui.components';
import { baseDe, CompraService, modoDe } from './compra.service';
import { hoyIso } from './buscar.component';

const DOCUMENTO = [Validators.required, Validators.maxLength(20), Validators.pattern(/^[A-Za-z0-9-]{4,20}$/)];
const NOMBRE = [Validators.required, Validators.maxLength(100)];

/** Un mismo pasajero no puede ocupar dos asientos del viaje (regla de Ventas). */
function documentosDistintos(arr: AbstractControl): ValidationErrors | null {
  const docs = (arr.value as { documento: string }[]).map(p => p.documento?.trim().toUpperCase()).filter(Boolean);
  const repetidos = docs.filter((d, i) => docs.indexOf(d) !== i);
  return repetidos.length ? { repetidos: `El documento ${repetidos[0]} está en más de un asiento: cada pasajero ocupa un solo asiento.` } : null;
}

/**
 * Datos de quien compra (cliente) y de quien viaja en cada asiento (pasajero), por separado: el
 * comprador puede no viajar. Al enviar se crea la reserva, que bloquea los asientos 15 minutos.
 */
@Component({
  selector: 'app-pasajeros',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, CurrencyPipe, ErrorCampoComponent, AlertaComponent, IconoComponent],
  template: `
    <div class="pagina">
      @if (compra; as c) {
        <a class="volver" [routerLink]="[base, 'viajes', c.viaje.idViaje, 'asientos']"><app-icono nombre="volver" [tamano]="16" /> Cambiar asientos</a>
        <header class="encabezado">
          <div>
            <h1>Datos de los pasajeros</h1>
            <p>{{ c.viaje.origen }} → {{ c.viaje.destino }} · {{ c.viaje.fechaHoraSalida | date: "EEE d MMM, HH:mm" }} ·
               asientos {{ numeros }}</p>
          </div>
        </header>

        <form class="formulario" [formGroup]="form" (ngSubmit)="reservar()" novalidate>
          <app-alerta [mensaje]="error()" />
          @if (asientoTomado()) {
            <p><a class="btn btn--secundario" [routerLink]="[base, 'viajes', c.viaje.idViaje, 'asientos']">Volver al plano y elegir otro asiento</a></p>
          }

          <section class="tarjeta tarjeta__cuerpo formulario" formGroupName="cliente">
            <div><h2>Comprador</h2><p class="texto-3">Quien paga. Puede no ser uno de los pasajeros.</p></div>
            <div class="rejilla">
              <label class="campo"><span>CI o NIT</span><input formControlName="documento" maxlength="20" autocomplete="off" /><app-error-campo [control]="cliente.controls['documento']" patron="Entre 4 y 20 letras, números o guiones." /></label>
              <label class="campo"><span>Nombres</span><input formControlName="nombres" maxlength="100" autocomplete="given-name" /><app-error-campo [control]="cliente.controls['nombres']" /></label>
              <label class="campo"><span>Apellidos</span><input formControlName="apellidos" maxlength="100" autocomplete="family-name" /><app-error-campo [control]="cliente.controls['apellidos']" /></label>
              <label class="campo"><span>Teléfono <span class="opcional">(opcional)</span></span><input type="tel" formControlName="telefono" maxlength="20" autocomplete="tel" /><app-error-campo [control]="cliente.controls['telefono']" /></label>
              <label class="campo"><span>Correo @if (!invitado) {<span class="opcional">(opcional)</span>}</span><input type="email" formControlName="email" maxlength="150" autocomplete="email" /><app-error-campo [control]="cliente.controls['email']" /></label>
            </div>
            @if (clienteRegistrado(); as r) {
              <p class="registrado" role="status"><app-icono nombre="check" [tamano]="16" />
                Cliente registrado: {{ r.nombres }} {{ r.apellidos }} · {{ r.compras }} {{ r.compras === 1 ? 'compra' : 'compras' }}. Se completaron los datos que faltaban.</p>
            }
          </section>

          <label class="casilla copiar"><input type="checkbox" [checked]="compradorViaja()" (change)="alternarCompradorViaja()" />
            El comprador también viaja (en el asiento {{ c.asientos[0].numero }})</label>

          <div class="pasajeros" formArrayName="pasajeros">
            @for (p of pasajeros.controls; track $index; let i = $index) {
              <section class="tarjeta tarjeta__cuerpo formulario" [formGroupName]="i">
                <div class="pasajero__titulo">
                  <span class="chip-asiento">{{ c.asientos[i].numero }}</span>
                  <div><h2>Pasajero del asiento {{ c.asientos[i].numero }}</h2>
                    <p class="texto-3">{{ c.asientos[i].ubicacion === 'VENTANA' ? 'Ventana' : 'Pasillo' }} · piso {{ c.asientos[i].piso }}
                      @if (c.asientos[i].precio !== null) { · {{ c.asientos[i].precio | currency: 'BOB' : 'Bs ' : '1.0-2' }} }</p></div>
                </div>
                <div class="rejilla">
                  <label class="campo"><span>CI o pasaporte</span><input formControlName="documento" maxlength="20" autocomplete="off" /><app-error-campo [control]="grupo(i).controls['documento']" patron="Entre 4 y 20 letras, números o guiones." /></label>
                  <label class="campo"><span>Nombres</span><input formControlName="nombres" maxlength="100" /><app-error-campo [control]="grupo(i).controls['nombres']" /></label>
                  <label class="campo"><span>Apellidos</span><input formControlName="apellidos" maxlength="100" /><app-error-campo [control]="grupo(i).controls['apellidos']" /></label>
                  <label class="campo"><span>Fecha de nacimiento <span class="opcional">(opcional)</span></span><input type="date" formControlName="fechaNacimiento" [max]="hoy" /></label>
                  <label class="campo"><span>Teléfono <span class="opcional">(opcional)</span></span><input type="tel" formControlName="telefono" maxlength="20" /></label>
                </div>
              </section>
            }
          </div>
          @if (pasajeros.errors?.['repetidos'] && pasajeros.touched) { <app-alerta [mensaje]="pasajeros.errors?.['repetidos']" /> }

          <div class="tarjeta tarjeta__cuerpo pie">
            <div><span class="texto-2">Total estimado</span><strong>{{ total | currency: 'BOB' : 'Bs ' : '1.2-2' }}</strong></div>
            <button class="btn reservar" [disabled]="enviando()">
              {{ enviando() ? 'Reservando…' : modo === 'ventanilla' ? 'Reservar y pasar al cobro' : 'Reservar y pagar' }}
            </button>
          </div>
          <p class="texto-3 nota">Al reservar, los asientos quedan bloqueados 15 minutos a su nombre mientras completa el pago.</p>
        </form>
      } @else {
        <div class="tarjeta vacio">No hay asientos elegidos. <a [routerLink]="[base]">Buscar un viaje</a></div>
      }
    </div>`,
  styles: `
    .volver { display: inline-flex; align-items: center; gap: .35rem; text-decoration: none; font-weight: 600; font-size: .9rem; }
    .pasajeros { display: grid; gap: 1rem; }
    h2 { margin: 0; } section p { margin: .15rem 0 0; }
    .pasajero__titulo { display: flex; gap: .75rem; align-items: center; }
    .chip-asiento { width: 38px; height: 38px; display: grid; place-items: center; border-radius: 10px 10px 6px 6px; background: var(--c-primario); color: #fff; font-weight: 700; border-top: 5px solid #2a2c94; flex: none; }
    .copiar { padding: .2rem .25rem; }
    .pie { display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 1rem;
      strong { display: block; font-size: 1.5rem; color: var(--c-primario); } }
    .reservar { min-height: 46px; padding: 0 1.6rem; }
    .nota { margin: 0; text-align: right; }
    .registrado { display: flex; align-items: center; gap: .4rem; margin: 0; font-size: .88rem; color: var(--c-ok); }
    @media (max-width: 600px) { .reservar { width: 100%; } .nota { text-align: left; } }`,
  changeDetection: ChangeDetectionStrategy.Default
})
export class PasajerosComponent {
  private readonly reservas = inject(ReservasService);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly modo = modoDe(this.ruta);
  protected readonly base = baseDe(this.modo);
  protected readonly hoy = hoyIso();
  /** Sin cuenta, el correo es obligatorio: es el único contacto con el comprador (lo exige Ventas). */
  protected readonly invitado = inject(AuthService).esInvitado();
  protected readonly compra = inject(CompraService).de(Number(this.ruta.snapshot.paramMap.get('idViaje')));
  protected readonly numeros = this.compra?.asientos.map(a => a.numero).join(', ') ?? '';
  protected readonly total = this.compra?.asientos.reduce((s, a) => s + (a.precio ?? 0), 0) ?? 0;

  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly asientoTomado = signal(false);
  protected readonly compradorViaja = signal(false);

  protected readonly form = this.fb.group({
    cliente: this.fb.group({
      documento: ['', DOCUMENTO], nombres: ['', NOMBRE], apellidos: ['', NOMBRE],
      telefono: ['', Validators.maxLength(20)], email: ['', [Validators.email, Validators.maxLength(150), ...(this.invitado ? [Validators.required] : [])]]
    }),
    pasajeros: this.fb.array(
      (this.compra?.asientos ?? []).map(() => this.fb.group({
        documento: ['', DOCUMENTO], nombres: ['', NOMBRE], apellidos: ['', NOMBRE],
        fechaNacimiento: [''], telefono: ['', Validators.maxLength(20)]
      })), { validators: documentosDistintos })
  });

  protected get cliente() { return this.form.controls.cliente as FormGroup; }
  protected get pasajeros() { return this.form.controls.pasajeros as FormArray; }
  protected grupo(i: number) { return this.pasajeros.at(i) as FormGroup; }

  /** Cliente ya registrado con el documento escrito (solo con CLIENTES_GESTIONAR, p. ej. en ventanilla). */
  protected readonly clienteRegistrado = signal<ClienteFicha | null>(null);

  constructor() {
    // Mientras "el comprador también viaja" esté marcado, el primer pasajero copia sus datos.
    this.form.controls.cliente.valueChanges.subscribe(() => { if (this.compradorViaja()) this.copiarComprador(); });

    // Con CLIENTES_GESTIONAR, al escribir el CI o NIT de un cliente ya registrado se completan sus datos vacíos.
    // Un pasajero no tiene el permiso: no puede consultar los datos de otros compradores.
    if (inject(AuthService).tiene(Permiso.ClientesGestionar)) {
      const clientes = inject(ClientesService);
      const documento = this.form.controls.cliente.controls.documento;
      documento.valueChanges.pipe(
        debounceTime(400),
        map(d => d.trim().toUpperCase()),
        distinctUntilChanged(),
        tap(() => this.clienteRegistrado.set(null)),
        filter(() => documento.valid),
        switchMap(d => clientes.porDocumento(d).pipe(catchError(() => of(null)))),
        takeUntilDestroyed()
      ).subscribe(c => {
        this.clienteRegistrado.set(c);
        if (c) this.completarCliente(c);
      });
    }
  }

  /** Completa solo los campos vacíos: no pisa lo que el vendedor ya escribió. */
  private completarCliente(c: ClienteFicha): void {
    const actual = this.form.controls.cliente.getRawValue();
    this.form.controls.cliente.patchValue({
      nombres: actual.nombres.trim() || c.nombres,
      apellidos: actual.apellidos.trim() || c.apellidos,
      telefono: actual.telefono.trim() || (c.telefono ?? ''),
      email: actual.email.trim() || (c.email ?? '')
    });
  }

  protected alternarCompradorViaja(): void {
    this.compradorViaja.set(!this.compradorViaja());
    if (this.compradorViaja()) this.copiarComprador();
  }

  private copiarComprador(): void {
    const c = this.form.controls.cliente.getRawValue();
    this.grupo(0).patchValue({ documento: c.documento, nombres: c.nombres, apellidos: c.apellidos, telefono: c.telefono });
  }

  protected reservar(): void {
    if (!this.compra) return;
    this.form.markAllAsTouched();
    if (this.form.invalid) { this.error.set('Revise los datos marcados en rojo.'); return; }

    const v = this.form.getRawValue();
    const dto: CrearReserva = {
      idViaje: this.compra.viaje.idViaje,
      cliente: { documento: v.cliente.documento.trim(), nombres: v.cliente.nombres.trim(), apellidos: v.cliente.apellidos.trim(),
                 telefono: vacioANull(v.cliente.telefono), email: vacioANull(v.cliente.email) },
      asientos: this.compra.asientos.map((a, i) => {
        const p = v.pasajeros[i];
        return { numero: a.numero, pasajero: { documento: p.documento.trim(), nombres: p.nombres.trim(), apellidos: p.apellidos.trim(),
                 fechaNacimiento: p.fechaNacimiento || null, telefono: vacioANull(p.telefono) } };
      })
    };

    this.error.set(null);
    this.asientoTomado.set(false);
    this.enviando.set(true);
    this.reservas.crear(dto).pipe(finalize(() => this.enviando.set(false))).subscribe({
      next: r => void this.router.navigate([this.base, 'reservas', r.idReserva, this.modo === 'ventanilla' ? 'cobro' : 'pago']),
      error: e => {
        this.error.set(mensajeDeError(e)); // p. ej. "El asiento 7 ya está reservado." (otro llegó primero)
        this.asientoTomado.set(/asiento/i.test(this.error() ?? '') && /reservado|vendido/i.test(this.error() ?? ''));
      }
    });
  }
}
