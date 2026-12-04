using HotelComunicaciones;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace ComunicacionesApi.Tests;

// Review Focus: secuestro de WebSocket entre sitios y confusión de roles
public class SeguridadHubTests : IClassFixture<FabricaHub>
{
    private readonly FabricaHub _f;
    public SeguridadHubTests(FabricaHub f) => _f = f;

    [Fact]
    public async Task Un_usuario_con_origen_no_permitido_es_rechazado()
    {
        await using var c = _f.ConectarUsuario("admin", origen: "http://evil.test");
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Un_usuario_sin_origen_es_rechazado()
    {
        await using var c = _f.ConectarUsuario("admin", origen: "");
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    // Detrás del proxy el navegador llega por el dominio público: el Origin es el mismo host de la petición
    [Fact]
    public async Task Acepta_un_Origin_del_mismo_host_que_la_peticion()
    {
        var host = _f.Server.BaseAddress.Authority;
        await using var c = _f.ConectarUsuario("admin", origen: $"http://{host}");
        await c.StartAsync();
        Assert.Equal(HubConnectionState.Connected, c.State);
    }

    [Fact]
    public async Task Rechaza_un_Origin_de_otro_host_aunque_se_parezca()
    {
        var host = _f.Server.BaseAddress.Authority;
        await using var c = _f.ConectarUsuario("admin", origen: $"http://{host}.evil.com");
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Rechaza_un_Origin_que_no_es_una_URL()
    {
        await using var c = _f.ConectarUsuario("admin", origen: "not a url");
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Un_huesped_no_puede_conectarse()
    {
        await using var c = _f.ConectarUsuario("huesped");
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Sin_credenciales_no_se_conecta()
    {
        await using var c = _f.Anonimo();
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Un_token_con_otra_clave_es_rechazado()
    {
        var falso = TokenServicio.Crear(Servicios.Reservas, "otra-clave-distinta-de-al-menos-32-caracteres", "hotel-auth", "hotel-apis");
        await using var c = _f.ConectarServicio(Servicios.Reservas, falso);
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Un_usuario_admin_no_puede_llamar_ni_notificar()
    {
        await using var c = _f.ConectarUsuario("admin");
        await c.StartAsync();

        await Assert.ThrowsAsync<HubException>(() => c.Llamar(Servicios.Reservas, Metodos.ReservasTieneVigentes));
        await Assert.ThrowsAsync<HubException>(() => c.InvokeAsync("Notificar", Eventos.CheckIn, Util.Json(new { })));
    }

    [Fact]
    public async Task Un_token_de_servicio_no_recibe_avisos_de_recepcion()
    {
        var servicioRecibio = false;
        var usuarioRecibio = new TaskCompletionSource();
        await using var servicio = _f.ConectarServicio(Servicios.Habitaciones);
        servicio.On<Aviso>("Aviso", _ => servicioRecibio = true);
        await servicio.StartAsync();
        await using var usuario = _f.ConectarUsuario("recepcion");
        usuario.On<Aviso>("Aviso", _ => usuarioRecibio.TrySetResult());
        await usuario.StartAsync();

        await servicio.InvokeAsync("Notificar", Eventos.ReservaNueva, Util.Json(new { }));
        await usuarioRecibio.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(300);

        Assert.False(servicioRecibio);
    }
}
