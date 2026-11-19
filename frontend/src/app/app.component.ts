import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { AvisosComponent, DialogoConfirmacionComponent } from './shared/ui.components';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, AvisosComponent, DialogoConfirmacionComponent],
  template: `
    <router-outlet />
    <app-avisos />
    <app-dialogo-confirmacion />`
})
export class AppComponent {}
