using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HotelSecurity.Tests;

public class CabecerasReenviadasTests
{
    // Pasa la petición por el middleware real de cabeceras reenviadas con las opciones de la librería
    private static async Task<DefaultHttpContext> ConProxy(Action<DefaultHttpContext> preparar)
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("172.18.0.5"); // red interna de Docker: el proxy
        preparar(ctx);
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(CabecerasReenviadas.Opciones()));
        await middleware.Invoke(ctx);
        return ctx;
    }

    [Fact]
    public async Task Con_X_Forwarded_Proto_https_la_peticion_es_https_y_la_cookie_sale_Secure()
    {
        var ctx = await ConProxy(c =>
        {
            c.Request.Headers["X-Forwarded-Proto"] = "https";
        });

        Assert.True(ctx.Request.IsHttps);
        SesionCookie.Poner(ctx.Response, "t", DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Contains("secure", ctx.Response.Headers.SetCookie.ToString().ToLowerInvariant());
    }

    // nginx reenvía el Host real; un X-Forwarded-Host inventado por el cliente no debe cambiar Request.Host
    [Fact]
    public async Task Un_X_Forwarded_Host_inventado_no_cambia_el_host()
    {
        var ctx = await ConProxy(c =>
        {
            c.Request.Host = new HostString("hotel.local");
            c.Request.Headers["X-Forwarded-Host"] = "evil.example";
        });

        Assert.Equal("hotel.local", ctx.Request.Host.Value);
    }

    [Fact]
    public async Task Sin_cabeceras_reenviadas_la_cookie_no_sale_Secure()
    {
        var ctx = await ConProxy(_ => { });

        Assert.False(ctx.Request.IsHttps);
        SesionCookie.Poner(ctx.Response, "t", DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.DoesNotContain("secure", ctx.Response.Headers.SetCookie.ToString().ToLowerInvariant());
    }
}
