using AuthApi.Data;
using AuthApi.Models;
using HotelComunicaciones;
using HotelComunicaciones.Pruebas;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AuthApi.Tests;

public class RegistroTests
{
    private static readonly Guid Ficha = Guid.NewGuid();

    private static RegistroDto Dto(string email = "Ana@Correo.com") => new()
    {
        TipoDocumento = "CC", NumeroDocumento = "1234567890", Nombres = "Ana", Apellidos = "Pérez",
        Email = email, Telefono = "3001234567", Password = Ayuda.Clave,
    };

    private static ComunicacionesFalsa Clientes(bool creada = true) => new()
    {
        Responder = l => l.Metodo == Metodos.ClientesRegistrarHuesped ? new RegistroHuespedResultado(Ficha, creada, "Ana", "Pérez") : null,
    };

    // Contexto cuyo guardado falla (simula una caída de la base de datos al crear el usuario)
    private sealed class DbQueFalla(DbContextOptions<AuthDbContext> o) : AuthDbContext(o)
    {
        public override Task<int> SaveChangesAsync(CancellationToken ct = default) => throw new InvalidOperationException("fallo de base de datos");
    }

    private static DbQueFalla DbFalla() =>
        new(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Registro_llama_a_clientes_con_los_datos_y_crea_el_usuario_huesped_con_su_clienteId()
    {
        using var db = Ayuda.Db();
        var com = Clientes();
        var (c, _) = Ayuda.Controlador(db, com: com);

        var r = await c.Registro(Dto());

        Assert.IsType<NoContentResult>(r);
        var l = Assert.Single(com.Llamadas);
        Assert.Equal(Servicios.Clientes, l.Destino);
        Assert.Equal(Metodos.ClientesRegistrarHuesped, l.Metodo);
        Assert.Equal(new RegistrarHuespedDto("CC", "1234567890", "Ana", "Pérez", "ana@correo.com", "3001234567"), l.Payload);
        var u = db.Usuarios.Single();
        Assert.Equal("huesped", u.Perfil);
        Assert.Equal(Ficha, u.ClienteId);
        Assert.Equal("ana@correo.com", u.Email);
        Assert.Equal("Ana Pérez", u.Nombre);
    }

    [Fact]
    public async Task Registro_con_correo_existente_en_usuarios_responde_409_sin_llamar()
    {
        using var db = Ayuda.Db();
        Ayuda.CrearUsuario(db, "ana@correo.com");
        var com = Clientes();
        var (c, _) = Ayuda.Controlador(db, com: com);

        var r = await c.Registro(Dto());

        Assert.IsType<ConflictObjectResult>(r);
        Assert.Equal("Ya existe una cuenta con ese correo.", Ayuda.Mensaje(r));
        Assert.Empty(com.Llamadas);
    }

    [Fact]
    public async Task Un_conflicto_de_negocio_de_clientes_se_propaga_con_su_estado_y_mensaje()
    {
        using var db = Ayuda.Db();
        var com = new ComunicacionesFalsa { Falla = _ => new LlamadaFallidaException(Codigos.Negocio, 409, "Ese correo ya está asociado a otro cliente.") };
        var (c, _) = Ayuda.Controlador(db, com: com);

        var e = await Assert.ThrowsAsync<LlamadaFallidaException>(() => c.Registro(Dto()));

        Assert.Equal(409, e.Estado);
        Assert.Equal("Ese correo ya está asociado a otro cliente.", e.Message);
        Assert.Empty(db.Usuarios);
    }

    [Fact]
    public async Task Si_la_ficha_ya_tiene_cuenta_responde_409()
    {
        using var db = Ayuda.Db();
        Ayuda.CrearUsuario(db, "otra@correo.com", "huesped", clienteId: Ficha);
        var (c, _) = Ayuda.Controlador(db, com: Clientes(creada: false));

        var r = await c.Registro(Dto());

        Assert.IsType<ConflictObjectResult>(r);
        Assert.Equal("Ese documento ya tiene una cuenta.", Ayuda.Mensaje(r));
        Assert.Single(db.Usuarios);
    }

    [Fact]
    public async Task Si_guardar_el_usuario_falla_y_la_ficha_fue_creada_se_pide_quitarla()
    {
        using var db = DbFalla();
        var com = Clientes(creada: true);
        var (c, _) = Ayuda.Controlador(db, com: com);

        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Registro(Dto()));

        var quitar = com.Llamadas.Single(l => l.Metodo == Metodos.ClientesQuitarFicha);
        Assert.Equal(Servicios.Clientes, quitar.Destino);
        Assert.Equal(new QuitarFichaDto(Ficha), quitar.Payload);
        Assert.Empty(com.Avisos);
    }

    [Fact]
    public async Task Si_guardar_el_usuario_falla_y_la_ficha_ya_existia_no_se_quita()
    {
        using var db = DbFalla();
        var com = Clientes(creada: false);
        var (c, _) = Ayuda.Controlador(db, com: com);

        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Registro(Dto()));

        Assert.DoesNotContain(com.Llamadas, l => l.Metodo == Metodos.ClientesQuitarFicha);
    }

    [Fact]
    public async Task El_fallo_al_quitar_la_ficha_no_oculta_el_error_original()
    {
        using var db = DbFalla();
        var com = Clientes(creada: true);
        com.Falla = n => n == 2 ? ComunicacionesFalsa.ServicioNoDisponible() : null;
        var (c, _) = Ayuda.Controlador(db, com: com);

        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => c.Registro(Dto()));

        Assert.Equal("fallo de base de datos", e.Message);
        Assert.Equal(2, com.Llamadas.Count);
    }

    [Fact]
    public async Task Registro_notifica_HuespedRegistrado()
    {
        using var db = Ayuda.Db();
        var com = Clientes();
        var (c, _) = Ayuda.Controlador(db, com: com);

        await c.Registro(Dto());

        var a = Assert.Single(com.Avisos);
        Assert.Equal(Eventos.HuespedRegistrado, a.Tipo);
        Assert.Equal("Ana Pérez", a.Datos!.GetType().GetProperty("nombre")!.GetValue(a.Datos));
    }

    [Fact]
    public async Task Si_el_servicio_no_esta_disponible_no_se_crea_el_usuario()
    {
        using var db = Ayuda.Db();
        var com = new ComunicacionesFalsa { Falla = _ => ComunicacionesFalsa.ServicioNoDisponible() };
        var (c, _) = Ayuda.Controlador(db, com: com);

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => c.Registro(Dto()));

        Assert.Empty(db.Usuarios);
    }
}
