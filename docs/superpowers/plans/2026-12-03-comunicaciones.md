# Microservicio de comunicaciones Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Crear `comunicaciones-api` (SignalR sobre WebSockets) por el que los 4 backends se llaman entre sí y por el que recepción recibe avisos en tiempo real.

**Architecture:** Un hub sin base de datos enruta llamadas de un backend a otro (respuestas de cliente de SignalR) y reenvía avisos al grupo `recepcion`. Una librería compartida `hotel-comunicaciones` da a cada backend un `IComunicaciones` (llamar, notificar) y un registro de manejadores. Cada backend sustituye sus accesos SQL a tablas ajenas por llamadas a ese servicio; `hotel-ui` muestra los avisos.

**Tech Stack:** .NET 8, `Microsoft.AspNetCore.SignalR` / `Microsoft.AspNetCore.SignalR.Client` 8.0.8, xUnit, EF Core InMemory, React 18 + `@microsoft/signalr` 8.0.7, Vitest, Docker Compose.

**Spec:** `docs/superpowers/specs/2026-12-03-comunicaciones-design.md`

## Global Constraints

- Servicio nuevo `comunicaciones-api`, ensamblado `ComunicacionesApi`, puerto 5005 (8080 en el contenedor), ruta del hub `/hub`, `GET /health`; sin base de datos.
- Solo transporte WebSockets, sin negociación (`SkipNegotiation`), también en el front.
- Token de servicio: JWT firmado con `JWT_KEY` (issuer/audience existentes), claims `role=servicio`, `svc=<nombre>`. Los usuarios de recepción entran con la cookie existente y perfil `admin` o `recepcion`.
- Tiempo máximo de una llamada entre backends: 5 s. Los avisos no se reintentan ni se guardan.
- Nombres de servicio: `auth-api`, `clientes-api`, `habitaciones-api`, `reservas-api`. `HUB_URL` por defecto `http://localhost:5005/hub`; en Docker `http://comunicaciones-api:8080/hub`.
- Dejar de hacer por SQL directo: consultar reservas vigentes o huésped alojado (en habitaciones y clientes), escribir el estado de la habitación (en reservas), crear la ficha de cliente (en auth). Los listados con uniones y las lecturas de validación de `ReservaService.Aplicar` siguen en la base.
- No cambia qué check-in se rechaza (solo habitación en «Mantenimiento» o inexistente).
- Pruebas con `export DOTNET_ROOT=/opt/homebrew/opt/dotnet@8/libexec` y `dotnet test <proyecto>`; front con `npm test`. Commits sin línea de coautoría de Claude (preferencia explícita del usuario). No imprimir valores de los `.env`.

## Review Focus

- **Secuestro de WebSocket entre sitios:** todas las ramas de `localhost` comparten cookie, así que una página de otro origen con la cookie de recepción podría abrir el hub. Un usuario cuyo `Origin` no esté en `CORS_ORIGINS` debe ser rechazado (Task 2).
- **Confusión de roles:** un usuario (aunque sea `admin`) no puede usar `Llamar`/`Notificar`; un token de servicio no entra en el grupo `recepcion`; un huésped no recibe avisos (Task 2).
- **Hub caído o reiniciado:** las llamadas fallan con 503 y mensaje claro, `NotificarAsync` no lanza, y al volver el hub los backends reconectan solos sin reiniciar (Task 3).
- **Backend reconectado:** si un backend abre una conexión nueva mientras la vieja aún está registrada, la vieja al cerrarse no debe borrar el registro de la nueva (Task 2).
- **Estado a medias en el check-in/check-out:** si la llamada a habitaciones falla, la reserva sigue como estaba; si guardar la reserva falla tras cambiar la habitación, se revierte la habitación (Task 4).

---

### Task 1: Librería `hotel-comunicaciones`: contrato, token y errores

**Files:**
- Create: `hotel-comunicaciones/HotelComunicaciones.csproj` (net8.0, `FrameworkReference Microsoft.AspNetCore.App`, `Microsoft.AspNetCore.SignalR.Client` 8.0.8, `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.8, `Nullable`/`ImplicitUsings` enable)
- Create: `hotel-comunicaciones/Contrato.cs`, `Errores.cs`, `TokenServicio.cs`
- Create: `hotel-comunicaciones.Tests/HotelComunicaciones.Tests.csproj` (igual que `hotel-security.Tests`, referencia a la librería)
- Test: `hotel-comunicaciones.Tests/TokenServicioTests.cs`, `ErroresTests.cs`

**Interfaces:**
- Produces (namespace `HotelComunicaciones`):
  - `static class Servicios { Auth="auth-api"; Clientes="clientes-api"; Habitaciones="habitaciones-api"; Reservas="reservas-api"; IReadOnlyList<string> Todos }`
  - `static class Metodos { ReservasTieneVigentes="reservas.tieneVigentes"; ReservasHuespedAlojado="reservas.huespedAlojado"; HabitacionesCambiarEstado="habitaciones.cambiarEstado"; ClientesRegistrarHuesped="clientes.registrarHuesped"; ClientesQuitarFicha="clientes.quitarFicha" }`
  - `static class Eventos { ReservaNueva="reserva.nueva"; ReservaCancelada="reserva.cancelada"; CheckIn="reserva.checkin"; CheckOut="reserva.checkout"; HuespedRegistrado="huesped.registrado" }`
  - Records: `ConsultaVigentes(Guid? HabitacionId, Guid? ClienteId)`; `HuespedAlojadoDto(Guid HabitacionId)`; `CambiarEstadoHabitacion(Guid HabitacionId, string Estado, string? Origen)`; `RegistrarHuespedDto(string TipoDocumento, string NumeroDocumento, string Nombres, string Apellidos, string Email, string? Telefono)`; `RegistroHuespedResultado(Guid ClienteId, bool Creada, string Nombres, string Apellidos)`; `QuitarFichaDto(Guid ClienteId)`; `Aviso(string Tipo, JsonElement Datos, DateTime Fecha)`; `RespuestaLlamada(bool Ok, JsonElement? Datos, string? Codigo, int? Estado, string? Mensaje)` con `static class Codigos { Negocio="negocio"; DestinoDesconectado="destino_desconectado"; TiempoAgotado="tiempo_agotado"; Error="error" }`.
  - `class ErrorDeNegocio(int estado, string mensaje) : Exception` (propiedades `Estado`, `Message`): lo lanzan los manejadores.
  - `class LlamadaFallidaException(string codigo, int estado, string mensaje) : Exception` (`Codigo`, `Estado`; `Estado` es 503 para códigos de infraestructura) y `class LlamadaFallidaFilter : IExceptionFilter` que la convierte en `ObjectResult(Estado, new { message })`.
  - `static class TokenServicio { string Crear(string servicio, string jwtKey, string issuer, string audience, TimeSpan? vida = null) }` (vida por defecto 10 min).

- [ ] **Step 1: Pruebas que fallan** (`dotnet test hotel-comunicaciones.Tests` no compila aún)
  - `TokenServicioTests`: `El_token_lleva_role_servicio_y_svc` (decodificar con `JwtSecurityTokenHandler`; `role=="servicio"`, `svc=="reservas-api"`, issuer y audience dados); `El_token_valida_con_la_misma_clave_y_falla_con_otra`; `La_vida_por_defecto_es_de_10_minutos` (±1 min).
  - `ErroresTests`: `El_filtro_convierte_una_llamada_fallida_en_su_estado_y_mensaje` (409 + `{message}`), `Los_codigos_de_infraestructura_dan_503` (para `destino_desconectado`, `tiempo_agotado` y `error` con el mensaje «Servicio de comunicaciones no disponible.»).
- [ ] **Step 2: Ver que fallan.** Expected: error de compilación (tipos no definidos).
- [ ] **Step 3: Implementar** los tipos de la sección Interfaces. `LlamadaFallidaException` expone un constructor estático `Desde(RespuestaLlamada r)` que aplica 503 + mensaje fijo a los códigos de infraestructura y conserva `Estado`/`Mensaje` en `negocio`.
- [ ] **Step 4: Verde.** Run: `dotnet test hotel-comunicaciones.Tests`. Expected: todas pasan.
- [ ] **Step 5: Commit** `feat(comunicaciones): contrato, token de servicio y errores de la librería`

---

### Task 2: `comunicaciones-api` (el hub)

**Files:**
- Create: `comunicaciones-api/ComunicacionesApi.csproj` (referencia `../hotel-security` y `../hotel-comunicaciones`), `Program.cs` (con `public partial class Program { }`), `HotelHub.cs`, `RegistroServicios.cs`, `.env.example` (`JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE`, `CORS_ORIGINS`)
- Create: `comunicaciones-api.Tests/ComunicacionesApi.Tests.csproj` (como `habitaciones-api.Tests`, con `Microsoft.AspNetCore.Mvc.Testing` y `Microsoft.AspNetCore.SignalR.Client`), `Ayudas.cs`, `HubTests.cs`, `SeguridadHubTests.cs`

**Interfaces:**
- Consumes: Task 1 (`RespuestaLlamada`, `Codigos`, `Aviso`, `Servicios.Todos`, `TokenServicio`).
- Produces: hub en `/hub` con
  - `Task<RespuestaLlamada> Llamar(string destino, string metodo, JsonElement payload)` y `Task Notificar(string tipo, JsonElement datos)` (ambos `[Authorize(Roles="servicio")]`);
  - hacia los clientes: `"Ejecutar"(string metodo, JsonElement payload) → RespuestaLlamada` (a un backend) y `"Aviso"(Aviso)` (al grupo `recepcion`);
  - `Ayudas.cs` de pruebas: `FabricaHub : WebApplicationFactory<Program>` con `JWT_*` y `CORS_ORIGINS=http://localhost:5174` fijados, y `HubConnection ConectarServicio(string svc)` / `ConectarUsuario(string perfil, string origin)` que usan `server.CreateHandler()` y `CreateWebSocketClient()` (con cabecera `Origin` para el usuario y `access_token` para el servicio; el usuario se autentica con la cookie `hotel_token` según `SesionCookie`).

Comportamiento: `Program.cs` configura JwtBearer como las otras APIs, salvo `OnMessageReceived`: si la ruta empieza por `/hub` y hay `access_token` en la query lo usa; si no, `TokenDesdeCookie.Leer`. El hub exige `[Authorize(Roles="servicio,admin,recepcion")]`. `OnConnectedAsync`: si es `servicio`, registra `svc → ConnectionId` en `RegistroServicios` (sustituye al anterior); si es usuario, comprueba que su cabecera `Origin` esté en `CORS_ORIGINS` (si no, `Context.Abort()`) y lo une al grupo `recepcion`. `OnDisconnectedAsync` solo quita el registro si el `ConnectionId` coincide con el vigente. `Llamar`: destino fuera de `Servicios.Todos` → `Error`; sin conexión → `destino_desconectado`; invoca `Clients.Client(id).InvokeAsync<RespuestaLlamada>("Ejecutar", metodo, payload, ct)` con un `CancellationTokenSource` enlazado a `Context.ConnectionAborted` y `CancelAfter(5 s)`; al agotarse → `tiempo_agotado`. Opciones del hub: `MaximumParallelInvocationsPerClient = 4`, y `app.MapHub<HotelHub>("/hub", o => o.Transports = HttpTransportType.WebSockets)`. Orden del pipeline: `UseCors` → `UseCsrfHeader` → `UseAuthentication` → `UseAuthorization`.

- [ ] **Step 1: Pruebas que fallan** (`HubTests`)
  - `Llamar_reenvia_al_destino_y_devuelve_su_respuesta`: el backend `reservas-api` registra `"Ejecutar"` devolviendo `Ok` con datos `true`; `clientes-api` llama y recibe `true`.
  - `Llamar_a_un_destino_desconectado_responde_destino_desconectado`.
  - `Llamar_con_un_destino_que_no_responde_agota_el_tiempo` (manejador que espera 6 s; resultado `tiempo_agotado`; permitir reducir el tiempo con una opción interna de pruebas, 300 ms).
  - `Llamar_a_un_destino_inexistente_responde_error`.
  - `Notificar_llega_a_los_usuarios_de_recepcion_conectados` (dos usuarios, `admin` y `recepcion`, reciben `"Aviso"` con tipo, datos y fecha).
  - Review Focus «backend reconectado»: `Al_cerrarse_la_conexion_vieja_no_borra_el_registro_de_la_nueva` (conectar `reservas-api` dos veces, cerrar la primera, `Llamar` sigue llegando a la segunda).
- [ ] **Step 2: Pruebas que fallan** (`SeguridadHubTests`, Review Focus)
  - `Un_usuario_con_origen_no_permitido_es_rechazado` (`Origin: http://evil.test`; la conexión se cierra / `StartAsync` falla).
  - `Un_huesped_no_puede_conectarse`, `Sin_credenciales_no_se_conecta`.
  - `Un_usuario_admin_no_puede_llamar_ni_notificar` (`Llamar`/`Notificar` lanzan `HubException`).
  - `Un_token_de_servicio_no_recibe_avisos_de_recepcion` (un servicio conectado no recibe `"Aviso"`).
  - `Un_token_con_otra_clave_es_rechazado`.
- [ ] **Step 3: Ver que fallan.** Run: `dotnet test comunicaciones-api.Tests`. Expected: error de compilación.
- [ ] **Step 4: Implementar** el proyecto según «Comportamiento». `RegistroServicios` es un singleton con `Registrar(string svc, string connId)`, `Quitar(string svc, string connId)` (solo si coincide), `Buscar(string svc): string?`.
- [ ] **Step 5: Verde.** Run: `dotnet test comunicaciones-api.Tests`. Expected: todas pasan.
- [ ] **Step 6: Commit** `feat(comunicaciones): hub con llamadas entre backends y avisos a recepción`

---

### Task 3: Cliente de la librería (`IComunicaciones`, manejadores, conexión)

**Files:**
- Create: `hotel-comunicaciones/IComunicaciones.cs`, `ManejadoresLlamadas.cs`, `ClienteHub.cs`, `ServiceCollectionExtensions.cs`
- Test: `comunicaciones-api.Tests/ClienteHubTests.cs` (usa `FabricaHub` de Task 2; el test de «hub caído» no necesita servidor)

**Interfaces:**
- Consumes: Task 1 y Task 2 (hub funcionando).
- Produces:
  - `interface IComunicaciones { Task<T?> LlamarAsync<T>(string destino, string metodo, object? payload = null, CancellationToken ct = default); Task LlamarAsync(string destino, string metodo, object? payload = null, CancellationToken ct = default); Task NotificarAsync(string tipo, object? datos); }`. Las llamadas lanzan `LlamadaFallidaException`; **`NotificarAsync` nunca lanza** (registra y sigue).
  - `class ManejadoresLlamadas { void Mapear<TEntrada, TSalida>(string metodo, Func<IServiceProvider, TEntrada, Task<TSalida>> f); void Mapear<TEntrada>(string metodo, Func<IServiceProvider, TEntrada, Task> f); }`. Cada ejecución crea un scope de DI; un `ErrorDeNegocio` se devuelve como `RespuestaLlamada{Ok=false, Codigo="negocio", Estado, Mensaje}` y cualquier otra excepción como `Codigo="error"`.
  - `class ComunicacionesOpciones { string HubUrl; Action<HttpConnectionOptions>? ConfigurarTransporte; }`
  - `static IServiceCollection AddComunicaciones(this IServiceCollection s, string servicio, Action<ManejadoresLlamadas>? manejadores = null, Action<ComunicacionesOpciones>? configurar = null)`: lee `HUB_URL` (por defecto `http://localhost:5005/hub`), `JWT_KEY`, `JWT_ISSUER` (`hotel-auth`), `JWT_AUDIENCE` (`hotel-apis`); registra `ClienteHub` como singleton `IComunicaciones` y como `IHostedService`.
  - `ClienteHub`: conexión con `AccessTokenProvider` que genera un `TokenServicio` nuevo en cada conexión, `Transports = WebSockets`, `SkipNegotiation = true`, reconexión automática infinita (con espera creciente hasta 10 s) y un bucle de conexión inicial que no bloquea el arranque; `On<string, JsonElement, Task<RespuestaLlamada>>("Ejecutar", …)` despacha a los manejadores.

- [ ] **Step 1: Pruebas que fallan** (`ClienteHubTests`)
  - `Una_llamada_de_un_cliente_a_otro_devuelve_el_resultado_tipado` (dos `ClienteHub` reales contra `FabricaHub`; manejador `TieneVigentes` devuelve `true`).
  - `Un_ErrorDeNegocio_del_destino_llega_como_LlamadaFallida_con_su_estado_y_mensaje` (409, «ocupada»).
  - `Una_excepcion_inesperada_del_destino_llega_como_error_sin_detalles`.
  - `Con_el_destino_desconectado_se_lanza_LlamadaFallida_503`.
  - Review Focus «hub caído»: `Sin_hub_las_llamadas_fallan_con_503_y_Notificar_no_lanza` y `Al_volver_el_hub_el_cliente_reconecta_y_las_llamadas_funcionan` (hub arrancado más tarde con el mismo puerto/factory, sin reiniciar el cliente; espera máxima 15 s).
  - `Los_manejadores_resuelven_servicios_del_scope` (manejador que pide un servicio registrado como `Scoped`).
- [ ] **Step 2: Ver que fallan.** Run: `dotnet test comunicaciones-api.Tests --filter ClienteHubTests`. Expected: error de compilación.
- [ ] **Step 3: Implementar** los tipos de Interfaces en `hotel-comunicaciones`.
- [ ] **Step 4: Verde.** Run: `dotnet test comunicaciones-api.Tests` y `dotnet test hotel-comunicaciones.Tests`. Expected: todas pasan.
- [ ] **Step 5: Commit** `feat(comunicaciones): cliente del hub, manejadores y reconexión`

---

### Task 4: `reservas-api` — manejadores, check-in/out por el hub y avisos

**Files:**
- Modify: `reservas-api/ReservasApi.csproj` (referencia a `../hotel-comunicaciones/HotelComunicaciones.csproj`), `Program.cs`, `Controllers/ReservasController.cs`, `Controllers/MisReservasController.cs`
- Create: `reservas-api/Services/ManejadoresReservas.cs`
- Create: `reservas-api.Tests/ReservasApi.Tests.csproj` (como `habitaciones-api.Tests`, referencia a `ReservasApi.csproj`), `Ayudas.cs` (`ComunicacionesFalsa : IComunicaciones` que registra llamadas y avisos, con respuestas y fallos configurables; `DbQueFalla : ReservasDbContext`), `ManejadoresTests.cs`, `CambiarEstadoTests.cs`

**Interfaces:**
- Consumes: Task 3 (`IComunicaciones`, `ManejadoresLlamadas`, `AddComunicaciones`), contrato de Task 1.
- Produces: `static class ManejadoresReservas { static void Registrar(ManejadoresLlamadas m); static Task<bool> TieneVigentes(ReservasDbContext db, ConsultaVigentes c); static Task<bool> HuespedAlojado(ReservasDbContext db, HuespedAlojadoDto c) }` registrados como `Metodos.ReservasTieneVigentes` y `Metodos.ReservasHuespedAlojado`. «Vigente» = estado `Confirmada` o `Check-in` con `FechaSalida >= hoy`; «huésped alojado» = reserva de esa habitación en `Check-in`. Los controladores reciben `IComunicaciones` en el constructor.
- `Program.cs`: `b.Services.AddComunicaciones(Servicios.Reservas, ManejadoresReservas.Registrar)` y `AddControllers(o => o.Filters.Add<LlamadaFallidaFilter>())`.

Comportamiento de `ReservasController.CambiarEstado`: deja de escribir `habitaciones`. La habitación se lee con `AsNoTracking`. Check-in: valida como hoy (fecha, «Mantenimiento»/inexistente) y llama a `Metodos.HabitacionesCambiarEstado` con `CambiarEstadoHabitacion(id, "Ocupada", "reservas")` **antes** de guardar la reserva; si `SaveChangesAsync` falla, intenta devolver la habitación a su estado previo y relanza. Check-out: igual con `"Limpieza"`. Tras guardar, `NotificarAsync` con `Eventos.CheckIn`/`CheckOut`; al pasar a «Cancelada» (staff) y en `MisReservasController.Cancelar`, `Eventos.ReservaCancelada`; al crear (staff y `MisReservasController.Crear`), `Eventos.ReservaNueva`. Datos del aviso: `{ reservaId, habitacion (número), cliente (nombre completo) }` en minúsculas camelCase.

- [ ] **Step 1: Pruebas que fallan** (`ManejadoresTests`, InMemory)
  - `TieneVigentes_por_habitacion_cuenta_Confirmada_y_Check_in_con_salida_futura`; `TieneVigentes_ignora_Cancelada_Check_out_y_salidas_pasadas`; `TieneVigentes_por_cliente`; `TieneVigentes_sin_habitacion_ni_cliente_lanza_ErrorDeNegocio_400`; `HuespedAlojado_solo_con_reserva_en_Check_in`.
- [ ] **Step 2: Pruebas que fallan** (`CambiarEstadoTests`, llamando al controlador con `ComunicacionesFalsa`)
  - `Check_in_llama_a_habitaciones_con_Ocupada_y_origen_reservas_y_guarda_la_reserva`.
  - `Check_in_en_Mantenimiento_se_rechaza_sin_llamar_a_habitaciones` (409, reserva sigue `Confirmada`).
  - Review Focus: `Si_habitaciones_falla_el_check_in_no_cambia_la_reserva` (la falsa lanza `LlamadaFallidaException`; la reserva sigue `Confirmada`).
  - Review Focus: `Si_guardar_la_reserva_falla_se_revierte_la_habitacion` (`DbQueFalla`; segunda llamada con el estado previo; la excepción se relanza).
  - `Check_out_pide_Limpieza`; `Cancelar_notifica_ReservaCancelada`; `Check_in_notifica_CheckIn_con_habitacion_y_cliente`; `Crear_notifica_ReservaNueva`.
- [ ] **Step 3: Ver que fallan.** Run: `dotnet test reservas-api.Tests`. Expected: error de compilación.
- [ ] **Step 4: Implementar** según Interfaces y Comportamiento.
- [ ] **Step 5: Verde.** Run: `dotnet test reservas-api.Tests`. Expected: todas pasan.
- [ ] **Step 6: Commit** `feat(reservas): llamadas y avisos por el servicio de comunicaciones`

---

### Task 5: `habitaciones-api` — `CambiarEstado` por el hub y consultas a reservas

**Files:**
- Modify: `habitaciones-api/HabitacionesApi.csproj`, `Program.cs`, `Controllers/HabitacionesController.cs`
- Create: `habitaciones-api/Services/ManejadoresHabitaciones.cs`
- Modify: `habitaciones-api.Tests/Ayudas.cs` (añadir `ComunicacionesFalsa` equivalente a la de Task 4 y usarla donde se construya `HabitacionesController`), `habitaciones-api.Tests/ApiFactory` (sustituir `IComunicaciones` por la falsa)
- Test: `habitaciones-api.Tests/ManejadoresTests.cs`, `ReservasPorHubTests.cs`

**Interfaces:**
- Consumes: Task 3; las firmas de Task 1 (`Metodos.ReservasTieneVigentes`, `ReservasHuespedAlojado`, `CambiarEstadoHabitacion`, `ConsultaVigentes`, `HuespedAlojadoDto`).
- Produces: `static class ManejadoresHabitaciones { static void Registrar(ManejadoresLlamadas m); static Task CambiarEstado(HabitacionesDbContext db, CambiarEstadoHabitacion c) }` registrado como `Metodos.HabitacionesCambiarEstado`. Reglas: estado fuera de `EstadosHabitacion.Validos` → `ErrorDeNegocio(400, "Estado no válido.")`; `Origen != "reservas"` → `ErrorDeNegocio(400, "Origen no válido.")`; habitación inexistente → `ErrorDeNegocio(404, "Habitación no encontrada.")`; si no, fija el estado y guarda, **sin** aplicar la regla de huésped alojado.
- `HabitacionesController` recibe `IComunicaciones`; `HuespedAlojado` y `TieneReservasVigentes` (privados, con SQL) se reemplazan por llamadas a `Servicios.Reservas`; conserva mensajes y condiciones (`HuespedAlojado` solo si el estado actual es «Ocupada»).

- [ ] **Step 1: Pruebas que fallan** (`ManejadoresTests`): estado válido guarda; estado inválido, origen distinto de `reservas` y habitación inexistente dan los errores de arriba; permite pasar de «Ocupada» a «Limpieza» aunque haya una reserva en `Check-in` (la regla no se aplica).
- [ ] **Step 2: Pruebas que fallan** (`ReservasPorHubTests`, controlador con `ComunicacionesFalsa`): `Desactivar_pregunta_a_reservas_y_rechaza_si_hay_vigentes` (llamada a `reservas-api` con `ConsultaVigentes(habitacionId, null)`, 409 con el mensaje actual); `Actualizar_a_inactiva_con_vigentes_se_rechaza`; `PATCH_estado_de_una_habitacion_ocupada_con_huesped_alojado_se_rechaza` (409 con el mensaje de huésped alojado); `Si_el_servicio_no_esta_disponible_la_accion_responde_503` (con el filtro, via `ApiFactory` y una llamada HTTP real al `DELETE`); ningún método del controlador usa ya `SqlQuery`.
- [ ] **Step 3: Ver que fallan.** Run: `dotnet test habitaciones-api.Tests`. Expected: errores de compilación / fallos.
- [ ] **Step 4: Implementar.** `Program.cs`: `AddComunicaciones(Servicios.Habitaciones, ManejadoresHabitaciones.Registrar)` y el filtro `LlamadaFallidaFilter` en `AddControllers`.
- [ ] **Step 5: Verde.** Run: `dotnet test habitaciones-api.Tests`. Expected: las 66 pruebas anteriores más las nuevas pasan.
- [ ] **Step 6: Commit** `feat(habitaciones): estado y consultas de reservas por el servicio de comunicaciones`

---

### Task 6: `clientes-api` — `RegistrarHuesped`, `QuitarFicha` y consulta a reservas

**Files:**
- Modify: `clientes-api/ClientesApi.csproj`, `Program.cs`, `Controllers/ClientesController.cs`
- Create: `clientes-api/Services/ManejadoresClientes.cs`
- Create: `clientes-api.Tests/ClientesApi.Tests.csproj` (como `habitaciones-api.Tests`), `Ayudas.cs` (`ComunicacionesFalsa`), `ManejadoresTests.cs`, `ReservasPorHubTests.cs`

**Interfaces:**
- Consumes: Task 3 y contrato de Task 1 (`RegistrarHuespedDto`, `RegistroHuespedResultado`, `QuitarFichaDto`, `ConsultaVigentes`).
- Produces: `static class ManejadoresClientes { static void Registrar(ManejadoresLlamadas m); static Task<RegistroHuespedResultado> RegistrarHuesped(ClientesDbContext db, RegistrarHuespedDto d); static Task QuitarFicha(ClientesDbContext db, QuitarFichaDto d) }` registrados como `Metodos.ClientesRegistrarHuesped` y `ClientesQuitarFicha`.
- `RegistrarHuesped` replica la lógica actual de `AuthController.Registro` sobre clientes, con estos errores `ErrorDeNegocio(409, …)`: correo asociado a otra ficha → «Ese correo ya está asociado a otro cliente.»; documento existente con correo distinto → «Ese documento ya está registrado. Pide a recepción que asocie tu correo o usa el mismo correo de tu ficha.»; si el documento existe y el correo coincide, devuelve `Creada=false`; si no existe, crea la ficha (email en minúsculas, `CreadoEn = UtcNow`) y devuelve `Creada=true`.
- `QuitarFicha` borra la ficha solo si fue creada hace menos de 5 minutos (si no, `ErrorDeNegocio(409, "La ficha no se puede quitar.")`; si no existe, no hace nada).
- `ClientesController` recibe `IComunicaciones`; su `TieneReservasVigentes` (SQL) pasa a llamar a `Servicios.Reservas` con `ConsultaVigentes(null, id)`.

- [ ] **Step 1: Pruebas que fallan** (`ManejadoresTests`): `Crea_la_ficha_nueva_con_correo_en_minusculas_y_Creada_true`; `Enlaza_la_ficha_existente_si_el_correo_coincide_con_Creada_false`; `Rechaza_el_documento_existente_con_otro_correo` y `Rechaza_el_correo_de_otra_ficha` (409 + mensajes exactos); `QuitarFicha_borra_una_ficha_reciente`, `QuitarFicha_rechaza_una_ficha_antigua`, `QuitarFicha_de_una_ficha_inexistente_no_falla`.
- [ ] **Step 2: Pruebas que fallan** (`ReservasPorHubTests`): `Desactivar_con_reservas_vigentes_responde_409_con_el_mensaje_actual` y `Actualizar_a_inactivo_con_vigentes_se_rechaza` (falsa responde `true`); `Desactivar_sin_vigentes_desactiva`; la llamada lleva `ConsultaVigentes(null, clienteId)`.
- [ ] **Step 3: Ver que fallan.** Run: `dotnet test clientes-api.Tests`. Expected: error de compilación.
- [ ] **Step 4: Implementar** según Interfaces. `Program.cs`: `AddComunicaciones(Servicios.Clientes, ManejadoresClientes.Registrar)` y el filtro.
- [ ] **Step 5: Verde.** Run: `dotnet test clientes-api.Tests`. Expected: todas pasan.
- [ ] **Step 6: Commit** `feat(clientes): registro de huéspedes y consultas por el servicio de comunicaciones`

---

### Task 7: `auth-api` — registro por el hub y aviso de huésped nuevo

**Files:**
- Modify: `auth-api/AuthApi.csproj`, `Program.cs`, `Controllers/AuthController.cs` (constructor y `Registro`), `Data/AuthDbContext.cs` y `Models/` (quitar `Clientes`/`ClienteReg` si ya nadie los usa; comprobar con búsqueda)
- Modify: `auth-api.Tests/Ayuda.cs` (el helper `Controlador` pasa una `ComunicacionesFalsa`), crear `auth-api.Tests/ComunicacionesFalsa.cs`
- Test: `auth-api.Tests/RegistroTests.cs`

**Interfaces:**
- Consumes: Task 3 y contrato de Task 1 (`RegistrarHuespedDto`, `RegistroHuespedResultado`, `QuitarFichaDto`, `Eventos.HuespedRegistrado`).
- Produces: `AuthController(AuthDbContext db, IConfiguration cfg, IComunicaciones com)`.
- `Registro`: correo ya en `usuarios` → 409 «Ya existe una cuenta con ese correo.»; llama a `Servicios.Clientes` / `Metodos.ClientesRegistrarHuesped`; si la ficha ya tenía cuenta (`usuarios.ClienteId == resultado.ClienteId`) → 409 «Ese documento ya tiene una cuenta.»; guarda el usuario con `Nombre = "{Nombres} {Apellidos}"`; si guardar falla y `Creada` es `true`, intenta `ClientesQuitarFicha` (los errores de esa llamada se ignoran) y relanza la excepción original; tras guardar, `NotificarAsync(Eventos.HuespedRegistrado, new { nombre })` y devuelve la cookie como hoy.

- [ ] **Step 1: Pruebas que fallan** (`RegistroTests`, controlador + `ComunicacionesFalsa`): `Registro_llama_a_clientes_con_los_datos_y_crea_el_usuario_huesped_con_su_clienteId`; `Registro_con_correo_existente_en_usuarios_responde_409_sin_llamar`; `Un_conflicto_de_negocio_de_clientes_se_propaga_con_su_estado_y_mensaje` (la falsa lanza `LlamadaFallidaException` 409); `Si_la_ficha_ya_tiene_cuenta_responde_409`; `Si_guardar_el_usuario_falla_y_la_ficha_fue_creada_se_pide_quitarla` (y no se pide si `Creada=false`); `El_fallo_al_quitar_la_ficha_no_oculta_el_error_original`; `Registro_notifica_HuespedRegistrado`; `Si_el_servicio_no_esta_disponible_no_se_crea_el_usuario`.
- [ ] **Step 2: Ver que fallan.** Run: `dotnet test auth-api.Tests`. Expected: error de compilación.
- [ ] **Step 3: Implementar.** `Program.cs`: `AddComunicaciones(Servicios.Auth)` (sin manejadores) y `LlamadaFallidaFilter` en `AddControllers`.
- [ ] **Step 4: Verde.** Run: `dotnet test auth-api.Tests`. Expected: las 12 pruebas anteriores más las nuevas pasan.
- [ ] **Step 5: Commit** `feat(auth): registro de huéspedes por el servicio de comunicaciones`

---

### Task 8: Avisos en `hotel-ui` y en los módulos

**Files:**
- Modify: `hotel-ui/package.json` (dependencia `@microsoft/signalr` 8.0.7), `hotel-ui/src/index.js`, `hotel-ui/src/components/AppShell.jsx`, `hotel-ui/src/theme.css`
- Create: `hotel-ui/src/avisos.js`, `hotel-ui/src/components/CampanaAvisos.jsx`
- Test: `hotel-ui/src/avisos.test.js`, `hotel-ui/src/components/CampanaAvisos.test.jsx`
- Modify: `habitaciones-front/src/App.jsx`, `clientes-front/src/App.jsx`, `reservas-front/src/App.jsx` y sus `.env.example` (`VITE_COMUNICACIONES_URL=http://localhost:5005/hub`)

**Interfaces:**
- Produces (exportado desde `hotel-ui`): `textoAviso(aviso: {tipo, datos}) : string` («Nueva reserva · hab. 201 · Ana Pérez», «Check-in · …», «Check-out · …», «Reserva cancelada · …», «Huésped registrado · …», y «Aviso» para tipos desconocidos); `crearConexionAvisos(url): { iniciar(): Promise<void>, alAviso(fn): void, detener(): Promise<void> }` (WebSockets, `skipNegotiation`, reconexión automática, `withCredentials`); `useAvisos(url, { crear = crearConexionAvisos } = {}) : { avisos, sinLeer, marcarLeidos }` (máximo 20 avisos, el más reciente primero); `<CampanaAvisos url />`: botón con contador `sinLeer` y lista desplegable; abrirla marca como leídos.
- `AppShell` acepta la prop opcional `acciones` (se pinta antes del usuario); cada módulo pasa `acciones={<CampanaAvisos url={COMUNICACIONES_URL} />}` con `import.meta.env.VITE_COMUNICACIONES_URL ?? 'http://localhost:5005/hub'`.

- [ ] **Step 1: Pruebas que fallan.** `textoAviso`: un caso por tipo y uno desconocido. `useAvisos` con una conexión falsa inyectada: `Agrega_el_aviso_recibido_al_principio_y_cuenta_sin_leer`, `marcarLeidos_pone_el_contador_en_cero`, `Guarda_como_maximo_20`, `Detiene_la_conexion_al_desmontar`, `Si_iniciar_falla_no_lanza_y_la_pantalla_sigue` (Review Focus «hub caído»). `CampanaAvisos`: muestra el contador, abre la lista con los textos y marca leídos; sin avisos muestra «Sin avisos». `AppShell`: pinta `acciones` cuando se da y no cambia nada cuando no.
- [ ] **Step 2: Ver que fallan.** Run: `cd hotel-ui && npm test`. Expected: FAIL (módulos inexistentes).
- [ ] **Step 3: Implementar** los módulos de Interfaces; `npm install` para añadir la dependencia.
- [ ] **Step 4: Verde.** Run: `cd hotel-ui && npm test` (las 79 anteriores más las nuevas) y `npm run build` en `habitaciones-front`, `clientes-front` y `reservas-front`. Expected: pasan y compilan.
- [ ] **Step 5: Commit** `feat(ui): campana de avisos en tiempo real para recepción`

---

### Task 9: Docker, README, guardia de cableado y verificación de extremo a extremo

**Files:**
- Modify: `docker-compose.yml`, `docker/front.Dockerfile` (instalar las dependencias de `hotel-ui` antes de compilar un front: `RUN npm ci --omit=dev --prefix /src/hotel-ui`, solo si hace falta; ver Step 3), `README.md`, `hotel-security.Tests/ProgramWiringTests.cs`
- Create: `comunicaciones-api/.env` (**no se versiona**; copiar `JWT_KEY`, `JWT_ISSUER`, `JWT_AUDIENCE` de `auth-api/.env` sin imprimirlos, y `CORS_ORIGINS` con los tres módulos)

**Interfaces:**
- Consumes: todo lo anterior.
- Produces: servicio `comunicaciones-api` en el compose (build con `api.Dockerfile`, `API_DIR=comunicaciones-api`, `ASSEMBLY=ComunicacionesApi`, `env_file: ./comunicaciones-api/.env`, `ports: ["127.0.0.1:5005:8080"]`, healthcheck del ancla `x-api`); los 4 backends con `environment: HUB_URL: http://comunicaciones-api:8080/hub`; los 3 módulos con `VITE_COMUNICACIONES_URL=http://localhost:5005/hub` en `VITE_VARS`.

- [ ] **Step 1: Prueba de cableado que falla** en `ProgramWiringTests`: `Los_4_backends_se_registran_en_el_servicio_de_comunicaciones` (cada `Program.cs` contiene `AddComunicaciones(Servicios.<Nombre>`) y `El_hub_aplica_CORS_CSRF_y_autenticacion_en_ese_orden`. Run: `dotnet test hotel-security.Tests`. Expected: FAIL antes de los cambios previos / PASS tras ellos; si ya pasan, comprobar con una mutación (quitar `AddComunicaciones` de un `Program.cs`) que fallan.
- [ ] **Step 2: Compose y README.** Añadir lo de Interfaces; README: sección «Comunicaciones» (qué es el hub, las 4 llamadas, avisos, `HUB_URL`, puerto 5005, que sin hub las llamadas devuelven 503 y los avisos no llegan) y actualizar la tabla de puertos y la de Docker.
- [ ] **Step 3: Construir y levantar.** Run: `docker compose up -d --build`; esperar 40 s. Expected: los 10 servicios `healthy`. Si el build de un front falla por `@microsoft/signalr` no resuelto, aplicar la instalación de `hotel-ui` en `front.Dockerfile` y ledgerarlo como decisión.
- [ ] **Step 4: Verificar de extremo a extremo** (navegador y `curl`, base de datos real; revertir lo creado):
  - Los 4 backends aparecen conectados (`Llamar` desde una prueba rápida o los logs del hub) y `/health` del hub responde.
  - Check-in y check-out de una reserva de prueba desde `reservas-front`: la habitación pasa a «Ocupada» y luego a «Limpieza» (visible en `habitaciones-front`) y la campana de otro navegador/pestaña con sesión de recepción recibe «Check-in» y «Check-out».
  - Desactivar una habitación con reserva vigente da 409 con el mensaje actual (vía `reservas-api`).
  - Registro de un huésped de prueba desde el portal: se crea cliente y usuario, la campana recibe «Huésped registrado»; después borrar el usuario y la ficha de prueba de la base.
  - `docker compose stop comunicaciones-api`: el check-in responde 503 «Servicio de comunicaciones no disponible.» y la reserva sigue `Confirmada`; `start` de nuevo y, sin reiniciar nada, el check-in funciona.
  - Un `Origin` ajeno con la cookie no abre el hub (cliente WebSocket de prueba).
- [ ] **Step 5: Suites completas.** Run: `dotnet test` en `hotel-comunicaciones.Tests`, `comunicaciones-api.Tests`, `reservas-api.Tests`, `habitaciones-api.Tests`, `clientes-api.Tests`, `auth-api.Tests`, `hotel-security.Tests`; `npm test` en `hotel-ui` y `landing-front`. Expected: todo en verde.
- [ ] **Step 6: Commit** `feat(docker): servicio de comunicaciones en el compose y documentación`
