using ClientesApi.Data;
using ClientesApi.Models;
using Microsoft.EntityFrameworkCore;

namespace ClientesApi.Tests;

public static class Datos
{
    public static ClientesDbContext NuevoDb() =>
        new(new DbContextOptionsBuilder<ClientesDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public static Cliente Cliente(ClientesDbContext db, string documento = "1234567890", string? email = "ana@correo.com", DateTime? creadoEn = null)
    {
        var c = new Cliente
        {
            Id = Guid.NewGuid(), NumeroDocumento = documento, Nombres = "Ana", Apellidos = "Pérez",
            Email = email, CreadoEn = creadoEn ?? DateTime.UtcNow,
        };
        db.Clientes.Add(c);
        db.SaveChanges();
        return c;
    }
}
