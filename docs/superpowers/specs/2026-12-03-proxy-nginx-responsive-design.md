# Proxy inverso con nginx, acceso público por túnel y diseño responsive/adaptativo

Estado: aprobado por el equipo (la URL aleatoria del túnel es aceptable). Las decisiones marcadas «(mi decisión)» son propuestas del autor, no acuerdos del equipo.

## Intención y por qué

El profesor pidió: «nginx deberán mostrar su configuración de proxy reverso y yo debo poder acceder al dominio que hayan establecido, desde cualquier dispositivo, y deberá tener un diseño responsive y adaptive».
Hoy el sistema son 10 contenedores en 10 puertos de `localhost` (5001–5005 y 5173–5177) y cada front lleva `http://localhost:…` grabado al compilar. Desde otro dispositivo no funciona nada, ni siquiera el login. Además solo hay 2 reglas `@media` en todo el código, así que en un celular las tablas y la barra superior se desbordan.

Se quiere: una sola dirección pública, con un nginx de entrada cuya configuración se pueda enseñar, y pantallas que se vean bien en celular, tablet y escritorio.

## Metas

- Un único punto de entrada (nginx) que reparte por ruta a los 5 fronts, las 4 APIs y el hub de SignalR.
- Una URL pública HTTPS, gratuita, que funcione desde cualquier red y dispositivo, sin instalar nada en la máquina (túnel de Cloudflare como un servicio más del compose).
- `docker compose up` deja el sistema funcionando en local (`http://localhost:8080`); el túnel público se enciende a propósito con `docker compose --profile publico up -d` y su URL sale en un comando (mi decisión: así nadie publica el login en internet sin darse cuenta).
- El mismo build sirve para cualquier dominio (las URLs de los fronts son relativas).
- Cookie de sesión `Secure` cuando el navegador usa HTTPS, aunque las APIs reciban HTTP del proxy.
- Pantallas responsive (fluidas) y adaptativas (cambian de disposición según el tipo de dispositivo) en los 5 fronts.
- El archivo de configuración del proxy, comentado en español, es un entregable para mostrar al profesor.

## No-metas

- Dominio propio y estable, certificados propios o despliegue en un servidor en la nube.
- Acceso a Swagger por el proxy (sigue disponible en desarrollo local).
- Kubernetes (es la etapa siguiente).
- Rediseño de marca, modo oscuro, PWA o app nativa.
- ngrok.

## Anti-metas (fallo aunque «funcione»)

- Grabar el dominio del túnel al compilar las imágenes.
- Publicar los puertos de las APIs o de los fronts hacia fuera.
- Debilitar la cookie (`HttpOnly`, `SameSite=Lax`) o el CSRF (`X-Requested-With: hotel-ui`), o abrir CORS con comodín.
- Que el hub acepte cualquier `Origin`.
- Un celular donde haya que hacer scroll horizontal para usar una pantalla o donde un botón no se pueda pulsar.

## Restricciones y hechos encontrados

- Los 5 fronts son aplicaciones independientes, en la raíz (`/`), con `BrowserRouter` sin prefijo y sin `base` de Vite.
- Rutas de las APIs ya únicas por prefijo: `/api/auth` (auth); `/api/clientes` y `/api/reportes/clientes` (clientes); `/api/habitaciones`, `/api/habitaciones/{id}/imagenes`, `/api/publico/habitaciones` y `/graphql` (habitaciones); `/api/reservas` y `/api/mis-reservas` (reservas); `/hub` (comunicaciones, solo WebSockets).
- `SesionCookie` marca `Secure` con `request.IsHttps`. Ninguna API maneja `X-Forwarded-Proto`; detrás del proxy verían HTTP.
- El hub responde 403 si el `Origin` no está en `CORS_ORIGINS` (o falta). Con un dominio que cambia en cada arranque esa lista no sirve.
- El túnel gratuito de Cloudflare da una URL `*.trycloudflare.com` distinta en cada arranque, sin cuenta. (Recordado, no verificado: confirmar en la documentación oficial que admite WebSockets y qué límites tiene.)
- Con el sistema público, cualquiera con la URL ve el login y el registro. Es una demo: la URL se comparte solo con el profesor y el túnel se apaga después.
- Ya hay un nginx por front (`docker/nginx.conf`) que sirve archivos estáticos; se queda como servidor interno de cada front.

## Enfoques considerados

**Cómo repartir bajo un solo dominio**
- **A. Un nginx de entrada que reparte por ruta** (elegido). Cada front ya usa rutas que empiezan por su módulo, así que el proxy las reparte tal cual (sin `basename` en los routers): `/` landing; `/login`, `/registro`, `/admin`, `/recepcion`, `/huesped` → auth-front; `/habitaciones` → habitaciones-front; `/clientes` → clientes-front; `/reservas`, `/reservar`, `/mis-reservas` → reservas-front; `/api/…`, `/graphql` y `/hub` → APIs. Los archivos de cada front se sirven bajo `/a/<front>/` (los 5 generan `/assets/…` y chocarían). Misma cookie y mismo origen, sin CORS entre fronts y APIs.
- **B. Subdominios por servicio.** Descartado: el túnel gratuito da un solo nombre y no admite comodines.

**Túnel**
- **Cloudflare quick tunnel** (elegido): sin cuenta ni instalación, HTTPS público, sin pantalla de aviso. Contra: la URL cambia en cada arranque y hay que pasársela al profesor.
- **ngrok gratuito**: URL estable, pero exige cuenta y token y muestra una pantalla intermedia a quien entra.

## Diseño

### Topología (docker-compose)
- Servicio `proxy` (nginx): único con puerto publicado, en `127.0.0.1:8080` para uso local (mi decisión). Alcanza a todos los demás por la red interna de Docker.
- Servicio `tunel` (`cloudflare/cloudflared`, `tunnel --no-autoupdate --url http://proxy:8080`), solo en el perfil `publico` de compose (no arranca con un `up` normal; mi decisión); sin puertos; la URL pública aparece en sus logs. Un script (`scripts/url-publica` o equivalente) la imprime.
- Los 10 servicios existentes dejan de publicar puertos al host (mi decisión; Swagger y puertos individuales quedan para el modo de desarrollo con `npm run dev` / `dotnet run`).
- Las APIs y los fronts siguen con sus healthchecks; `proxy` depende de ellos.

### Enrutado del proxy
- Un archivo de configuración comentado (por ejemplo `docker/proxy/nginx.conf`) con un bloque `location` por ruta anterior y `proxy_pass` al servicio correspondiente.
- `/hub`: WebSocket (`Upgrade`/`Connection`, `proxy_http_version 1.1`, tiempos de lectura largos).
- Cabeceras que el proxy envía: `Host`, `X-Forwarded-For`, `X-Forwarded-Proto` (el valor que llegue del túnel, no `http` fijo) y `X-Forwarded-Host`.
- Cabeceras de seguridad básicas y un límite de peticiones en `/api/auth/` (login y registro), dado que el sistema queda público (mi decisión).
- Los fronts son SPA: las rutas de un front (y sus rutas profundas, p. ej. `/habitaciones/nueva`) llegan a su contenedor, que ya devuelve `index.html` para cualquier ruta.

### Fronts
- Los routers no cambian (sin `basename`): las URLs de las pantallas son las de siempre (`/habitaciones/nueva`, `/login`…). Cada front se compila con un prefijo para sus archivos (`base` de Vite = `/a/<front>/`, solo en la imagen; en desarrollo sigue `/`), y el proxy lo quita al reenviar al contenedor del front.
- Todas las URLs `VITE_*_URL` pasan a ser relativas al dominio: las de las APIs quedan vacías (`/api/...` sale del propio código), `VITE_COMUNICACIONES_URL=/hub` y las de enlaces entre fronts vacías (el login es `/login`). En desarrollo el valor por defecto sigue siendo el actual.

### Sesión y seguridad detrás del proxy
- Las 5 APIs aceptan `X-Forwarded-Proto`/`X-Forwarded-Host` solo del proxy (red interna de Docker) para que `IsHttps` sea verdadero con el túnel; la cookie sale `Secure`. Solución compartida en `hotel-security` si es posible.
- El hub deja de depender solo de `CORS_ORIGINS`: acepta un `Origin` cuyo host coincide con el host de la petición (mismo origen), además de los de la lista. Sin `Origin` sigue rechazando.
- El CORS de las APIs se conserva para desarrollo; en producción detrás del proxy el tráfico del navegador es del mismo origen.

### Responsive y adaptativo
Puntos de quiebre (mi decisión): móvil ≤640 px, tablet 641–1024 px, escritorio >1024 px. Se implementa sobre todo en `hotel-ui/src/theme.css` y los componentes de `hotel-ui`, que usan 4 de los 5 fronts; la landing tiene su propio CSS.
- **Barra superior:** en móvil, el menú de navegación se colapsa en un botón («hamburguesa») y se despliega; la campana y «Salir» siguen visibles. En tablet la navegación puede pasar a otra línea.
- **Tablas (`DataTable`):** en móvil cada fila se muestra como una tarjeta con «etiqueta: valor» (la etiqueta sale del encabezado de la columna); en tablet y escritorio, tabla normal con scroll horizontal como respaldo.
- **Formularios:** una columna en móvil y dos en tablet/escritorio; campos con 16 px de letra en móvil (evita el zoom automático de iOS) y objetivos táctiles de al menos 44 px.
- **Modales y campana:** el modal ocupa el ancho disponible en móvil; la lista de avisos no sobrepasa el ancho de la pantalla.
- **Barra de herramientas y filtros:** apilados en móvil; resumen por estado en una o dos columnas.
- **Landing y detalle de habitación:** revisión de cada sección en los tres anchos (hero, rejilla de habitaciones, ficha de detalle, carrusel).
- **Mínimo de calidad:** ninguna pantalla con scroll horizontal de la página entera a 360 px de ancho.

### Verificación
- Pruebas de unidad nuevas: `DataTable` expone las etiquetas por celda; el menú de `AppShell` abre y cierra; el proxy reenvía `X-Forwarded-Proto` y la cookie sale `Secure`; el hub acepta mismo origen y rechaza otro `Origin` o ninguno.
- Prueba de integración con Docker: a través de `http://localhost:8080` funcionan landing, login, un módulo, una llamada entre backends y la campana de avisos (WebSocket).
- Revisión visual en el navegador a 375, 768 y 1280 px de ancho.
- Acceso real: abrir la URL pública desde un celular con datos móviles (lo hace el equipo; no se puede comprobar desde la máquina de desarrollo).

## Riesgos conocidos

- **«Dominio que hayan establecido»:** decidido por el equipo: vale la URL aleatoria `*.trycloudflare.com` del túnel gratuito. Si el profesor pidiera un nombre fijo, habría que comprar un dominio y usar un túnel con nombre; el diseño de rutas no cambia.
- La URL pública cambia en cada arranque; hay que pasarle la actual al profesor y mantener el equipo encendido durante la evaluación.
- El sistema queda expuesto a internet mientras el túnel esté activo, con datos de demostración.

## Qué queda al constructor

Directivas exactas de nginx, nombres de archivos y de clases CSS, cómo se comparte la configuración de cabeceras reenviadas entre las APIs, detalles del menú móvil, orden de las tareas y todas las pruebas concretas.
