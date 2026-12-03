using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HotelComunicaciones;

public class ComunicacionesOpciones
{
    public string HubUrl { get; set; } = "http://localhost:5005/hub";
    // Para pruebas: permite sustituir el transporte (se invoca después de fijar AccessTokenProvider)
    public Action<HttpConnectionOptions>? ConfigurarTransporte { get; set; }
}

// Conexión permanente de un backend al hub: atiende las llamadas que recibe y hace las suyas
public sealed class ClienteHub : BackgroundService, IComunicaciones, IAsyncDisposable
{
    private static readonly TimeSpan TiempoMaximoLlamada = TimeSpan.FromSeconds(10);

    private readonly ManejadoresLlamadas _manejadores;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ClienteHub> _log;
    private readonly HubConnection _conexion;

    public ClienteHub(string servicio, ManejadoresLlamadas manejadores, IServiceScopeFactory scopes, ComunicacionesOpciones opciones,
        string jwtKey, string issuer, string audience, ILogger<ClienteHub> log)
    {
        _manejadores = manejadores; _scopes = scopes; _log = log;
        _conexion = new HubConnectionBuilder()
            .WithUrl(opciones.HubUrl, o =>
            {
                o.Transports = HttpTransportType.WebSockets;
                o.SkipNegotiation = true;
                // Token nuevo en cada conexión y reconexión: dura 10 minutos
                o.AccessTokenProvider = () => Task.FromResult<string?>(TokenServicio.Crear(servicio, jwtKey, issuer, audience));
                opciones.ConfigurarTransporte?.Invoke(o);
            })
            .WithAutomaticReconnect(new ReintentoSiempre())
            .Build();
        _conexion.On<string, JsonElement, RespuestaLlamada>("Ejecutar", Ejecutar);
    }

    public bool Conectado => _conexion.State == HubConnectionState.Connected;

    // La conexión inicial se reintenta sin bloquear el arranque del backend; después reconecta SignalR
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        for (var intento = 0; !ct.IsCancellationRequested; intento++)
        {
            try { await _conexion.StartAsync(ct); return; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                _log.LogDebug(e, "No se pudo conectar con el servicio de comunicaciones; se reintenta");
                try { await Task.Delay(ReintentoSiempre.Espera(intento), ct); } catch (OperationCanceledException) { return; }
            }
        }
    }

    public async Task<T?> LlamarAsync<T>(string destino, string metodo, object? payload = null, CancellationToken ct = default)
    {
        var r = await Invocar(destino, metodo, payload, ct);
        return r.Datos is null ? default : r.Datos.Value.Deserialize<T>(ManejadoresLlamadas.Json);
    }

    public async Task LlamarAsync(string destino, string metodo, object? payload = null, CancellationToken ct = default) =>
        await Invocar(destino, metodo, payload, ct);

    public async Task NotificarAsync(string tipo, object? datos)
    {
        if (!Conectado) return;
        try
        {
            using var cts = new CancellationTokenSource(TiempoMaximoLlamada);
            await _conexion.InvokeAsync("Notificar", tipo, JsonSerializer.SerializeToElement(datos, ManejadoresLlamadas.Json), cts.Token);
        }
        catch (Exception e) { _log.LogWarning(e, "No se pudo enviar el aviso {Tipo}", tipo); }
    }

    private async Task<RespuestaLlamada> Invocar(string destino, string metodo, object? payload, CancellationToken ct)
    {
        if (!Conectado) throw new LlamadaFallidaException(Codigos.DestinoDesconectado, 503, LlamadaFallidaException.MensajeNoDisponible);
        RespuestaLlamada r;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TiempoMaximoLlamada);
            r = await _conexion.InvokeAsync<RespuestaLlamada>("Llamar", destino, metodo,
                JsonSerializer.SerializeToElement(payload, ManejadoresLlamadas.Json), cts.Token);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _log.LogWarning(e, "Falló la llamada {Metodo} a {Destino}", metodo, destino);
            throw new LlamadaFallidaException(Codigos.Error, 503, LlamadaFallidaException.MensajeNoDisponible);
        }
        return r.Ok ? r : throw LlamadaFallidaException.Desde(r);
    }

    private async Task<RespuestaLlamada> Ejecutar(string metodo, JsonElement payload)
    {
        if (!_manejadores.TryObtener(metodo, out var manejador))
            return new(false, null, Codigos.Error, 404, $"Método desconocido: {metodo}");
        using var scope = _scopes.CreateScope();
        try
        {
            var resultado = await manejador(scope.ServiceProvider, payload);
            return new(true, resultado is null ? null : JsonSerializer.SerializeToElement(resultado, ManejadoresLlamadas.Json), null, null, null);
        }
        catch (ErrorDeNegocio e) { return new(false, null, Codigos.Negocio, e.Estado, e.Message); }
        catch (Exception e)
        {
            _log.LogError(e, "Error al atender {Metodo}", metodo);
            return new(false, null, Codigos.Error, 500, "Error interno.");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await _conexion.StopAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _conexion.DisposeAsync();
        Dispose();
    }

    private sealed class ReintentoSiempre : IRetryPolicy
    {
        public static TimeSpan Espera(int intento) => TimeSpan.FromSeconds(Math.Min(10, 1 + intento));
        public TimeSpan? NextRetryDelay(RetryContext c) => Espera((int)Math.Min(c.PreviousRetryCount, 20));
    }
}
