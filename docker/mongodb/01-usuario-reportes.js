// Se ejecuta UNA sola vez, con el volumen de datos vacío (/docker-entrypoint-initdb.d, vía mongosh).
// Crea el usuario propio de Cosmos.Reportes con permisos SOLO sobre su base (igual que los usuarios por
// servicio de MariaDB). La clave viene de la variable REPORTES_MONGO_CLAVE (.env), no de este archivo.
const base = process.env.REPORTES_MONGO_BD || 'cosmos_reportes';
const clave = process.env.REPORTES_MONGO_CLAVE;
if (!clave) throw new Error('Falta REPORTES_MONGO_CLAVE');

const reportes = db.getSiblingDB(base);
reportes.createUser({ user: 'cosmos_reportes', pwd: clave, roles: [{ role: 'readWrite', db: base }] });
print(`cosmos: usuario cosmos_reportes -> ${base}`);
