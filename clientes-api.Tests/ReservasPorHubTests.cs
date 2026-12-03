using ClientesApi.Controllers;
using ClientesApi.Models;
using HotelComunicaciones;
using HotelComunicaciones.Pruebas;
using Microsoft.AspNetCore.Mvc;

namespace ClientesApi.Tests;

public class ReservasPorHubTests
{
    [Fact]
    public async Task Desactivar_con_reservas_vigentes_responde_409_con_el_mensaje_actual()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db);
        var com = new ComunicacionesFalsa { Responder = _ => true };

        var r = await new ClientesController(db, com).Desactivar(c.Id);

        var conflicto = Assert.IsType<ConflictObjectResult>(r);
        Assert.Contains("No se puede desactivar: el cliente tiene reservas vigentes.", conflicto.Value!.ToString());
        Assert.True(db.Clientes.Single().Activo);
        var l = Assert.Single(com.Llamadas);
        Assert.Equal(Servicios.Reservas, l.Destino);
        Assert.Equal(Metodos.ReservasTieneVigentes, l.Metodo);
        Assert.Equal(new ConsultaVigentes(null, c.Id), l.Payload);
    }

    [Fact]
    public async Task Actualizar_a_inactivo_con_vigentes_se_rechaza()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db);
        var com = new ComunicacionesFalsa { Responder = _ => true };
        var dto = new ClienteDto { NumeroDocumento = c.NumeroDocumento, Nombres = "Ana", Apellidos = "Pérez", Email = c.Email, Activo = false };

        var r = await new ClientesController(db, com).Actualizar(c.Id, dto);

        Assert.IsType<ConflictObjectResult>(r);
        Assert.True(db.Clientes.Single().Activo);
    }

    [Fact]
    public async Task Desactivar_sin_vigentes_desactiva()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db);
        var com = new ComunicacionesFalsa { Responder = _ => false };

        Assert.IsType<NoContentResult>(await new ClientesController(db, com).Desactivar(c.Id));
        Assert.False(db.Clientes.Single().Activo);
    }

    [Fact]
    public async Task Si_el_hub_no_esta_disponible_no_se_desactiva_y_se_propaga_la_falla()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db);
        var com = new ComunicacionesFalsa { Falla = _ => ComunicacionesFalsa.ServicioNoDisponible() };

        await Assert.ThrowsAsync<LlamadaFallidaException>(() => new ClientesController(db, com).Desactivar(c.Id));
        Assert.True(db.Clientes.Single().Activo);
    }
}
