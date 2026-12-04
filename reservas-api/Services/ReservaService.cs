using HotelComunicaciones;
using Microsoft.EntityFrameworkCore;
using ReservasApi.Data;
using ReservasApi.Models;

namespace ReservasApi.Services;

// Reglas de negocio compartidas por recepción y por el portal del huésped
public class ReservaService(ReservasDbContext db, IComunicaciones com)
{
    // Aviso a recepción: nunca debe romper la operación que lo origina (ni siquiera si falla leer los nombres)
    public async Task AvisarAsync(string tipo, Reserva r)
    {
        try
        {
            var hab = await db.Habitaciones.AsNoTracking().FirstOrDefaultAsync(h => h.Id == r.HabitacionId);
            var cli = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == r.ClienteId);
            await com.NotificarAsync(tipo, new AvisoReserva(r.Id, hab?.Numero, cli is null ? null : $"{cli.Nombres} {cli.Apellidos}".Trim()));
        }
        catch { /* sin aviso, la operación ya se hizo */ }
    }

    public static DateOnly HoyColombia() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-5));

    // Habitaciones libres para unas fechas y un número de huéspedes (portal del huésped y landing pública)
    public async Task<(int Status, string? Message, IReadOnlyList<HabitacionDisponible> Libres)> DisponiblesAsync(
        DateOnly entrada, DateOnly salida, int huespedes)
    {
        if (salida <= entrada) return (400, "La salida debe ser posterior a la entrada.", []);
        if (entrada < HoyColombia()) return (400, "La fecha de entrada no puede ser pasada.", []);
        if (huespedes is < 1 or > 20) return (400, "El número de huéspedes debe estar entre 1 y 20.", []);
        var noches = salida.DayNumber - entrada.DayNumber;
        var libres = await db.Habitaciones.AsNoTracking()
            .Where(h => h.Activo && h.Estado != "Mantenimiento" && h.Capacidad >= huespedes)
            .Where(h => !db.Reservas.Any(x => x.HabitacionId == h.Id && x.Estado != "Cancelada" && x.Estado != "Check-out"
                && x.FechaEntrada < salida && x.FechaSalida > entrada))
            .OrderBy(h => h.PrecioNoche)
            .Select(h => new { h.Id, h.Numero, h.Tipo, h.Capacidad, h.PrecioNoche })
            .ToListAsync();
        var ids = libres.Select(h => h.Id).ToList();
        var filas = await db.HabitacionImagenes.AsNoTracking().Where(i => ids.Contains(i.HabitacionId))
            .OrderBy(i => i.Orden).ThenBy(i => i.CreadoEn).ToListAsync();
        var urls = filas.ToLookup(i => i.HabitacionId, i => new ImagenUrl(i.Url));
        return (0, null, libres.Select(h => new HabitacionDisponible(h.Id, h.Numero, h.Tipo, h.Capacidad, h.PrecioNoche,
            noches, h.PrecioNoche * noches, urls[h.Id].ToList())).ToList());
    }

    // Reglas de la estadía que no dependen del cliente. Devuelve (0, null, habitación) si todo está bien
    public async Task<(int Status, string? Message, HabitacionRef? Hab)> ValidarEstadia(
        Guid habitacionId, DateOnly entrada, DateOnly salida, int huespedes, Guid? excluir, bool esHuesped)
    {
        if (salida <= entrada) return (400, "La salida debe ser posterior a la entrada.", null);
        if (salida.DayNumber - entrada.DayNumber > 30) return (400, "La estadía máxima es de 30 noches.", null);
        if (esHuesped && entrada > HoyColombia().AddDays(365))
            return (400, "Solo se puede reservar con hasta un año de anticipación.", null);
        if (esHuesped && entrada < HoyColombia())
            return (400, "La fecha de entrada no puede ser pasada.", null);
        var hab = await db.Habitaciones.AsNoTracking().FirstOrDefaultAsync(h => h.Id == habitacionId && h.Activo);
        if (hab is null) return (400, "Habitación no válida o inactiva.", null);
        if (esHuesped && hab.Estado == "Mantenimiento") return (409, "La habitación no está disponible.", null);
        if (huespedes > hab.Capacidad) return (400, $"La habitación admite máximo {hab.Capacidad} huésped(es).", null);
        if (await HayCruce(habitacionId, entrada, salida, excluir))
            return (409, "La habitación ya está reservada en esas fechas.", null);
        return (0, null, hab);
    }

    // Devuelve (0, null) si todo está bien; si no, (código HTTP, mensaje)
    public async Task<(int Status, string? Message)> Aplicar(ReservaDto d, Reserva r, Guid? excluir, bool esHuesped = false)
    {
        if (d.FechaSalida <= d.FechaEntrada) return (400, "La salida debe ser posterior a la entrada.");
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == d.ClienteId && c.Activo);
        if (cliente is null) return (400, "Cliente no válido o inactivo.");
        var (st, msg, hab) = await ValidarEstadia(d.HabitacionId, d.FechaEntrada, d.FechaSalida, d.Huespedes, excluir, esHuesped);
        if (msg is not null) return (st, msg);

        r.ClienteId = d.ClienteId; r.HabitacionId = d.HabitacionId;
        r.FechaEntrada = d.FechaEntrada; r.FechaSalida = d.FechaSalida;
        r.Huespedes = d.Huespedes; r.Notas = d.Notas;
        r.Total = hab!.PrecioNoche * (d.FechaSalida.DayNumber - d.FechaEntrada.DayNumber);
        return (0, null);
    }

    public Task<bool> HayCruce(Guid habitacionId, DateOnly entrada, DateOnly salida, Guid? excluir) =>
        db.Reservas.AnyAsync(x => x.HabitacionId == habitacionId && x.Id != excluir
            && x.Estado != "Cancelada" && x.Estado != "Check-out"
            && x.FechaEntrada < salida && x.FechaSalida > entrada);
}

// Datos del aviso que ve recepción
public record AvisoReserva(Guid ReservaId, string? Habitacion, string? Cliente);

public record ImagenUrl(string Url);
public record HabitacionDisponible(Guid Id, string Numero, string Tipo, int Capacidad, decimal PrecioNoche,
    int Noches, decimal Total, IReadOnlyList<ImagenUrl> Imagenes);
