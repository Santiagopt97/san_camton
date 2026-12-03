using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace HotelComunicaciones.Tests;

public class ErroresTests
{
    private static ExceptionContext Contexto(Exception ex) =>
        new(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = ex };

    private static (int? Estado, string Mensaje) Resultado(ExceptionContext c)
    {
        var o = Assert.IsType<ObjectResult>(c.Result);
        var mensaje = (string)o.Value!.GetType().GetProperty("message")!.GetValue(o.Value)!;
        return (o.StatusCode, mensaje);
    }

    [Fact]
    public void El_filtro_convierte_una_llamada_fallida_en_su_estado_y_mensaje()
    {
        var c = Contexto(new LlamadaFallidaException(Codigos.Negocio, 409, "La habitación está ocupada."));
        new LlamadaFallidaFilter().OnException(c);

        Assert.True(c.ExceptionHandled);
        Assert.Equal((409, "La habitación está ocupada."), Resultado(c));
    }

    [Theory]
    [InlineData(Codigos.DestinoDesconectado)]
    [InlineData(Codigos.TiempoAgotado)]
    [InlineData(Codigos.Error)]
    public void Los_codigos_de_infraestructura_dan_503(string codigo)
    {
        var r = new RespuestaLlamada(false, null, codigo, 500, "detalle interno");
        var c = Contexto(LlamadaFallidaException.Desde(r));
        new LlamadaFallidaFilter().OnException(c);

        Assert.Equal((503, "Servicio de comunicaciones no disponible."), Resultado(c));
    }

    [Fact]
    public void Un_error_de_negocio_conserva_estado_y_mensaje_al_convertirse()
    {
        var e = LlamadaFallidaException.Desde(new RespuestaLlamada(false, null, Codigos.Negocio, 404, "No existe."));
        Assert.Equal(404, e.Estado);
        Assert.Equal("No existe.", e.Message);
    }

    [Fact]
    public void El_filtro_ignora_otras_excepciones()
    {
        var c = Contexto(new InvalidOperationException("x"));
        new LlamadaFallidaFilter().OnException(c);
        Assert.False(c.ExceptionHandled);
    }
}
