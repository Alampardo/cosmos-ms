import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { AppComponent } from './app/app.component';
import { cargarConfiguracion } from './environments/environment';

// Primero la dirección del gateway (config.json), después la aplicación.
cargarConfiguracion()
  .then(() => bootstrapApplication(AppComponent, appConfig))
  .catch(err => console.error(err));
