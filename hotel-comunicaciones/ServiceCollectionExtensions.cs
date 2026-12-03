using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HotelComunicaciones;

public static class ServiceCollectionExtensions
{
    // Conecta el backend `servicio` al hub (HUB_URL, por defecto http://localhost:5005/hub) y registra IComunicaciones.
    // Usa las mismas JWT_KEY / JWT_ISSUER / JWT_AUDIENCE que el resto de las APIs.
    public static IServiceCollection AddComunicaciones(this IServiceCollection services, string servicio,
        Action<ManejadoresLlamadas>? manejadores = null, Action<ComunicacionesOpciones>? configurar = null)
    {
        var opciones = new ComunicacionesOpciones();
        if (Environment.GetEnvironmentVariable("HUB_URL") is { Length: > 0 } url) opciones.HubUrl = url;
        configurar?.Invoke(opciones);
        var m = new ManejadoresLlamadas();
        manejadores?.Invoke(m);

        services.AddSingleton(sp => new ClienteHub(servicio, m, sp.GetRequiredService<IServiceScopeFactory>(), opciones,
            Environment.GetEnvironmentVariable("JWT_KEY") ?? throw new InvalidOperationException("Falta JWT_KEY en el .env"),
            Environment.GetEnvironmentVariable("JWT_ISSUER") ?? "hotel-auth",
            Environment.GetEnvironmentVariable("JWT_AUDIENCE") ?? "hotel-apis",
            sp.GetRequiredService<ILogger<ClienteHub>>()));
        services.AddSingleton<IComunicaciones>(sp => sp.GetRequiredService<ClienteHub>());
        services.AddHostedService(sp => sp.GetRequiredService<ClienteHub>());
        return services;
    }
}
