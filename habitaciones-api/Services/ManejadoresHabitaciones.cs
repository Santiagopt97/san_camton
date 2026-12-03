using HabitacionesApi.Data;
using HabitacionesApi.Models;
using HotelComunicaciones;
using Microsoft.Extensions.DependencyInjection;

namespace HabitacionesApi.Services;

// Lo que habitaciones-api responde a los demás backends a través del servicio de comunicaciones
public static class ManejadoresHabitaciones
{
    // Valor que reservas-api envía en CambiarEstadoHabitacion.Origen
    private const string OrigenReservas = "reservas";

    public static void Registrar(ManejadoresLlamadas m) =>
        m.Mapear<CambiarEstadoHabitacion>(Metodos.HabitacionesCambiarEstado,
            (sp, c) => CambiarEstado(sp.GetRequiredService<HabitacionesDbContext>(), c));

    // Solo reservas-api cambia el estado por esta vía (check-in/out); ya validó que corresponde, por eso no
    // aplica la regla de "huésped alojado", que existe para las ediciones manuales de recepción.
    public static async Task CambiarEstado(HabitacionesDbContext db, CambiarEstadoHabitacion c)
    {
        if (!EstadosHabitacion.Validos.Contains(c.Estado)) throw new ErrorDeNegocio(400, "Estado no válido.");
        if (c.Origen != OrigenReservas) throw new ErrorDeNegocio(400, "Origen no válido.");
        var h = await db.Habitaciones.FindAsync(c.HabitacionId) ?? throw new ErrorDeNegocio(404, "Habitación no encontrada.");
        h.Estado = c.Estado;
        await db.SaveChangesAsync();
    }
}
