using System.Net;
using HabitacionesApi.Controllers;
using HabitacionesApi.Models;
using HotelComunicaciones;
using HotelComunicaciones.Pruebas;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace HabitacionesApi.Tests;

public class ReservasPorHubTests
{
    private static HabitacionDto Dto(Habitacion h, string estado, bool activo) => new()
    {
        Numero = h.Numero, Tipo = "Doble", Piso = 1, Capacidad = 2, PrecioNoche = 100000, Estado = estado, Activo = activo,
    };

    [Fact]
    public async Task Desactivar_consulta_a_reservas_por_el_hub_y_bloquea_si_hay_vigentes()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var com = new ComunicacionesFalsa { Responder = _ => true };
        var r = await new HabitacionesController(db, com).Desactivar(h.Id);

        Assert.IsType<ConflictObjectResult>(r);
        Assert.True(db.Habitaciones.Single(x => x.Id == h.Id).Activo);
        var l = Assert.Single(com.Llamadas);
        Assert.Equal(Servicios.Reservas, l.Destino);
        Assert.Equal(Metodos.ReservasTieneVigentes, l.Metodo);
        Assert.Equal(new ConsultaVigentes(h.Id, null), l.Payload);
    }

    [Fact]
    public async Task Desactivar_sin_vigentes_da_de_baja()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var com = new ComunicacionesFalsa { Responder = _ => false };

        Assert.IsType<NoContentResult>(await new HabitacionesController(db, com).Desactivar(h.Id));
        Assert.False(db.Habitaciones.Single(x => x.Id == h.Id).Activo);
    }

    [Fact]
    public async Task Cambiar_estado_de_una_ocupada_pregunta_si_hay_huesped_alojado()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db); h.Estado = "Ocupada"; db.SaveChanges();
        var com = new ComunicacionesFalsa { Responder = _ => true };

        var r = await new HabitacionesController(db, com).CambiarEstado(h.Id, new EstadoDto { Estado = "Limpieza" });

        Assert.IsType<ConflictObjectResult>(r);
        Assert.Equal("Ocupada", db.Habitaciones.Single(x => x.Id == h.Id).Estado);
        var l = Assert.Single(com.Llamadas);
        Assert.Equal(Metodos.ReservasHuespedAlojado, l.Metodo);
        Assert.Equal(new HuespedAlojadoDto(h.Id), l.Payload);
    }

    [Fact]
    public async Task Cambiar_estado_de_una_no_ocupada_no_llama_a_reservas()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var com = new ComunicacionesFalsa();

        Assert.IsType<OkObjectResult>(await new HabitacionesController(db, com).CambiarEstado(h.Id, new EstadoDto { Estado = "Limpieza" }));
        Assert.Empty(com.Llamadas);
    }

    [Fact]
    public async Task Actualizar_que_desactiva_consulta_vigentes_por_el_hub()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var com = new ComunicacionesFalsa { Responder = _ => true };

        var r = await new HabitacionesController(db, com).Actualizar(h.Id, Dto(h, "Disponible", false));

        Assert.IsType<ConflictObjectResult>(r);
        Assert.Equal(Metodos.ReservasTieneVigentes, Assert.Single(com.Llamadas).Metodo);
    }

    [Fact]
    public async Task Si_el_hub_no_esta_disponible_el_controlador_propaga_la_falla()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var com = new ComunicacionesFalsa { Falla = _ => ComunicacionesFalsa.ServicioNoDisponible() };

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => new HabitacionesController(db, com).Desactivar(h.Id));
        Assert.True(db.Habitaciones.Single(x => x.Id == h.Id).Activo);
    }

    [Fact]
    public async Task DELETE_con_el_hub_caido_responde_503_por_HTTP()
    {
        using var f = new ApiFactory();
        var com = new ComunicacionesFalsa { Falla = _ => ComunicacionesFalsa.ServicioNoDisponible() };
        f.Comunicaciones = com;
        var id = f.CrearHabitacion();
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var req = new HttpRequestMessage(HttpMethod.Delete, $"/api/habitaciones/{id}");
        req.Headers.Add("Authorization", $"Bearer {ApiFactory.Token("admin")}");
        req.Headers.Add("X-Requested-With", "hotel-ui");

        var r = await c.SendAsync(req);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Contains(LlamadaFallidaException.MensajeNoDisponible, await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public void El_controlador_ya_no_lee_la_tabla_de_reservas_directamente()
    {
        var ruta = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../habitaciones-api/Controllers/HabitacionesController.cs"));
        var fuente = File.ReadAllText(ruta);
        Assert.DoesNotContain("SqlQuery", fuente);
        Assert.DoesNotContain("public.reservas", fuente);
    }
}
