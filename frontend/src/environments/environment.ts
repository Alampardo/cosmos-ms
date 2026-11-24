/**
 * ÚNICA dirección del backend: el API Gateway (Cosmos.Gateway, Ocelot).
 * El frontend nunca habla directamente con un microservicio; todo pasa por aquí.
 *
 * El valor se lee al arrancar desde /config.json (ver cargarConfiguracion), así la MISMA imagen
 * compilada sirve en local y en un servidor: en Docker, Nginx escribe ese archivo a partir de la
 * variable COSMOS_API_URL. Con `ng serve` se usa public/config.json (http://localhost:5000).
 * Este objeto es la única fuente: los servicios lo leen en cada petición, nunca copian el valor.
 */
export const configuracion = {
  apiUrl: 'http://localhost:5000'
};

/** Lee /config.json antes de iniciar la aplicación. Si no está, queda el valor por defecto. */
export async function cargarConfiguracion(): Promise<void> {
  try {
    const r = await fetch('config.json', { cache: 'no-store' });
    if (!r.ok) return;
    const c = (await r.json()) as { apiUrl?: string };
    if (c.apiUrl) configuracion.apiUrl = c.apiUrl.replace(/\/+$/, '');
  } catch {
    /* sin config.json: valor por defecto */
  }
}
