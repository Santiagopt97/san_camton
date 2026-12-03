using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HotelComunicaciones;

// Lo lanza un manejador para devolver un error de negocio (estado HTTP + mensaje) a quien llama
public class ErrorDeNegocio(int estado, string mensaje) : Exception(mensaje)
{
    public int Estado { get; } = estado;
}

// Lo lanza el cliente cuando una llamada a otro backend no tuvo éxito
public class LlamadaFallidaException(string codigo, int estado, string mensaje) : Exception(mensaje)
{
    public const string MensajeNoDisponible = "Servicio de comunicaciones no disponible.";
    public string Codigo { get; } = codigo;
    public int Estado { get; } = estado;

    // Los errores de negocio conservan estado y mensaje; los de infraestructura son siempre 503 sin detalles internos
    public static LlamadaFallidaException Desde(RespuestaLlamada r) =>
        r.Codigo == Codigos.Negocio
            ? new(Codigos.Negocio, r.Estado ?? 409, r.Mensaje ?? "No se pudo completar la operación.")
            : new(r.Codigo ?? Codigos.Error, 503, MensajeNoDisponible);
}

// Se registra con AddControllers(o => o.Filters.Add<LlamadaFallidaFilter>())
public class LlamadaFallidaFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not LlamadaFallidaException e) return;
        context.Result = new ObjectResult(new { message = e.Message }) { StatusCode = e.Estado };
        context.ExceptionHandled = true;
    }
}
