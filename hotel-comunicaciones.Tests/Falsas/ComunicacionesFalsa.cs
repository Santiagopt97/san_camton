namespace HotelComunicaciones.Pruebas;

public record LlamadaRegistrada(string Destino, string Metodo, object? Payload);
public record AvisoRegistrado(string Tipo, object? Datos);

// IComunicaciones para pruebas de los backends: registra llamadas y avisos y permite fijar respuestas y fallos.
// Este archivo se enlaza (<Compile Include=...>) en los proyectos de prueba de cada backend.
public sealed class ComunicacionesFalsa : IComunicaciones
{
    public List<LlamadaRegistrada> Llamadas { get; } = [];
    public List<AvisoRegistrado> Avisos { get; } = [];

    // Resultado que devuelve LlamarAsync<T> (por defecto, default(T))
    public Func<LlamadaRegistrada, object?>? Responder { get; set; }

    // Excepción que lanza la llamada número N (empezando en 1); null = no falla
    public Func<int, Exception?>? Falla { get; set; }

    public Task<T?> LlamarAsync<T>(string destino, string metodo, object? payload = null, CancellationToken ct = default)
    {
        var llamada = Registrar(destino, metodo, payload);
        var r = Responder?.Invoke(llamada);
        return Task.FromResult(r is null ? default : (T?)r);
    }

    public Task LlamarAsync(string destino, string metodo, object? payload = null, CancellationToken ct = default)
    {
        Registrar(destino, metodo, payload);
        return Task.CompletedTask;
    }

    public Task NotificarAsync(string tipo, object? datos)
    {
        Avisos.Add(new(tipo, datos));
        return Task.CompletedTask;
    }

    private LlamadaRegistrada Registrar(string destino, string metodo, object? payload)
    {
        var llamada = new LlamadaRegistrada(destino, metodo, payload);
        Llamadas.Add(llamada);
        if (Falla?.Invoke(Llamadas.Count) is { } ex) throw ex;
        return llamada;
    }

    public static LlamadaFallidaException ServicioNoDisponible() =>
        new(Codigos.DestinoDesconectado, 503, LlamadaFallidaException.MensajeNoDisponible);
}
