namespace ComunicacionesApi;

// Las cookies de sesión de todos los puertos de localhost viajan juntas: sin esta comprobación, cualquier página
// de otro origen podría abrir el hub con la sesión de recepción. Los backends (sin navegador) no se ven afectados.
// Se acepta un Origin de la lista (desarrollo, un puerto por front) o el del propio host de la petición: detrás del
// proxy el navegador llega por el dominio público, que cambia en cada arranque del túnel y no puede estar en la lista.
public class OrigenHubMiddleware(RequestDelegate siguiente, string[] origenesPermitidos)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        var esUsuario = ctx.Request.Path.StartsWithSegments("/hub")
            && ctx.User.Identity?.IsAuthenticated == true && !ctx.User.IsInRole("servicio");
        if (esUsuario && !EsOrigenAceptado(ctx))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        return siguiente(ctx);
    }

    private bool EsOrigenAceptado(HttpContext ctx)
    {
        var origen = ctx.Request.Headers.Origin.ToString();
        if (origenesPermitidos.Contains(origen)) return true;
        // Mismo origen: host y puerto del Origin iguales a los de la petición (ya con las cabeceras reenviadas aplicadas)
        return Uri.TryCreate(origen, UriKind.Absolute, out var uri)
            && string.Equals(uri.Authority, ctx.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}
