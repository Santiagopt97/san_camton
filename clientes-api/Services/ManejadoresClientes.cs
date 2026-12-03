using ClientesApi.Data;
using ClientesApi.Models;
using HotelComunicaciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClientesApi.Services;

// Lo que clientes-api responde a los demás backends a través del servicio de comunicaciones
public static class ManejadoresClientes
{
    // Una ficha solo se puede quitar poco después de crearla: es la compensación de un registro que falló en auth-api
    private static readonly TimeSpan VidaMaximaParaQuitar = TimeSpan.FromMinutes(5);

    public static void Registrar(ManejadoresLlamadas m)
    {
        m.Mapear<RegistrarHuespedDto, RegistroHuespedResultado>(Metodos.ClientesRegistrarHuesped,
            (sp, d) => RegistrarHuesped(sp.GetRequiredService<ClientesDbContext>(), d));
        m.Mapear<QuitarFichaDto>(Metodos.ClientesQuitarFicha,
            (sp, d) => QuitarFicha(sp.GetRequiredService<ClientesDbContext>(), d));
    }

    // Crea la ficha del huésped que se registra, o enlaza la que recepción ya creó si el correo coincide
    public static async Task<RegistroHuespedResultado> RegistrarHuesped(ClientesDbContext db, RegistrarHuespedDto d)
    {
        var email = d.Email.Trim().ToLower();
        var doc = d.NumeroDocumento.Trim();

        if (await db.Clientes.AnyAsync(c => c.Email != null && c.Email.ToLower() == email && c.NumeroDocumento != doc))
            throw new ErrorDeNegocio(409, "Ese correo ya está asociado a otro cliente.");

        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.NumeroDocumento == doc);
        if (cliente is not null)
        {
            if (!string.Equals(cliente.Email, email, StringComparison.OrdinalIgnoreCase))
                throw new ErrorDeNegocio(409, "Ese documento ya está registrado. Pide a recepción que asocie tu correo o usa el mismo correo de tu ficha.");
            return new(cliente.Id, false, cliente.Nombres, cliente.Apellidos);
        }

        cliente = new Cliente
        {
            Id = Guid.NewGuid(), TipoDocumento = d.TipoDocumento, NumeroDocumento = doc,
            Nombres = d.Nombres.Trim(), Apellidos = d.Apellidos.Trim(), Email = email,
            Telefono = string.IsNullOrWhiteSpace(d.Telefono) ? null : d.Telefono.Trim(), CreadoEn = DateTime.UtcNow,
        };
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();
        return new(cliente.Id, true, cliente.Nombres, cliente.Apellidos);
    }

    public static async Task QuitarFicha(ClientesDbContext db, QuitarFichaDto d)
    {
        var cliente = await db.Clientes.FindAsync(d.ClienteId);
        if (cliente is null) return;
        if (DateTime.UtcNow - cliente.CreadoEn > VidaMaximaParaQuitar)
            throw new ErrorDeNegocio(409, "La ficha no se puede quitar.");
        db.Clientes.Remove(cliente);
        await db.SaveChangesAsync();
    }
}
