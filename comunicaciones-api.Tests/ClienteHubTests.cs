using HotelComunicaciones;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace ComunicacionesApi.Tests;

public class ClienteHubTests : IClassFixture<FabricaHub>
{
    private readonly FabricaHub _f;
    public ClienteHubTests(FabricaHub f) => _f = f;

    [Fact]
    public async Task Una_llamada_de_un_cliente_a_otro_devuelve_el_resultado_tipado()
    {
        var clienteId = Guid.NewGuid();
        await using var reservas = await _f.Cliente(Servicios.Reservas, m =>
            m.Mapear<ConsultaVigentes, bool>(Metodos.ReservasTieneVigentes, (_, c) => Task.FromResult(c.ClienteId == clienteId))).Iniciar();
        await using var clientes = await _f.Cliente(Servicios.Clientes).Iniciar();

        Assert.True(await clientes.LlamarAsync<bool>(Servicios.Reservas, Metodos.ReservasTieneVigentes, new ConsultaVigentes(null, clienteId)));
        Assert.False(await clientes.LlamarAsync<bool>(Servicios.Reservas, Metodos.ReservasTieneVigentes, new ConsultaVigentes(null, Guid.NewGuid())));
    }

    [Fact]
    public async Task Un_manejador_sin_resultado_se_llama_con_la_sobrecarga_sin_tipo()
    {
        var recibido = new TaskCompletionSource<CambiarEstadoHabitacion>();
        await using var hab = await _f.Cliente(Servicios.Habitaciones, m =>
            m.Mapear<CambiarEstadoHabitacion>(Metodos.HabitacionesCambiarEstado, (_, c) => { recibido.SetResult(c); return Task.CompletedTask; })).Iniciar();
        await using var reservas = await _f.Cliente(Servicios.Reservas).Iniciar();
        var id = Guid.NewGuid();

        await reservas.LlamarAsync(Servicios.Habitaciones, Metodos.HabitacionesCambiarEstado, new CambiarEstadoHabitacion(id, "Ocupada", "reservas"));

        Assert.Equal(new CambiarEstadoHabitacion(id, "Ocupada", "reservas"), await recibido.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Un_ErrorDeNegocio_del_destino_llega_como_LlamadaFallida_con_su_estado_y_mensaje()
    {
        await using var hab = await _f.Cliente(Servicios.Habitaciones, m =>
            m.Mapear<CambiarEstadoHabitacion>(Metodos.HabitacionesCambiarEstado, (_, _) => throw new ErrorDeNegocio(409, "ocupada"))).Iniciar();
        await using var reservas = await _f.Cliente(Servicios.Reservas).Iniciar();

        var e = await Assert.ThrowsAsync<LlamadaFallidaException>(() =>
            reservas.LlamarAsync(Servicios.Habitaciones, Metodos.HabitacionesCambiarEstado, new CambiarEstadoHabitacion(Guid.NewGuid(), "Ocupada", "reservas")));

        Assert.Equal(409, e.Estado);
        Assert.Equal("ocupada", e.Message);
        Assert.Equal(Codigos.Negocio, e.Codigo);
    }

    [Fact]
    public async Task Una_excepcion_inesperada_del_destino_llega_como_error_sin_detalles()
    {
        await using var hab = await _f.Cliente(Servicios.Habitaciones, m =>
            m.Mapear<HuespedAlojadoDto, bool>(Metodos.ReservasHuespedAlojado, (_, _) => throw new InvalidOperationException("clave secreta del servidor"))).Iniciar();
        await using var reservas = await _f.Cliente(Servicios.Reservas).Iniciar();

        var e = await Assert.ThrowsAsync<LlamadaFallidaException>(() =>
            reservas.LlamarAsync<bool>(Servicios.Habitaciones, Metodos.ReservasHuespedAlojado, new HuespedAlojadoDto(Guid.NewGuid())));

        Assert.Equal(503, e.Estado);
        Assert.Equal(LlamadaFallidaException.MensajeNoDisponible, e.Message);
        Assert.DoesNotContain("secreta", e.ToString());
    }

    [Fact]
    public async Task Con_el_destino_desconectado_se_lanza_LlamadaFallida_503()
    {
        await using var clientes = await _f.Cliente(Servicios.Clientes).Iniciar();

        var e = await Assert.ThrowsAsync<LlamadaFallidaException>(() =>
            clientes.LlamarAsync<bool>(Servicios.Reservas, Metodos.ReservasTieneVigentes, new ConsultaVigentes(null, Guid.NewGuid())));

        Assert.Equal(503, e.Estado);
        Assert.Equal(Codigos.DestinoDesconectado, e.Codigo);
    }

    [Fact]
    public async Task Los_manejadores_resuelven_servicios_del_scope()
    {
        await using var reservas = await _f.Cliente(Servicios.Reservas,
            m => m.Mapear<ConsultaVigentes, int>(Metodos.ReservasTieneVigentes, (sp, _) => Task.FromResult(sp.GetRequiredService<Contador>().Siguiente())),
            sc => sc.AddScoped<Contador>()).Iniciar();
        await using var clientes = await _f.Cliente(Servicios.Clientes).Iniciar();

        var a = await clientes.LlamarAsync<int>(Servicios.Reservas, Metodos.ReservasTieneVigentes, new ConsultaVigentes(null, null));
        var b = await clientes.LlamarAsync<int>(Servicios.Reservas, Metodos.ReservasTieneVigentes, new ConsultaVigentes(null, null));

        Assert.Equal(1, a);
        Assert.Equal(1, b); // un scope nuevo en cada llamada
    }

    // Review Focus: hub caído y reiniciado
    [Fact]
    public async Task Sin_hub_las_llamadas_fallan_con_503_y_Notificar_no_lanza()
    {
        var arriba = false;
        await using var c = _f.Cliente(Servicios.Clientes, hubArriba: () => arriba);
        await c.StartAsync(CancellationToken.None);

        var e = await Assert.ThrowsAsync<LlamadaFallidaException>(() => c.LlamarAsync<bool>(Servicios.Reservas, Metodos.ReservasTieneVigentes));
        Assert.Equal(503, e.Estado);
        Assert.Equal(LlamadaFallidaException.MensajeNoDisponible, e.Message);
        await c.NotificarAsync(Eventos.ReservaNueva, new { x = 1 }); // no lanza
    }

    [Fact]
    public async Task Al_volver_el_hub_el_cliente_reconecta_y_las_llamadas_funcionan()
    {
        var arriba = false;
        await using var reservas = _f.Cliente(Servicios.Reservas, m => m.Mapear<ConsultaVigentes, bool>(Metodos.ReservasTieneVigentes, (_, _) => Task.FromResult(true)), hubArriba: () => arriba);
        await using var clientes = _f.Cliente(Servicios.Clientes, hubArriba: () => arriba);
        await reservas.StartAsync(CancellationToken.None);
        await clientes.StartAsync(CancellationToken.None);
        await Assert.ThrowsAsync<LlamadaFallidaException>(() => clientes.LlamarAsync<bool>(Servicios.Reservas, Metodos.ReservasTieneVigentes));

        arriba = true; // el hub vuelve; nadie reinicia a los clientes
        await reservas.EsperarConexion(TimeSpan.FromSeconds(15));
        await clientes.EsperarConexion(TimeSpan.FromSeconds(15));

        Assert.True(await clientes.LlamarAsync<bool>(Servicios.Reservas, Metodos.ReservasTieneVigentes, new ConsultaVigentes(null, null)));
    }

    [Fact]
    public async Task Notificar_llega_a_recepcion_con_el_tipo_y_los_datos()
    {
        var recibido = new TaskCompletionSource<Aviso>();
        await using var usuario = _f.ConectarUsuario("recepcion");
        usuario.On<Aviso>("Aviso", a => recibido.TrySetResult(a));
        await usuario.StartAsync();
        await using var reservas = await _f.Cliente(Servicios.Reservas).Iniciar();

        await reservas.NotificarAsync(Eventos.CheckIn, new { habitacion = "201", cliente = "Ana" });

        var a = await recibido.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(Eventos.CheckIn, a.Tipo);
        Assert.Equal("Ana", a.Datos.GetProperty("cliente").GetString());
    }
}

public class Contador { private int _n; public int Siguiente() => ++_n; }
