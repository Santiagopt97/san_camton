# Microservicio de comunicaciones y notificaciones — Diseño

Fecha: 2026-12-03 · Rama: `feat/comunicaciones` (sale de `feat/docker` + `develop`; depende del PR #18 de Docker)

## Intención
El proyecto exige: «WebSockets: un microservicio encargado de las comunicaciones y notificaciones, y cualquier llamada entre backends debe hacerse por este medio; mínimo 1 llamada entre backends por cada backend, sometido a necesidad».
Se construye `comunicaciones-api`, un servicio nuevo con SignalR (WebSockets). Por él (1) los backends se llaman entre sí y (2) recepción recibe avisos en tiempo real.

## Estado actual (verificado en el código)
Ningún backend llama a otro por HTTP: se acoplan por la base de datos compartida (Supabase). Hay cuatro accesos directos a datos de otro servicio:
- `reservas-api` (`ReservasController.CambiarEstado`) escribe `habitaciones.estado` al hacer check-in («Ocupada») y check-out («Limpieza»), y lee la habitación para rechazar el check-in si está en «Mantenimiento».
- `habitaciones-api` (`TieneReservasVigentes`) consulta con SQL la tabla `reservas` antes de desactivar o dar de baja una habitación.
- `clientes-api` (`TieneReservasVigentes`) hace lo mismo con el cliente.
- `auth-api` (`AuthController.Registro`) crea la ficha de cliente escribiendo directamente la tabla de clientes.

## Metas
- Un servicio `comunicaciones-api` (puerto 5005) que es el único punto por el que pasan las llamadas entre backends.
- Cada backend hace al menos una llamada a otro backend por ese servicio, con una necesidad real:

| Quién llama | A quién | Para qué | Sustituye |
|---|---|---|---|
| `habitaciones-api` | `reservas-api` | ¿la habitación tiene reservas vigentes? | SQL directo a `reservas` |
| `clientes-api` | `reservas-api` | ¿el cliente tiene reservas vigentes? | SQL directo a `reservas` |
| `reservas-api` | `habitaciones-api` | ocupar / liberar la habitación en check-in / check-out (y rechazar si está en mantenimiento) | escritura directa a `habitaciones` |
| `auth-api` | `clientes-api` | crear la ficha de cliente al registrar un huésped | escritura directa a `clientes` |

- Notificaciones en tiempo real para recepción (perfiles `admin` y `recepcion`): reserva nueva o cancelada (también las hechas por el huésped en el portal), check-in, check-out y huésped nuevo registrado.
- Todo con pruebas automáticas y funcionando en Docker.

## No metas
- No separar los datos por base: los listados con uniones entre tablas (reservas con nombre de cliente y habitación, disponibles, etc.) siguen leyendo la base compartida. Solo cambian las 4 llamadas de la tabla.
- Sin historial ni persistencia de notificaciones (se pierden si nadie está conectado), sin avisos a huéspedes, sin correo ni push del navegador.
- Sin broker (RabbitMQ, Redis) ni varias réplicas del servicio.

## Anti-metas (sería un fallo aunque «funcione»)
- Que un backend siga accediendo por SQL a las tablas que ahora llama por el servicio.
- Que un fallo de la notificación rompa una reserva, un check-in o un registro.
- Que cualquiera pueda llamar a un backend por el servicio sin ser un backend, o escuchar avisos sin ser personal.

## Enfoques considerados
1. **SignalR (elegido por el usuario).** Servicio ASP.NET Core 8 con SignalR restringido a WebSockets; encaja con el resto de la solución y trae reconexión y correlación de respuestas.
2. WebSockets puros con protocolo propio: más control, pero habría que construir reconexión, correlación de respuestas y errores. Descartado.
3. Servicio con broker (RabbitMQ/Redis): robusto pero añade infraestructura no pedida. Descartado.

## Diseño

### Servicio `comunicaciones-api`
- Sin base de datos. Variables: `JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE` (las mismas de las otras APIs), `CORS_ORIGINS` (fronts de recepción), con `.env` y `.env.example` propios.
- Endpoint `/hub` (SignalR, solo WebSockets) y `GET /health`. Escucha en 5005 (8080 en el contenedor).
- **Backends como clientes.** Cada backend mantiene una conexión permanente al hub (con reconexión automática) y se identifica con un token JWT de servicio que firma con `JWT_KEY` (claims `role=servicio`, `svc=<nombre>`). Un token de servicio no puede escuchar avisos de recepción ni un token de usuario puede registrarse como backend.
- **Llamada entre backends.** El hub expone `Llamar(destino, método, payload)`: busca la conexión del backend destino, le invoca el método con el resultado esperado (SignalR *client results*, .NET 7+) y devuelve la respuesta al que llamó. Tiempo máximo de 5 s. Errores tipados: destino desconectado, tiempo agotado, error del destino (con el mensaje de negocio, por ejemplo «ocupada»).
- **Avisos.** Los backends envían eventos al hub (`Notificar(tipo, datos)`); el hub los reenvía al grupo de recepción, al que se unen automáticamente los fronts con sesión de perfil `admin` o `recepcion`. Los avisos no esperan respuesta y no se reintentan.

### Librería compartida `hotel-comunicaciones` (como `hotel-security`)
Cliente reutilizable para los backends: conexión con reconexión y token de servicio, registro de manejadores por nombre de método, `LlamarAsync<T>(destino, método, payload)` y `NotificarAsync(tipo, datos)`. Contiene también los nombres de los servicios, de los métodos y los DTOs del contrato, para que ningún backend escriba cadenas sueltas.

### Cambios en los backends
- `habitaciones-api`: expone `CambiarEstado(habitacionId, estado)` (y la comprobación de «mantenimiento» / «ocupada» con las reglas actuales); su `TieneReservasVigentes` pasa a llamar a `reservas-api`.
- `reservas-api`: expone `TieneReservasVigentes(habitacionId | clienteId)`; check-in y check-out llaman a `habitaciones-api`; al crear/cancelar reservas, hacer check-in o check-out envía el aviso correspondiente.
- `clientes-api`: expone `CrearCliente(datos)`; su `TieneReservasVigentes` llama a `reservas-api`.
- `auth-api`: el registro llama a `clientes-api`; tras el registro envía el aviso «huésped nuevo».
- Los accesos SQL directos mencionados se eliminan.

### Fronts
- Un pequeño módulo en `hotel-ui` (hook y componente de avisos, p. ej. campana con contador y toasts) que se conecta al hub con la cookie de sesión y lo usa `AppShell`, de modo que los cuatro módulos de recepción muestran los avisos. Añade la dependencia `@microsoft/signalr`.
- Reconexión automática; si el hub no está disponible, la aplicación funciona igual, sin avisos.

### Docker
Servicio `comunicaciones-api` en el compose (imagen con `api.Dockerfile`, `env_file`, puerto `127.0.0.1:5005:8080`, healthcheck). Es el primer tráfico entre contenedores: los backends usan `HUB_URL=http://comunicaciones-api:8080/hub` en Docker y `http://localhost:5005/hub` en desarrollo. Sin `depends_on`: los backends reconectan solos.

### Si el servicio no está disponible
Las llamadas entre backends fallan con 503 y un mensaje claro («Servicio de comunicaciones no disponible») y no dejan a medias lo que ya se hizo (en check-in/out se llama primero a habitaciones y, si falla guardar la reserva, se intenta revertir la habitación). Los avisos se pierden sin afectar a la operación.

### Pruebas
- Hub: pruebas con servidor de prueba y clientes SignalR reales (llamada con éxito, destino desconectado, tiempo agotado, error del destino, rechazo de tokens no válidos, difusión solo a recepción).
- Cada backend: pruebas de sus manejadores y de su llamada, con el hub o un cliente falso; se actualizan las pruebas existentes que dependían del SQL directo.
- Front: pruebas del hook/componente de avisos; y una prueba de extremo a extremo manual en Docker.

## Decisiones tomadas por el usuario
- SignalR sobre WebSockets con un servicio nuevo (opción 1).
- Notificaciones para recepción.
- Las 4 llamadas de la tabla (propuestas por Claude, aceptadas con la opción elegida).

## Decisiones mías (a revisar)
Nombre `comunicaciones-api` y puerto 5005; token JWT de servicio con la `JWT_KEY` existente (sin secreto nuevo); librería compartida `hotel-comunicaciones`; tiempo máximo de 5 s; avisos sin persistencia; módulo de avisos en `hotel-ui`; revertir la habitación si falla guardar el check-in.

## Riesgos y límites
- Una sola instancia del hub (las respuestas de cliente de SignalR no funcionan con varias réplicas ni con backplane); se arrastra a Kubernetes como una sola réplica.
- Consistencia entre dos servicios sin transacción compartida: el caso de check-in/out puede quedar inconsistente si el servicio cae justo entre las dos operaciones; se mitiga con la reversión y se documenta.
- El hub es un punto único de fallo para las 4 llamadas.
- Los navegadores no pueden enviar cabeceras personalizadas en el WebSocket; el apretón de manos usa la cookie, y la negociación inicial de SignalR debe llevar `X-Requested-With: hotel-ui` (el middleware CSRF actual la exige a POST).

## Queda a criterio de quien lo construya
Estructura interna de proyectos y pruebas, nombres exactos de métodos y DTOs, forma visual de la campana y los toasts, cómo se reintenta la conexión (intervalos), y la política de logs.
