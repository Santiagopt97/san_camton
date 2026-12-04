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

    // Detrás del proxy reverso la página y el hub comparten dominio (el servidor de pruebas es http://localhost)
    [Fact]
    public async Task Un_usuario_del_mismo_origen_se_conecta()
    {
        await using var c = _f.ConectarUsuario("recepcion", origen: "http://localhost");
        await c.StartAsync();
    }

    [Theory]
    [InlineData("http://localhost.evil.test")]
    [InlineData("http://evil.test/localhost")]
    [InlineData("http://localhost:8080")]
    [InlineData("null")]
    public async Task Un_origen_parecido_al_host_es_rechazado(string origen)
    {
        await using var c = _f.ConectarUsuario("admin", origen: origen);
        await Assert.ThrowsAnyAsync<Exception>(() => c.StartAsync());
    }

    [Fact]
    public async Task Un_usuario_sin_origen_es_rechazado()
    {
        await using var c = _f.ConectarUsuario("admin", origen: "");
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
