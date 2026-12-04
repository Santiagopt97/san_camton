namespace ComunicacionesApi;

// Las cookies de sesión de todos los puertos de localhost viajan juntas: sin esta comprobación, cualquier página
// de otro origen podría abrir el hub con la sesión de recepción. Los backends (sin navegador) no se ven afectados.
// Se aceptan los orígenes de la lista y el mismo origen: detrás del proxy reverso, la página y el hub comparten
// dominio (sea cual sea: nombre, IP de la red local…), y una página ajena nunca trae el mismo host en su Origin.
public class OrigenHubMiddleware(RequestDelegate siguiente, string[] origenesPermitidos)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        var esUsuario = ctx.Request.Path.StartsWithSegments("/hub")
            && ctx.User.Identity?.IsAuthenticated == true && !ctx.User.IsInRole("servicio");
        var origen = ctx.Request.Headers.Origin.ToString();
        if (esUsuario && !origenesPermitidos.Contains(origen) && !MismoOrigen(origen, ctx.Request.Host))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        return siguiente(ctx);
    }

    public static bool MismoOrigen(string origen, HostString host) =>
        host.HasValue
        && Uri.TryCreate(origen, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && string.Equals(uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}", host.Value, StringComparison.OrdinalIgnoreCase);
}
