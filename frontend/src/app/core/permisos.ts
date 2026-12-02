/**
 * Códigos de permiso que emite Cosmos.Seguridad en el claim "permiso" del JWT.
 * El menú y los guards de ruta deciden SOLO por estos códigos, nunca por el nombre del rol.
 */
export const Permiso = {
  SeguridadGestionar: 'SEGURIDAD_GESTIONAR',
  CatalogoVer: 'CATALOGO_VER',
  CatalogoGestionar: 'CATALOGO_GESTIONAR',
  ViajesProgramar: 'VIAJES_PROGRAMAR',
  VentasCrear: 'VENTAS_CREAR',
  VentasVer: 'VENTAS_VER',
  VentasAnular: 'VENTAS_ANULAR',
  VentasEfectivo: 'VENTAS_EFECTIVO',
  ClientesGestionar: 'CLIENTES_GESTIONAR',
  PagosRegistrar: 'PAGOS_REGISTRAR',
  PagosGestionar: 'PAGOS_GESTIONAR',
  ManifiestoVer: 'MANIFIESTO_VER',
  AbordajeVerificar: 'ABORDAJE_VERIFICAR',
  ReportesVer: 'REPORTES_VER'
} as const;

export type CodigoPermiso = (typeof Permiso)[keyof typeof Permiso];
