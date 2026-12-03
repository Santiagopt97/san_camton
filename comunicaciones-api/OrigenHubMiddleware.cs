namespace ComunicacionesApi;

// Las cookies de sesión de todos los puertos de localhost viajan juntas: sin esta comprobación, cualquier página
// de otro origen podría abrir el hub con la sesión de recepción. Los backends (sin navegador) no se ven afectados.
public class OrigenHubMiddleware(RequestDelegate siguiente, string[] origenesPermitidos)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        var esUsuario = ctx.Request.Path.StartsWithSegments("/hub")
            && ctx.User.Identity?.IsAuthenticated == true && !ctx.User.IsInRole("servicio");
        if (esUsuario && !origenesPermitidos.Contains(ctx.Request.Headers.Origin.ToString()))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
        return siguiente(ctx);
    }
}
