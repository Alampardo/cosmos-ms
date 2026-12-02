/** Claims que emite Cosmos.Seguridad (MapInboundClaims = false: nombres cortos). */
export interface ClaimsCosmos {
  sub: string;
  email?: string;
  username?: string;
  nombre?: string;
  /** Uno o varios roles: el JWT usa un string si hay uno solo y un arreglo si hay varios. */
  role?: string | string[];
  /** Igual que role: string o arreglo de códigos de permiso. */
  permiso?: string | string[];
  /** Sucursal donde vende en ventanilla (solo si el usuario tiene una). */
  sucursal?: string;
  /** Vencimiento, en segundos desde 1970 (UTC). */
  exp: number;
}

/**
 * Lee el payload del JWT. NO verifica la firma (eso lo hacen el gateway y cada servicio):
 * aquí solo se usa para armar el menú y los guards, que son comodidad de interfaz, no seguridad.
 */
export function leerClaims(token: string): ClaimsCosmos | null {
  const partes = token.split('.');
  if (partes.length !== 3) return null;
  try {
    const base64 = partes[1].replace(/-/g, '+').replace(/_/g, '/');
    const relleno = base64.padEnd(base64.length + ((4 - (base64.length % 4)) % 4), '=');
    const bytes = Uint8Array.from(atob(relleno), c => c.charCodeAt(0));
    const claims = JSON.parse(new TextDecoder().decode(bytes)) as ClaimsCosmos;
    return typeof claims.exp === 'number' ? claims : null;
  } catch {
    return null;
  }
}

export const comoLista = (v: string | string[] | undefined): string[] => (v === undefined ? [] : Array.isArray(v) ? v : [v]);
