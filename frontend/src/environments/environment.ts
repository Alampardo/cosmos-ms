/**
 * ÚNICA dirección del backend: el API Gateway (Cosmos.Gateway, Ocelot).
 * El frontend nunca habla directamente con un microservicio; todo pasa por aquí.
 */
export const API_URL = 'http://localhost:5000';
