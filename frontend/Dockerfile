# Frontend Angular. Contexto de construcción: la carpeta frontend/.
# Etapa 1: compilación con Node. Etapa 2: solo los archivos estáticos servidos por Nginx.

FROM node:22-alpine AS compilacion
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npx ng build --configuration production

FROM nginx:1.27-alpine AS ejecucion
COPY nginx/default.conf /etc/nginx/conf.d/default.conf
# Al arrancar, Nginx ejecuta /docker-entrypoint.d/*.sh: este escribe config.json con COSMOS_API_URL.
# Así la MISMA imagen sirve en local y en un servidor, sin recompilar.
COPY --chmod=755 nginx/40-cosmos-config.sh /docker-entrypoint.d/40-cosmos-config.sh
COPY --from=compilacion /app/dist/frontend/browser /usr/share/nginx/html
EXPOSE 80
HEALTHCHECK --interval=10s --timeout=3s --retries=5 CMD wget -q -O /dev/null http://127.0.0.1/config.json || exit 1
