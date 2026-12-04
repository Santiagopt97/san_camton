using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

namespace HotelSecurity;

// Detrás del proxy (y del túnel) las APIs reciben HTTP plano. nginx reenvía el esquema público y la IP del
// visitante en X-Forwarded-*, y el Host original en Host; sin leer el esquema, Request.IsHttps sería falso y la cookie de sesión no saldría Secure.
public static class CabecerasReenviadas
{
    // Las APIs solo son alcanzables desde la red interna de Docker (no publican puertos), por eso se confía
    // en cualquier origen de esas cabeceras: se vacían las listas de proxies y redes conocidos.
    public static ForwardedHeadersOptions Opciones()
    {
        var o = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        };
        o.KnownNetworks.Clear();
        o.KnownProxies.Clear();
        return o;
    }

    // Debe ser el primer middleware: todo lo demás (CORS, Swagger, cookies) debe ver el esquema y el host públicos
    public static IApplicationBuilder UseCabecerasReenviadas(this IApplicationBuilder app) =>
        app.UseForwardedHeaders(Opciones());
}
