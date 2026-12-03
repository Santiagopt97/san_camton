namespace HotelComunicaciones;

// Lo que cada backend usa para hablar con los demás a través del servicio de comunicaciones
public interface IComunicaciones
{
    // Las llamadas lanzan LlamadaFallidaException (503 si el servicio o el destino no están disponibles)
    Task<T?> LlamarAsync<T>(string destino, string metodo, object? payload = null, CancellationToken ct = default);
    Task LlamarAsync(string destino, string metodo, object? payload = null, CancellationToken ct = default);

    // Aviso para recepción. Nunca lanza: si el servicio no está disponible, el aviso se pierde sin afectar a la operación
    Task NotificarAsync(string tipo, object? datos);
}
