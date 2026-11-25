using HabitacionesApi.Data;
using HabitacionesApi.Models;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Data;
using HotChocolate.Types;
using Microsoft.EntityFrameworkCore;

namespace HabitacionesApi.GraphQL;

public record HabitacionInput(string Numero, string Tipo, int Piso, int Capacidad, decimal PrecioNoche,
    string Estado, string? Descripcion, bool Activo = true);

[Authorize(Roles = new[] { "admin", "recepcion" })]
public class Query
{
    [UseOffsetPaging(MaxPageSize = 100, IncludeTotalCount = true)]
    [UseFiltering, UseSorting]
    public IQueryable<Habitacion> Habitaciones([Service(ServiceKind.Synchronized)] HabitacionesDbContext db) =>
        db.Habitaciones.AsNoTracking();

    public Task<Habitacion?> HabitacionPorId(Guid id, [Service(ServiceKind.Synchronized)] HabitacionesDbContext db) =>
        db.Habitaciones.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id);
}

[Authorize(Roles = new[] { "admin", "recepcion" })]
public class Mutation
{
    private static GraphQLException Error(string msg) =>
        new(ErrorBuilder.New().SetMessage(msg).Build());

    private static void Validar(HabitacionInput d)
    {
        if (!EstadosHabitacion.Validos.Contains(d.Estado)) throw Error("Estado no válido.");
        if (!new[] { "Sencilla", "Doble", "Familiar", "Suite" }.Contains(d.Tipo)) throw Error("Tipo de habitación no válido.");
        if (!System.Text.RegularExpressions.Regex.IsMatch(d.Numero.Trim(), "^[A-Za-z0-9-]{1,10}$")) throw Error("Número no válido.");
        if (d.Piso is < 0 or > 50) throw Error("El piso debe estar entre 0 y 50.");
        if (d.Capacidad is < 1 or > 10) throw Error("La capacidad debe estar entre 1 y 10.");
        if (d.PrecioNoche is < 1000 or > 50_000_000) throw Error("El precio debe estar entre $1.000 y $50.000.000.");
        if (d.Descripcion?.Length > 500) throw Error("La descripción admite máximo 500 caracteres.");
    }

    private static void Map(HabitacionInput d, Habitacion h)
    {
        h.Numero = d.Numero.Trim(); h.Tipo = d.Tipo; h.Piso = d.Piso; h.Capacidad = d.Capacidad;
        h.PrecioNoche = d.PrecioNoche; h.Estado = d.Estado; h.Descripcion = d.Descripcion; h.Activo = d.Activo;
    }

    public async Task<Habitacion> CrearHabitacion(HabitacionInput input, [Service] HabitacionesDbContext db)
    {
        Validar(input);
        if (await db.Habitaciones.AnyAsync(h => h.Numero == input.Numero.Trim())) throw Error("Ya existe una habitación con ese número.");
        var h = new Habitacion { Id = Guid.NewGuid(), CreadoEn = DateTime.UtcNow };
        Map(input, h);
        db.Habitaciones.Add(h);
        await db.SaveChangesAsync();
        return h;
    }

    public async Task<Habitacion> ActualizarHabitacion(Guid id, HabitacionInput input, [Service] HabitacionesDbContext db)
    {
        Validar(input);
        var h = await db.Habitaciones.FindAsync(id) ?? throw Error("Habitación no encontrada.");
        if (await db.Habitaciones.AnyAsync(x => x.Numero == input.Numero.Trim() && x.Id != id)) throw Error("Ya existe otra habitación con ese número.");
        if (input.Estado != h.Estado && h.Estado == "Ocupada") throw Error("La habitación está ocupada: haz primero el check-out.");
        Map(input, h);
        await db.SaveChangesAsync();
        return h;
    }

    [Authorize(Roles = new[] { "admin" })]
    public async Task<bool> DesactivarHabitacion(Guid id, [Service] HabitacionesDbContext db)
    {
        var h = await db.Habitaciones.FindAsync(id) ?? throw Error("Habitación no encontrada.");
        if (h.Estado == "Ocupada") throw Error("No se puede dar de baja: la habitación está ocupada.");
        h.Activo = false;
        await db.SaveChangesAsync();
        return true;
    }
}