using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using HotelComunicaciones;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.IdentityModel.Tokens;

namespace ComunicacionesApi.Tests;

// Arranca el hub en memoria y crea clientes SignalR reales contra él (solo WebSockets, sin negociación)
public sealed class FabricaHub : WebApplicationFactory<Program>
{
    public const string Clave = "clave-de-prueba-de-al-menos-32-caracteres-xx";
    public const string OrigenPermitido = "http://localhost:5174";

    static FabricaHub()
    {
        Environment.SetEnvironmentVariable("JWT_KEY", Clave);
        Environment.SetEnvironmentVariable("JWT_ISSUER", "hotel-auth");
        Environment.SetEnvironmentVariable("JWT_AUDIENCE", "hotel-apis");
        Environment.SetEnvironmentVariable("CORS_ORIGINS", OrigenPermitido);
    }

    public int TiempoMaximoMs { get; init; } = 5000;

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
        builder.UseSetting("Llamadas:TiempoMaximoMs", TiempoMaximoMs.ToString());

    public static string TokenUsuario(string perfil, string? clave = null)
    {
        var cred = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(clave ?? Clave)), SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken("hotel-auth", "hotel-apis", [new("sub", Guid.NewGuid().ToString()), new("role", perfil)],
            expires: DateTime.UtcNow.AddMinutes(10), signingCredentials: cred);
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    // Un backend: se identifica con un token de servicio
    public HubConnection ConectarServicio(string svc, string? token = null)
    {
        token ??= TokenServicio.Crear(svc, Clave, "hotel-auth", "hotel-apis");
        // La fábrica de WebSocket de pruebas no ve las cabeceras que pone el cliente: el token se manda explícito
        return Construir(_ => { }, new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" });
    }

    // Un navegador: cookie de sesión y cabecera Origin
    public HubConnection ConectarUsuario(string perfil, string origen = OrigenPermitido, string? token = null)
    {
        token ??= TokenUsuario(perfil);
        return Construir(_ => { }, new Dictionary<string, string> { ["Cookie"] = $"hotel_token={token}", ["Origin"] = origen });
    }

    public HubConnection Anonimo() => Construir(_ => { }, cabeceras: null);

    private HubConnection Construir(Action<HttpConnectionOptions> configurar, Dictionary<string, string>? cabeceras)
    {
        var server = Server;
        return new HubConnectionBuilder().WithUrl(new Uri(server.BaseAddress, "/hub"), o =>
        {
            o.Transports = HttpTransportType.WebSockets;
            o.SkipNegotiation = true;
            o.HttpMessageHandlerFactory = _ => server.CreateHandler();
            o.WebSocketFactory = async (ctx, ct) =>
            {
                var cliente = server.CreateWebSocketClient();
                cliente.ConfigureRequest = req =>
                {
                    foreach (var (k, v) in cabeceras ?? []) req.Headers[k] = v;
                };
                return await cliente.ConnectAsync(ctx.Uri, ct);
            };
            configurar(o);
        }).Build();
    }
}

public static class Util
{
    public static RespuestaLlamada Ok(object? datos) =>
        new(true, JsonSerializer.SerializeToElement(datos), null, null, null);

    public static JsonElement Json(object? o) => JsonSerializer.SerializeToElement(o);

    // Registra el manejador "Ejecutar" de un backend
    public static void Atender(this HubConnection c, Func<string, JsonElement, Task<RespuestaLlamada>> f) =>
        c.On<string, JsonElement, RespuestaLlamada>("Ejecutar", f);

    public static Task<RespuestaLlamada> Llamar(this HubConnection c, string destino, string metodo, object? payload = null) =>
        c.InvokeAsync<RespuestaLlamada>("Llamar", destino, metodo, Json(payload));
}
