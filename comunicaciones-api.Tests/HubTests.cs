using System.Text.Json;
using HotelComunicaciones;
using Microsoft.AspNetCore.SignalR.Client;

namespace ComunicacionesApi.Tests;

public class HubTests : IClassFixture<FabricaHub>
{
    private readonly FabricaHub _f;
    public HubTests(FabricaHub f) => _f = f;

    [Fact]
    public async Task Llamar_reenvia_al_destino_y_devuelve_su_respuesta()
    {
        await using var reservas = _f.ConectarServicio(Servicios.Reservas);
        reservas.Atender((metodo, payload) => Task.FromResult(Util.Ok(metodo == Metodos.ReservasTieneVigentes && payload.GetProperty("clienteId").GetGuid() != Guid.Empty)));
        await reservas.StartAsync();
        await using var clientes = _f.ConectarServicio(Servicios.Clientes);
        await clientes.StartAsync();

        var r = await clientes.Llamar(Servicios.Reservas, Metodos.ReservasTieneVigentes, new { clienteId = Guid.NewGuid() });

        Assert.True(r.Ok);
        Assert.True(r.Datos!.Value.GetBoolean());
    }

    [Fact]
    public async Task Llamar_a_un_destino_desconectado_responde_destino_desconectado()
    {
        await using var clientes = _f.ConectarServicio(Servicios.Clientes);
        await clientes.StartAsync();

        var r = await clientes.Llamar(Servicios.Habitaciones, Metodos.HabitacionesCambiarEstado);

        Assert.False(r.Ok);
        Assert.Equal(Codigos.DestinoDesconectado, r.Codigo);
    }

    [Fact]
    public async Task Llamar_con_un_destino_que_no_responde_agota_el_tiempo()
    {
        await using var f = new FabricaHub { TiempoMaximoMs = 300 };
        await using var lento = f.ConectarServicio(Servicios.Reservas);
        lento.Atender(async (_, _) => { await Task.Delay(3000); return Util.Ok(true); });
        await lento.StartAsync();
        await using var clientes = f.ConectarServicio(Servicios.Clientes);
        await clientes.StartAsync();

        var r = await clientes.Llamar(Servicios.Reservas, Metodos.ReservasTieneVigentes);

        Assert.False(r.Ok);
        Assert.Equal(Codigos.TiempoAgotado, r.Codigo);
    }

    [Fact]
    public async Task Llamar_a_un_destino_inexistente_responde_error()
    {
        await using var clientes = _f.ConectarServicio(Servicios.Clientes);
        await clientes.StartAsync();

        var r = await clientes.Llamar("otro-servicio", "x.y");

        Assert.False(r.Ok);
        Assert.Equal(Codigos.Error, r.Codigo);
    }

    [Fact]
    public async Task Notificar_llega_a_los_usuarios_de_recepcion_conectados()
    {
        var admin = new TaskCompletionSource<Aviso>();
        var recepcion = new TaskCompletionSource<Aviso>();
        await using var u1 = _f.ConectarUsuario("admin");
        await using var u2 = _f.ConectarUsuario("recepcion");
        u1.On<Aviso>("Aviso", a => admin.TrySetResult(a));
        u2.On<Aviso>("Aviso", a => recepcion.TrySetResult(a));
        await u1.StartAsync(); await u2.StartAsync();
        await using var reservas = _f.ConectarServicio(Servicios.Reservas);
        await reservas.StartAsync();

        await reservas.InvokeAsync("Notificar", Eventos.CheckIn, Util.Json(new { habitacion = "201" }));

        foreach (var t in new[] { admin, recepcion })
        {
            var a = await t.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(Eventos.CheckIn, a.Tipo);
            Assert.Equal("201", a.Datos.GetProperty("habitacion").GetString());
            Assert.InRange((DateTime.UtcNow - a.Fecha).TotalSeconds, -5, 30);
        }
    }

    // Review Focus: backend reconectado
    [Fact]
    public async Task Al_cerrarse_la_conexion_vieja_no_borra_el_registro_de_la_nueva()
    {
        await using var vieja = _f.ConectarServicio(Servicios.Reservas);
        vieja.Atender((_, _) => Task.FromResult(Util.Ok("vieja")));
        await vieja.StartAsync();
        await using var nueva = _f.ConectarServicio(Servicios.Reservas);
        nueva.Atender((_, _) => Task.FromResult(Util.Ok("nueva")));
        await nueva.StartAsync();
        await using var clientes = _f.ConectarServicio(Servicios.Clientes);
        await clientes.StartAsync();

        await vieja.StopAsync();
        await Task.Delay(300);
        var r = await clientes.Llamar(Servicios.Reservas, Metodos.ReservasTieneVigentes);

        Assert.True(r.Ok);
        Assert.Equal("nueva", r.Datos!.Value.GetString());
    }
}
