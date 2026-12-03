using ClientesApi.Services;
using HotelComunicaciones;

namespace ClientesApi.Tests;

public class ManejadoresTests
{
    private static RegistrarHuespedDto Dto(string doc = "1234567890", string email = "Ana@Correo.com") =>
        new("CC", doc, " Ana ", " Pérez ", email, " 3001234567 ");

    [Fact]
    public async Task Crea_la_ficha_nueva_con_correo_en_minusculas_y_Creada_true()
    {
        using var db = Datos.NuevoDb();

        var r = await ManejadoresClientes.RegistrarHuesped(db, Dto());

        Assert.True(r.Creada);
        Assert.Equal("Ana", r.Nombres);
        var c = db.Clientes.Single();
        Assert.Equal(r.ClienteId, c.Id);
        Assert.Equal("ana@correo.com", c.Email);
        Assert.Equal("Pérez", c.Apellidos);
        Assert.Equal("3001234567", c.Telefono);
        Assert.True((DateTime.UtcNow - c.CreadoEn).TotalSeconds < 30);
    }

    [Fact]
    public async Task Enlaza_la_ficha_existente_si_el_correo_coincide_con_Creada_false()
    {
        using var db = Datos.NuevoDb();
        var existente = Datos.Cliente(db, "1234567890", "ana@correo.com");

        var r = await ManejadoresClientes.RegistrarHuesped(db, Dto());

        Assert.False(r.Creada);
        Assert.Equal(existente.Id, r.ClienteId);
        Assert.Single(db.Clientes);
    }

    [Fact]
    public async Task Rechaza_el_documento_existente_con_otro_correo()
    {
        using var db = Datos.NuevoDb();
        Datos.Cliente(db, "1234567890", "otro@correo.com");

        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresClientes.RegistrarHuesped(db, Dto()));

        Assert.Equal(409, e.Estado);
        Assert.Equal("Ese documento ya está registrado. Pide a recepción que asocie tu correo o usa el mismo correo de tu ficha.", e.Message);
    }

    [Fact]
    public async Task Rechaza_el_correo_de_otra_ficha()
    {
        using var db = Datos.NuevoDb();
        Datos.Cliente(db, "9999999999", "ana@correo.com");

        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresClientes.RegistrarHuesped(db, Dto()));

        Assert.Equal(409, e.Estado);
        Assert.Equal("Ese correo ya está asociado a otro cliente.", e.Message);
        Assert.Single(db.Clientes);
    }

    [Fact]
    public async Task QuitarFicha_borra_una_ficha_reciente()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db, creadoEn: DateTime.UtcNow.AddMinutes(-1));

        await ManejadoresClientes.QuitarFicha(db, new QuitarFichaDto(c.Id));

        Assert.Empty(db.Clientes);
    }

    [Fact]
    public async Task QuitarFicha_rechaza_una_ficha_antigua()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db, creadoEn: DateTime.UtcNow.AddMinutes(-6));

        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresClientes.QuitarFicha(db, new QuitarFichaDto(c.Id)));

        Assert.Equal(409, e.Estado);
        Assert.Equal("La ficha no se puede quitar.", e.Message);
        Assert.Single(db.Clientes);
    }

    [Fact]
    public async Task QuitarFicha_de_una_ficha_inexistente_no_falla()
    {
        using var db = Datos.NuevoDb();
        await ManejadoresClientes.QuitarFicha(db, new QuitarFichaDto(Guid.NewGuid()));
    }
}
