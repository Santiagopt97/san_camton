using HotelComunicaciones;
using Microsoft.EntityFrameworkCore;
using ReservasApi.Data;
using ReservasApi.Models;

namespace ReservasApi.Tests;

// Base de datos que falla al guardar, para probar la compensación
public sealed class DbQueFalla(DbContextOptions<ReservasDbContext> o) : ReservasDbContext(o)
{
    public bool Falla { get; set; }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        Falla ? throw new InvalidOperationException("fallo de base de datos") : base.SaveChangesAsync(cancellationToken);
}

public static class Datos
{
    public static DbContextOptions<ReservasDbContext> Opciones() =>
        new DbContextOptionsBuilder<ReservasDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    public static ReservasDbContext NuevoDb() => new(Opciones());

    public static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    public static ClienteRef Cliente(ReservasDbContext db, string nombres = "Ana", string apellidos = "Pérez")
    {
        var c = new ClienteRef { Id = Guid.NewGuid(), Nombres = nombres, Apellidos = apellidos, NumeroDocumento = Guid.NewGuid().ToString("N")[..8], Activo = true };
        db.Clientes.Add(c); db.SaveChanges();
        return c;
    }

    public static HabitacionRef Habitacion(ReservasDbContext db, string numero = "201", string estado = "Disponible")
    {
        var h = new HabitacionRef { Id = Guid.NewGuid(), Numero = numero, Tipo = "Doble", Capacidad = 2, PrecioNoche = 100_000, Estado = estado, Activo = true };
        db.Habitaciones.Add(h); db.SaveChanges();
        return h;
    }

    public static Reserva Reserva(ReservasDbContext db, Guid clienteId, Guid habitacionId, string estado = "Confirmada", int diasEntrada = -1, int noches = 3)
    {
        var entrada = Hoy.AddDays(diasEntrada);
        var r = new Reserva { Id = Guid.NewGuid(), ClienteId = clienteId, HabitacionId = habitacionId, FechaEntrada = entrada, FechaSalida = entrada.AddDays(noches), Estado = estado };
        db.Reservas.Add(r); db.SaveChanges();
        return r;
    }
}
