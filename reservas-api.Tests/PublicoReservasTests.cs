using HotelComunicaciones;
using HotelComunicaciones.Pruebas;
using Microsoft.AspNetCore.Mvc;
using ReservasApi.Controllers;
using ReservasApi.Data;
using ReservasApi.Models;
using ReservasApi.Services;

namespace ReservasApi.Tests;

// Reserva desde la landing, sin sesión: la ficha la crea clientes-api por el hub
public class PublicoReservasTests
{
    private static PublicoReservasController Publico(ReservasDbContext db, ComunicacionesFalsa com) =>
        new(db, new ReservaService(db, com), com);

    private static ReservaPublicaDto Pedido(Guid habitacionId, int diasEntrada = 5, int noches = 2) => new()
    {
        HabitacionId = habitacionId, FechaEntrada = Datos.Hoy.AddDays(diasEntrada), FechaSalida = Datos.Hoy.AddDays(diasEntrada + noches),
        Huespedes = 2, TipoDocumento = "CC", NumeroDocumento = " 1234567890 ", Nombres = "Ana", Apellidos = "Pérez",
        Email = " Ana@Correo.com ", Telefono = "",
    };

    // clientes-api responde con la ficha (creada o existente); la ficha debe existir en la tabla que lee reservas
    private static ComunicacionesFalsa ConFicha(ReservasDbContext db, bool creada = true)
    {
        var cliente = Datos.Cliente(db);
        return new ComunicacionesFalsa
        {
            Responder = l => l.Metodo == Metodos.ClientesRegistrarHuesped ? new RegistroHuespedResultado(cliente.Id, creada, "Ana", "Pérez") : null,
        };
    }

    [Fact]
    public async Task Crea_la_reserva_confirmada_pidiendo_la_ficha_a_clientes_y_avisa_a_recepcion()
    {
        using var db = Datos.NuevoDb(); var com = ConFicha(db);
        var h = Datos.Habitacion(db);

        var res = await Publico(db, com).Crear(Pedido(h.Id));

        var comprobante = Assert.IsType<ComprobanteReserva>(Assert.IsType<OkObjectResult>(res).Value);
        Assert.Equal(("201", 2, 200_000m, "Confirmada"), (comprobante.Habitacion, comprobante.Noches, comprobante.Total, comprobante.Estado));
        var llamada = Assert.Single(com.Llamadas);
        Assert.Equal((Servicios.Clientes, Metodos.ClientesRegistrarHuesped), (llamada.Destino, llamada.Metodo));
        Assert.Equal(new RegistrarHuespedDto("CC", "1234567890", "Ana", "Pérez", "ana@correo.com", null), llamada.Payload);
        Assert.Equal(comprobante.Codigo, db.Reservas.Single().Id);
        Assert.Equal(Eventos.ReservaNueva, Assert.Single(com.Avisos).Tipo);
    }

    [Fact]
    public async Task Fechas_ocupadas_se_rechazan_sin_crear_ficha()
    {
        using var db = Datos.NuevoDb(); var com = ConFicha(db);
        var h = Datos.Habitacion(db);
        Datos.Reserva(db, Datos.Cliente(db).Id, h.Id, diasEntrada: 4, noches: 3);

        var res = await Publico(db, com).Crear(Pedido(h.Id));

        Assert.Equal(409, Assert.IsType<ObjectResult>(res).StatusCode);
        Assert.Empty(com.Llamadas);
        Assert.Single(db.Reservas);
    }

    [Fact]
    public async Task Fecha_pasada_se_rechaza_sin_crear_ficha()
    {
        using var db = Datos.NuevoDb(); var com = ConFicha(db);
        var h = Datos.Habitacion(db);

        var res = await Publico(db, com).Crear(Pedido(h.Id, diasEntrada: -3));

        Assert.Equal(400, Assert.IsType<ObjectResult>(res).StatusCode);
        Assert.Empty(com.Llamadas);
    }

    // Review Focus: compensación de la ficha recién creada
    [Fact]
    public async Task Si_falla_el_guardado_quita_la_ficha_recien_creada()
    {
        var db = new DbQueFalla(Datos.Opciones()); var com = ConFicha(db);
        var h = Datos.Habitacion(db);
        db.Falla = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Publico(db, com).Crear(Pedido(h.Id)));

        Assert.Equal([Metodos.ClientesRegistrarHuesped, Metodos.ClientesQuitarFicha], com.Llamadas.Select(l => l.Metodo));
        Assert.Empty(com.Avisos);
    }

    [Fact]
    public async Task Si_falla_el_guardado_no_quita_una_ficha_que_ya_existia()
    {
        var db = new DbQueFalla(Datos.Opciones()); var com = ConFicha(db, creada: false);
        var h = Datos.Habitacion(db);
        db.Falla = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Publico(db, com).Crear(Pedido(h.Id)));

        Assert.Equal([Metodos.ClientesRegistrarHuesped], com.Llamadas.Select(l => l.Metodo));
    }

    [Fact]
    public async Task Si_clientes_no_esta_disponible_no_se_crea_la_reserva()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa { Falla = _ => ComunicacionesFalsa.ServicioNoDisponible() };
        var h = Datos.Habitacion(db);

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => Publico(db, com).Crear(Pedido(h.Id)));

        Assert.Empty(db.Reservas);
    }

    [Fact]
    public async Task Disponibles_excluye_las_habitaciones_ocupadas_y_calcula_el_total()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var libre = Datos.Habitacion(db, "201"); var ocupada = Datos.Habitacion(db, "202");
        Datos.Reserva(db, Datos.Cliente(db).Id, ocupada.Id, diasEntrada: 5, noches: 2);

        var res = await Publico(db, com).Disponibles(Datos.Hoy.AddDays(5), Datos.Hoy.AddDays(8), 2);

        var lista = Assert.IsAssignableFrom<IEnumerable<HabitacionDisponible>>(Assert.IsType<OkObjectResult>(res).Value);
        var h = Assert.Single(lista);
        Assert.Equal((libre.Id, 3, 300_000m), (h.Id, h.Noches, h.Total));
    }

    [Fact]
    public void El_documento_y_el_correo_se_validan_como_en_el_registro()
    {
        var dto = Pedido(Guid.NewGuid());
        dto.NumeroDocumento = "12AB"; dto.Email = "sin-arroba";
        var errores = dto.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(dto)).ToList();
        Assert.Equal(2, errores.Count);
    }
}
