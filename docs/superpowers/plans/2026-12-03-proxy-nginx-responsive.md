# Proxy nginx, túnel público y diseño responsive — Plan de implementación

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Un nginx de entrada reparte por ruta a los 5 fronts, las APIs y el hub; un túnel opcional de Cloudflare lo publica con una URL HTTPS; y los 5 fronts se ven bien en móvil, tablet y escritorio.

**Architecture:** El servicio `proxy` (nginx) es el único con puerto publicado (`127.0.0.1:8080`); el servicio `tunel` (perfil `publico`) apunta a él. Los fronts se compilan con URLs relativas y un prefijo de archivos `/a/<front>/`; las APIs aceptan las cabeceras `X-Forwarded-*` para que la cookie salga `Secure` con HTTPS, y el hub acepta el mismo origen. El diseño adaptativo vive en `hotel-ui` (tema, `AppShell`, `DataTable`) y en los CSS de landing y fronts.

**Tech Stack:** nginx, Docker Compose (perfiles), cloudflared, ASP.NET Core 8 (`ForwardedHeaders`), React 18 + Vite + Vitest, CSS con `@media`.

**Spec:** `docs/superpowers/specs/2026-12-03-proxy-nginx-responsive-design.md`

## Global Constraints

- Solo el servicio `proxy` publica un puerto, y en `127.0.0.1` (`127.0.0.1:8080`). Ninguna API ni front publica puertos hacia el host.
- El túnel es el servicio `tunel` (`cloudflare/cloudflared`, `tunnel --no-autoupdate --url http://proxy:8080`) en el perfil de compose `publico`: no arranca con un `docker compose up` normal.
- Las imágenes no llevan ningún dominio grabado: las URLs `VITE_*` de las imágenes son vacías o relativas (`/hub`).
- Cookie `hotel_token`: `HttpOnly`, `SameSite=Lax`, `Path=/`, `Secure` solo con HTTPS. CSRF: cabecera `X-Requested-With: hotel-ui` en POST/PUT/PATCH/DELETE. Nunca CORS con comodín.
- El hub sigue rechazando con 403 a un navegador sin `Origin` o con un `Origin` ajeno; solo se añade aceptar el mismo origen (host del `Origin` = host de la petición).
- Puntos de quiebre: móvil ≤640 px, tablet 641–1024 px, escritorio >1024 px.
- Objetivos táctiles de al menos 44 px y campos con 16 px de letra en móvil. Ninguna pantalla con scroll horizontal de la página a 360 px de ancho.
- El archivo de configuración del proxy va comentado en español.
- Rutas del proxy: `/` landing; `/login`, `/registro`, `/admin`, `/recepcion`, `/huesped` → auth-front; `/habitaciones` → habitaciones-front; `/clientes` → clientes-front; `/reservas`, `/reservar`, `/mis-reservas` → reservas-front; archivos de cada front bajo `/a/<front>/` (se quita el prefijo al reenviar); `/api/auth` → auth-api; `/api/clientes` y `/api/reportes/clientes` → clientes-api; `/api/habitaciones`, `/api/publico/habitaciones` y `/graphql` → habitaciones-api; `/api/reservas` y `/api/mis-reservas` → reservas-api; `/hub` → comunicaciones-api (WebSocket).
- Código, comentarios y mensajes en español, como el resto del repo. Los commits siguen `feat(...)`/`fix(...)` con el trailer de atribución del sistema.

## Review Focus

Entradas que el spec implica y las pruebas de las tareas no cubrirían por sí solas (cada línea tiene su prueba en la tarea indicada):

1. Hub: llegar por el proxy sin `Origin`, o con el `Origin` de otro host, sigue dando 403; con el del propio host, conecta (Tarea 2).
2. Enlace directo y recarga: abrir `/habitaciones/nueva` o `/reservas` directamente devuelve el front (no 404) y un archivo de otro front no se mezcla (Tarea 7 y Tarea 8).
3. Tabla en tarjetas con una columna sin encabezado (por ejemplo «Acciones» vacía): no imprime una etiqueta vacía (Tarea 4).
4. WebSocket inactivo más de 60 s a través del proxy no se corta (Tarea 8).
5. Cierre de sesión con la URL de login vacía: `irA('/login')`, no `undefined/login` (Tarea 6).

---

### Task 1: Cabeceras reenviadas en las 5 APIs (cookie `Secure` detrás del proxy)

**Files:**
- Create: `hotel-security/CabecerasReenviadas.cs`
- Modify: `auth-api/Program.cs`, `clientes-api/Program.cs`, `habitaciones-api/Program.cs`, `reservas-api/Program.cs`, `comunicaciones-api/Program.cs`
- Test: `hotel-security.Tests/CabecerasReenviadasTests.cs`, `hotel-security.Tests/ProgramWiringTests.cs`

**Interfaces:**
- Produces: `static class CabecerasReenviadas { static ForwardedHeadersOptions Opciones(); static IApplicationBuilder UseCabecerasReenviadas(this IApplicationBuilder app); }`. `Opciones()` procesa `XForwardedFor | XForwardedProto | XForwardedHost` y vacía `KnownNetworks` y `KnownProxies` (las APIs solo son alcanzables desde la red interna de Docker).

- [ ] **Step 1: Pruebas que fallan.** `CabecerasReenviadasTests`: `Con_X_Forwarded_Proto_https_la_peticion_es_https_y_la_cookie_sale_Secure` (construye `ForwardedHeadersMiddleware` con `Opciones()` sobre un `DefaultHttpContext` con `RemoteIpAddress` de red privada, `X-Forwarded-Proto: https` y `X-Forwarded-Host: abc.trycloudflare.com`; tras el middleware `Request.IsHttps` es verdadero, `Request.Host` es `abc.trycloudflare.com` y `SesionCookie.Poner` emite `secure`); `Sin_cabeceras_reenviadas_la_cookie_no_sale_Secure` (HTTP puro). En `ProgramWiringTests` añade `Las_5_APIs_aplican_las_cabeceras_reenviadas_antes_que_nada` (Theory con las 5): `app.UseCabecerasReenviadas();` existe y va antes de `app.UseCors();` y de `app.UseSwagger` si lo hay.
- [ ] **Step 2: Ver que fallan.** Run: `dotnet test hotel-security.Tests`. Expected: error de compilación (`CabecerasReenviadas` no existe).
- [ ] **Step 3: Implementar** `CabecerasReenviadas` según Interfaces y llamar `app.UseCabecerasReenviadas();` como primer middleware tras `builder.Build()` en las 5 `Program.cs`.
- [ ] **Step 4: Verde.** Run: `dotnet test hotel-security.Tests`, luego `dotnet test` en `auth-api.Tests`, `clientes-api.Tests`, `habitaciones-api.Tests`, `reservas-api.Tests` y `comunicaciones-api.Tests`. Expected: todo en verde.
- [ ] **Step 5: Commit** `feat(security): aceptar las cabeceras reenviadas del proxy`

---

### Task 2: El hub acepta el mismo origen

**Files:**
- Modify: `comunicaciones-api/OrigenHubMiddleware.cs`
- Test: `comunicaciones-api.Tests/` (junto a las pruebas de Origin existentes)

**Interfaces:**
- Consumes: Task 1 (con las cabeceras reenviadas aplicadas, `Request.Host` y `Request.Scheme` son los públicos).
- Produces: `OrigenHubMiddleware` acepta a un usuario de navegador si su `Origin` está en `CORS_ORIGINS` **o** si el host con puerto del `Origin` (`new Uri(origen).Authority`) es igual a `ctx.Request.Host.Value`. Un `Origin` ausente o que no parsea sigue dando 403.

- [ ] **Step 1: Pruebas que fallan.** `Acepta_un_Origin_del_mismo_host_que_la_peticion` (conecta con `ConectarUsuario` usando como origen `http://<authority del servidor de pruebas>`, que no está en `CORS_ORIGINS`), `Rechaza_un_Origin_de_otro_host_aunque_se_parezca` (`http://<authority>.evil.com`), `Rechaza_un_Origin_que_no_es_una_URL` (`not a url`). Las dos pruebas existentes de Origin (ajeno y ausente → 403) deben seguir pasando.
- [ ] **Step 2: Ver que fallan.** Run: `dotnet test comunicaciones-api.Tests --filter Origin`. Expected: la del mismo host falla con 403.
- [ ] **Step 3: Implementar** según Interfaces; compara sin distinguir mayúsculas y nunca lanza con un `Origin` mal formado.
- [ ] **Step 4: Verde.** Run: `dotnet test comunicaciones-api.Tests`. Expected: todas pasan.
- [ ] **Step 5: Commit** `feat(comunicaciones): el hub acepta el mismo origen además de CORS_ORIGINS`

---

### Task 3: Barra superior adaptativa y componentes flotantes (`AppShell`, campana, modal)

**Files:**
- Modify: `hotel-ui/src/components/AppShell.jsx`, `hotel-ui/src/theme.css`
- Test: `hotel-ui/src/components/AppShell.test.jsx` (nuevo)

**Interfaces:**
- Produces: `AppShell` mantiene sus props (`section`, `nav`, `user`, `onLogout`, `acciones`, `children`) y añade un botón de menú (`aria-label="Menú"`, `aria-expanded`) que en móvil muestra u oculta `nav`; en tablet y escritorio la navegación se ve siempre. Cerrar el menú al pulsar un enlace de `nav`. CSS: `.topbar` con `flex-wrap`, `.campana-lista` con `max-width: calc(100vw - 24px)`, `.modal` a ancho completo en móvil.

- [ ] **Step 1: Pruebas que fallan.** `AppShell.test.jsx`: `El_boton_de_menu_abre_y_cierra_la_navegacion` (`aria-expanded` pasa de `false` a `true` y vuelve), `Pulsar_un_enlace_de_la_navegacion_cierra_el_menu`, `Sigue_mostrando_seccion_usuario_acciones_y_Salir` (con las props actuales).
- [ ] **Step 2: Ver que fallan.** Run: `npm test -- AppShell` en `hotel-ui`. Expected: FAIL (no hay botón de menú).
- [ ] **Step 3: Implementar** el botón y el estado en `AppShell`, y las reglas `@media` del tema (móvil ≤640, tablet 641–1024) según Interfaces. El botón se oculta por CSS fuera de móvil.
- [ ] **Step 4: Verde.** Run: `npm test` en `hotel-ui`. Expected: todas pasan (las 99 previas + las nuevas).
- [ ] **Step 5: Commit** `feat(ui): barra superior con menú en móvil y componentes que no desbordan`

---

### Task 4: Tablas en tarjetas, formularios y filtros táctiles

**Files:**
- Modify: `hotel-ui/src/components/DataTable.jsx`, `hotel-ui/src/theme.css`
- Test: `hotel-ui/src/components/base.test.jsx` (o `DataTable.test.jsx` nuevo)

**Interfaces:**
- Produces: cada `<td>` de `DataTable` lleva `data-label` con el encabezado de su columna cuando este es texto no vacío (si el encabezado está vacío, no lleva el atributo). CSS en móvil: `thead` oculta, cada fila es una tarjeta y cada celda muestra `attr(data-label)` antes del valor; en tablet y escritorio, tabla normal con `.table-wrap` de scroll horizontal. Formularios: `.grid` de 1 columna en móvil y 2 después; en móvil, `input`, `select` y `.btn` con `min-height: 44px` y `font-size: 16px`; `.toolbar` apilada; `.row-end` con botones a todo el ancho.

- [ ] **Step 1: Pruebas que fallan.** `Las_celdas_llevan_data_label_con_el_encabezado`, `Una_columna_sin_encabezado_no_lleva_data_label` (Review Focus 3), `El_estado_vacio_y_la_carga_siguen_mostrandose_con_el_colSpan` (no se rompe lo existente).
- [ ] **Step 2: Ver que fallan.** Run: `npm test -- DataTable` en `hotel-ui`. Expected: FAIL (no existe `data-label`).
- [ ] **Step 3: Implementar** `data-label` y las reglas de tema según Interfaces.
- [ ] **Step 4: Verde.** Run: `npm test` en `hotel-ui`. Expected: todas pasan.
- [ ] **Step 5: Commit** `feat(ui): tablas en tarjetas y formularios táctiles en móvil`

---

### Task 5: Landing, login y módulos sin desbordes

**Files:**
- Modify: `landing-front/src/styles.css`, `auth-front/src/styles.css`, `habitaciones-front/src/styles.css`, `clientes-front/src/styles.css`, `reservas-front/src/styles.css` (solo los que lo necesiten)

**Interfaces:**
- Consumes: Task 3 y Task 4 (tema y componentes responsive de `hotel-ui`).
- Produces: cada pantalla de los 5 fronts cumple «sin scroll horizontal de la página a 360 px» y es usable a 768 y 1280 px. La landing revisa hero, rejilla de habitaciones, ficha de detalle, carrusel y encabezado (menú de anclas en móvil); las miniaturas de las tablas (`.thumb`) no ensanchan la tarjeta.

- [ ] **Step 1: Medir primero.** Levanta cada front en desarrollo (`npm run dev`, con las APIs en Docker o locales) y, con el navegador integrado, a 360, 768 y 1280 px de ancho, ejecuta en cada pantalla `document.documentElement.scrollWidth <= window.innerWidth`. Anota en el ledger las pantallas que fallan (landing: inicio y detalle; auth: login, registro, home; habitaciones: listado, formulario; clientes: listado, formulario; reservas: reservar, mis reservas, listado, formulario).
- [ ] **Step 2: Corregir** el CSS de cada pantalla que falló (rejillas a una columna en móvil, imágenes con `max-width: 100%`, encabezados con `flex-wrap`, tarjetas sin anchos fijos).
- [ ] **Step 3: Volver a medir** las mismas pantallas y tamaños. Expected: ninguna con scroll horizontal; capturas a 360 y 1280 px de la landing, el login y un listado para el ledger.
- [ ] **Step 4: Pruebas existentes.** Run: `npm test` en `landing-front` y `npm run build` en cada front. Expected: todo pasa y construye.
- [ ] **Step 5: Commit** `feat(ui): landing y módulos responsive`

---

### Task 6: Fronts con URLs relativas y prefijo de archivos

**Files:**
- Modify: `landing-front/vite.config.js`, `auth-front/vite.config.js`, `habitaciones-front/vite.config.js`, `clientes-front/vite.config.js`, `reservas-front/vite.config.js`, `docker/front.Dockerfile`, los `.env.example` de los 5 fronts
- Test: `hotel-ui/src/session.test.js`, `landing-front/src/` (prueba de enlaces), `hotel-security.Tests/ProgramWiringTests.cs` (o una prueba nueva que lea archivos)

**Interfaces:**
- Produces: cada `vite.config.js` fija `base: process.env.ASSETS_BASE ?? '/'` (sin la variable, sigue `/`). `front.Dockerfile` recibe `ARG ASSETS_BASE` y lo pasa al build. Con las variables `VITE_*` vacías, `createSession` redirige a `/login` y la landing enlaza a `/login` y `/registro` (el código usa `??`, nunca `||`, para que `''` valga). Los `.env.example` documentan los valores para Docker detrás del proxy (APIs y enlaces vacíos, `VITE_COMUNICACIONES_URL=/hub`).

- [ ] **Step 1: Pruebas que fallan.** `session.test.js`: `Con_loginUrl_vacio_cerrar_sesion_va_a_login_relativo` (`irA` recibe `/login`, Review Focus 5) y `Con_authApiUrl_vacio_pregunta_a_la_ruta_relativa` (`fetch('/api/auth/me', …)`). Landing: `Los_enlaces_de_iniciar_sesion_y_reservar_son_relativos_con_APP_URL_vacio`. Prueba que lee los 5 `vite.config.js` y comprueba `ASSETS_BASE`.
- [ ] **Step 2: Ver que fallan.** Run: `npm test` en `hotel-ui` y `landing-front`. Expected: fallan las que dependen de la configuración nueva; si alguna pasa ya, es un hallazgo sobre la prueba.
- [ ] **Step 3: Implementar** según Interfaces. Revisa que ningún front use `||` ni anteponga `http://localhost` a una URL vacía (`auth-front/src/pages/Home.jsx` arma los enlaces a los módulos con `VITE_*_URL`).
- [ ] **Step 4: Verde.** Run: `npm test` en `hotel-ui`, `landing-front`, y `ASSETS_BASE=/a/habitaciones/ npm run build` en `habitaciones-front`; comprueba que `dist/index.html` referencia `/a/habitaciones/assets/…`. Expected: todo pasa.
- [ ] **Step 5: Commit** `feat(front): URLs relativas y prefijo de archivos para servir detrás del proxy`

---

### Task 7: Proxy nginx, túnel opcional y documentación

**Files:**
- Create: `docker/proxy/nginx.conf`, `scripts/url-publica` (script ejecutable que imprime la URL del túnel desde los logs de `tunel`)
- Modify: `docker-compose.yml`, `README.md`, `comunicaciones-api/.env.example` y los `.env.example` de las APIs que corresponda
- Test: `hotel-security.Tests/ProgramWiringTests.cs` (guardas sobre `docker-compose.yml`)

**Interfaces:**
- Consumes: Task 1, 2 y 6 (cabeceras reenviadas, hub por mismo origen, fronts con prefijo).
- Produces: servicio `proxy` (nginx, `127.0.0.1:8080:8080`, depende de los servicios sanos) con `docker/proxy/nginx.conf` comentado en español que implementa las Rutas del proxy de Global Constraints; reenvía `Host`, `X-Forwarded-For` y `X-Forwarded-Proto` (el que traiga el túnel; `$scheme` si no trae); `/hub` con `Upgrade`/`Connection` y `proxy_read_timeout` largo; límite de peticiones en `/api/auth/`; cabeceras de seguridad básicas. Servicio `tunel` con `profiles: [publico]`. Los fronts se construyen con `ASSETS_BASE=/a/<front>/` y las variables vacías/relativas de Task 6; se eliminan los `ports:` de los 10 servicios existentes.

- [ ] **Step 1: Pruebas que fallan** (guardas en `ProgramWiringTests`): `Solo_el_proxy_publica_puertos_y_en_127_0_0_1`, `El_tunel_esta_en_el_perfil_publico_y_apunta_al_proxy`, `Ningun_front_graba_localhost_en_el_compose`.
- [ ] **Step 2: Ver que fallan.** Run: `dotnet test hotel-security.Tests --filter Compose`. Expected: FAIL (el compose actual publica los 10 puertos y no hay proxy).
- [ ] **Step 3: Implementar** `proxy`, `tunel`, la configuración del proxy, el script y los cambios del compose. Documenta en el README una sección «Proxy y acceso público» con: cómo levantar en local (`http://localhost:8080`), cómo encender el túnel (`docker compose --profile publico up -d` y `scripts/url-publica`), que la URL cambia en cada arranque, que el sistema queda expuesto mientras el túnel esté activo (apagar con `docker compose --profile publico down`), y una explicación corta de cada bloque de la configuración del proxy para mostrar al profesor. Actualiza `CORS_ORIGINS` solo si algún flujo de desarrollo lo necesita.
- [ ] **Step 4: Verde.** Run: `dotnet test hotel-security.Tests`, `docker compose config` y `docker compose --profile publico config`. Expected: pruebas en verde; ambas configuraciones válidas; el túnel solo aparece con el perfil.
- [ ] **Step 5: Commit** `feat(docker): proxy nginx de entrada, túnel público opcional y documentación`

---

### Task 8: Verificación integral a través del proxy y del túnel

**Files:**
- Modify: solo lo que la verificación obligue a corregir (cada corrección con su prueba que falla primero)

**Interfaces:**
- Consumes: todas las tareas anteriores.
- Produces: evidencia en el ledger de que el sistema funciona por `http://localhost:8080` y por la URL pública, con datos de prueba revertidos.

- [ ] **Step 1: Reconstruir y levantar.** Run: `docker compose up -d --build` y `docker compose ps`. Expected: los 10 servicios más `proxy` en `healthy`/`running`; ningún otro puerto publicado (`docker compose ps` y `lsof -iTCP -sTCP:LISTEN` solo muestran 8080).
- [ ] **Step 2: Rutas y enlaces directos.** Con `curl -s -o /dev/null -w '%{http_code}'` a `http://localhost:8080`: `/`, `/login`, `/registro`, `/habitaciones`, `/habitaciones/nueva`, `/clientes`, `/reservas`, `/reservar`, `/mis-reservas`, `/a/habitaciones/assets/<archivo real>` responden 200 y el archivo de un front no se sirve desde otro; `/api/publico/habitaciones` devuelve JSON (Review Focus 2).
- [ ] **Step 3: Flujo en el navegador integrado** por `http://localhost:8080`: landing → registro de un huésped → sesión iniciada (cookie `hotel_token` `HttpOnly`) → crear una reserva → con un usuario de recepción, check-in y check-out; la campana recibe los avisos sin recargar. Revisa a 360, 768 y 1280 px de ancho (menú móvil, tablas en tarjetas).
- [ ] **Step 4: WebSocket inactivo.** Un cliente SignalR (script Node con `Origin` igual al host) conectado a `/hub` por el proxy permanece conectado más de 70 s y recibe un aviso después (Review Focus 4).
- [ ] **Step 5: Túnel.** Run: `docker compose --profile publico up -d` y `scripts/url-publica`. Con `curl` a la URL `https://…trycloudflare.com`: `/` responde 200; el login devuelve `Set-Cookie` con `Secure`; el hub acepta el WebSocket con `Origin` de esa URL y rechaza un `Origin` ajeno. Después `docker compose --profile publico down`. La comprobación desde un celular con datos móviles la hace el equipo.
- [ ] **Step 6: Revertir datos de prueba** (huésped, reserva, estado de habitación) y ledger con lo verificado y lo no verificado.
- [ ] **Step 7: Commit** de las correcciones, si las hubo: `fix(proxy): <lo corregido>`
