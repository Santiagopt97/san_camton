using System.Text.Json;
using HotelComunicaciones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ComunicacionesApi;

// Entran los backends (token de servicio) y el personal de recepción (cookie de sesión)
[Authorize(Roles = "servicio,admin,recepcion")]
public class HotelHub(RegistroServicios registro, IConfiguration config, ILogger<HotelHub> log) : Hub
{
    public const string GrupoRecepcion = "recepcion";

    private string? Servicio => Context.User?.IsInRole("servicio") == true ? Context.User.FindFirst("svc")?.Value : null;

    public override async Task OnConnectedAsync()
    {
        if (Context.User?.IsInRole("servicio") == true)
        {
            if (Servicio is null || !Servicios.Todos.Contains(Servicio)) { Context.Abort(); return; }
            registro.Registrar(Servicio, Context.ConnectionId);
        }
        else await Groups.AddToGroupAsync(Context.ConnectionId, GrupoRecepcion);
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Servicio is not null) registro.Quitar(Servicio, Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    // Reenvía la llamada al backend destino y devuelve su respuesta; los fallos de infraestructura vuelven como códigos, no como excepciones
    [Authorize(Roles = "servicio")]
    public async Task<RespuestaLlamada> Llamar(string destino, string metodo, JsonElement payload)
    {
        if (!Servicios.Todos.Contains(destino)) return Fallo(Codigos.Error, "Servicio desconocido.");
        var id = registro.Buscar(destino);
        if (id is null) return Fallo(Codigos.DestinoDesconectado, $"{destino} no está conectado.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Context.ConnectionAborted);
        cts.CancelAfter(config.GetValue("Llamadas:TiempoMaximoMs", 5000));
        try
        {
            return await Clients.Client(id).InvokeAsync<RespuestaLlamada>("Ejecutar", metodo, payload, cts.Token);
        }
        // SignalR convierte la cancelación en HubException («Invocation canceled by the server»), no en OperationCanceledException
        catch (Exception) when (cts.IsCancellationRequested) { return Fallo(Codigos.TiempoAgotado, $"{destino} no respondió a tiempo."); }
        catch (Exception e)
        {
            log.LogWarning(e, "Falló la llamada {Metodo} a {Destino}", metodo, destino);
            return Fallo(Codigos.Error, "La llamada falló.");
        }
    }

    // Aviso para recepción: sin respuesta, sin reintentos, sin historial
    [Authorize(Roles = "servicio")]
    public Task Notificar(string tipo, JsonElement datos) =>
        Clients.Group(GrupoRecepcion).SendAsync("Aviso", new Aviso(tipo, datos, DateTime.UtcNow));

    private static RespuestaLlamada Fallo(string codigo, string mensaje) => new(false, null, codigo, null, mensaje);
}
