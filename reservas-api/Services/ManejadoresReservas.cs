using HotelComunicaciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ReservasApi.Data;

namespace ReservasApi.Services;

// Lo que reservas-api responde a los demás backends a través del servicio de comunicaciones
public static class ManejadoresReservas
{
    public static void Registrar(ManejadoresLlamadas m)
    {
        m.Mapear<ConsultaVigentes, bool>(Metodos.ReservasTieneVigentes, (sp, c) => TieneVigentes(sp.GetRequiredService<ReservasDbContext>(), c));
        m.Mapear<HuespedAlojadoDto, bool>(Metodos.ReservasHuespedAlojado, (sp, c) => HuespedAlojado(sp.GetRequiredService<ReservasDbContext>(), c));
    }

    // Vigente = Confirmada o Check-in con la salida de hoy en adelante; filtra por habitación, por cliente o por ambos
    public static async Task<bool> TieneVigentes(ReservasDbContext db, ConsultaVigentes c)
    {
        if (c.HabitacionId is null && c.ClienteId is null) throw new ErrorDeNegocio(400, "Indica una habitación o un cliente.");
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        return await db.Reservas.AnyAsync(r => (r.Estado == "Confirmada" || r.Estado == "Check-in") && r.FechaSalida >= hoy
            && (c.HabitacionId == null || r.HabitacionId == c.HabitacionId)
            && (c.ClienteId == null || r.ClienteId == c.ClienteId));
    }

    public static Task<bool> HuespedAlojado(ReservasDbContext db, HuespedAlojadoDto c) =>
        db.Reservas.AnyAsync(r => r.HabitacionId == c.HabitacionId && r.Estado == "Check-in");
}
