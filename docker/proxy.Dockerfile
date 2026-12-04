# Imagen del proxy de entrada: nginx con la configuración comentada de docker/proxy/nginx.conf. Construir desde la raíz:
#   docker build -f docker/proxy.Dockerfile -t hotel-proxy:dev .
FROM nginxinc/nginx-unprivileged:alpine
COPY docker/proxy/nginx.conf /etc/nginx/conf.d/default.conf
# Valida la sintaxis al construir: una configuración rota no llega a arrancar
RUN nginx -t
EXPOSE 8080
