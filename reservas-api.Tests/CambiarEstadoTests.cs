using System.Security.Claims;
using HotelComunicaciones;
using HotelComunicaciones.Pruebas;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ReservasApi.Controllers;
using ReservasApi.Data;
using ReservasApi.Models;
using ReservasApi.Services;

namespace ReservasApi.Tests;

public class CambiarEstadoTests
{
    private static ReservasController Staff(ReservasDbContext db, ComunicacionesFalsa com) =>
        new(db, new ReservaService(db, com), com);

    private static CambiarEstadoHabitacion Pedido(LlamadaRegistrada l) => Assert.IsType<CambiarEstadoHabitacion>(l.Payload);

    [Fact]
    public async Task Check_in_llama_a_habitaciones_con_Ocupada_y_origen_reservas_y_guarda_la_reserva()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id);

        var res = await Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" });

        Assert.IsType<OkObjectResult>(res);
        var llamada = Assert.Single(com.Llamadas);
        Assert.Equal((Servicios.Habitaciones, Metodos.HabitacionesCambiarEstado), (llamada.Destino, llamada.Metodo));
        Assert.Equal(new CambiarEstadoHabitacion(h.Id, "Ocupada", "reservas"), Pedido(llamada));
        Assert.Equal("Check-in", db.Reservas.Single().Estado);
        Assert.Equal("Disponible", db.Habitaciones.Single().Estado); // reservas ya no escribe la tabla de habitaciones
    }

    [Fact]
    public async Task Check_in_en_Mantenimiento_se_rechaza_sin_llamar_a_habitaciones()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db, estado: "Mantenimiento"); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id);

        var res = await Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" });

        Assert.IsType<ConflictObjectResult>(res);
        Assert.Empty(com.Llamadas);
        Assert.Equal("Confirmada", db.Reservas.Single().Estado);
    }

    // Review Focus: estado a medias
    [Fact]
    public async Task Si_habitaciones_falla_el_check_in_no_cambia_la_reserva()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa { Falla = _ => ComunicacionesFalsa.ServicioNoDisponible() };
        var h = Datos.Habitacion(db); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id);

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" }));

        Assert.Equal("Confirmada", db.Reservas.Single().Estado);
        Assert.Empty(com.Avisos);
    }

    // Review Focus: estado a medias
    [Fact]
    public async Task Si_guardar_la_reserva_falla_se_revierte_la_habitacion()
    {
        using var db = new DbQueFalla(Datos.Opciones()); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id);
        db.Falla = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" }));

        Assert.Equal(2, com.Llamadas.Count);
        Assert.Equal("Ocupada", Pedido(com.Llamadas[0]).Estado);
        Assert.Equal(new CambiarEstadoHabitacion(h.Id, "Disponible", "reservas"), Pedido(com.Llamadas[1]));
        Assert.Empty(com.Avisos);
    }

    // Final review: un tiempo agotado no dice si la habitación llegó a cambiar; se intenta devolverla a su estado
    [Theory]
    [InlineData(Codigos.TiempoAgotado)]
    [InlineData(Codigos.Error)]
    public async Task Si_la_llamada_a_habitaciones_se_agota_se_intenta_devolver_la_habitacion_y_la_reserva_no_cambia(string codigo)
    {
        using var db = Datos.NuevoDb();
        var com = new ComunicacionesFalsa { Falla = n => n == 1 ? new LlamadaFallidaException(codigo, 503, LlamadaFallidaException.MensajeNoDisponible) : null };
        var h = Datos.Habitacion(db); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id);

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" }));

        Assert.Equal("Confirmada", db.Reservas.Single().Estado);
        Assert.Equal(2, com.Llamadas.Count);
        Assert.Equal(new CambiarEstadoHabitacion(h.Id, "Disponible", "reservas"), Pedido(com.Llamadas[1]));
    }

    [Fact]
    public async Task Un_rechazo_de_negocio_de_habitaciones_no_intenta_revertir()
    {
        using var db = Datos.NuevoDb();
        var com = new ComunicacionesFalsa { Falla = _ => new LlamadaFallidaException(Codigos.Negocio, 404, "Habitación no encontrada.") };
        var h = Datos.Habitacion(db); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id);

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" }));

        Assert.Single(com.Llamadas);
    }

    [Fact]
    public async Task Check_out_pide_Limpieza()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db, estado: "Ocupada"); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id, "Check-in");

        await Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-out" });

        Assert.Equal(new CambiarEstadoHabitacion(h.Id, "Limpieza", "reservas"), Pedido(Assert.Single(com.Llamadas)));
        Assert.Equal("Check-out", db.Reservas.Single().Estado);
    }

    [Fact]
    public async Task Check_in_notifica_CheckIn_con_habitacion_y_cliente()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db, "201"); var r = Datos.Reserva(db, Datos.Cliente(db, "Ana", "Pérez").Id, h.Id);

        await Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-in" });

        var aviso = Assert.Single(com.Avisos);
        Assert.Equal(Eventos.CheckIn, aviso.Tipo);
        Assert.Equal(new AvisoReserva(r.Id, "201", "Ana Pérez"), aviso.Datos);
    }

    [Fact]
    public async Task Check_out_notifica_CheckOut()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db, estado: "Ocupada"); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id, "Check-in");

        await Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Check-out" });

        Assert.Equal(Eventos.CheckOut, Assert.Single(com.Avisos).Tipo);
    }

    [Fact]
    public async Task Cancelar_desde_recepcion_notifica_ReservaCancelada_sin_llamar_a_habitaciones()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var h = Datos.Habitacion(db); var r = Datos.Reserva(db, Datos.Cliente(db).Id, h.Id, diasEntrada: 3);

        await Staff(db, com).CambiarEstado(r.Id, new EstadoDto { Estado = "Cancelada" });

        Assert.Empty(com.Llamadas);
        Assert.Equal(Eventos.ReservaCancelada, Assert.Single(com.Avisos).Tipo);
    }

    private static MisReservasController Huesped(ReservasDbContext db, ComunicacionesFalsa com, Guid clienteId)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new("cliente_id", clienteId.ToString())], "t")) };
        return new MisReservasController(db, new ReservaService(db, com)) { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    [Fact]
    public async Task El_huesped_al_cancelar_notifica_ReservaCancelada()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var c = Datos.Cliente(db); var h = Datos.Habitacion(db); var r = Datos.Reserva(db, c.Id, h.Id, diasEntrada: 3);

        var res = await Huesped(db, com, c.Id).Cancelar(r.Id);

        Assert.IsType<OkObjectResult>(res);
        Assert.Equal(Eventos.ReservaCancelada, Assert.Single(com.Avisos).Tipo);
    }

    [Fact]
    public async Task Crear_desde_recepcion_notifica_ReservaNueva()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var c = Datos.Cliente(db); var h = Datos.Habitacion(db, "301");
        var dto = new ReservaDto { ClienteId = c.Id, HabitacionId = h.Id, FechaEntrada = Datos.Hoy.AddDays(5), FechaSalida = Datos.Hoy.AddDays(7), Huespedes = 2 };

        var res = await Staff(db, com).Crear(dto);

        Assert.IsType<CreatedAtActionResult>(res);
        var aviso = Assert.Single(com.Avisos);
        Assert.Equal(Eventos.ReservaNueva, aviso.Tipo);
        Assert.Equal("301", Assert.IsType<AvisoReserva>(aviso.Datos).Habitacion);
    }

    [Fact]
    public async Task El_huesped_al_reservar_notifica_ReservaNueva()
    {
        using var db = Datos.NuevoDb(); var com = new ComunicacionesFalsa();
        var c = Datos.Cliente(db); var h = Datos.Habitacion(db, "302");
        var dto = new ReservaHuespedDto { HabitacionId = h.Id, FechaEntrada = Datos.Hoy.AddDays(5), FechaSalida = Datos.Hoy.AddDays(6), Huespedes = 1 };

        var res = await Huesped(db, com, c.Id).Crear(dto);

        Assert.IsType<OkObjectResult>(res);
        Assert.Equal(Eventos.ReservaNueva, Assert.Single(com.Avisos).Tipo);
    }
}
