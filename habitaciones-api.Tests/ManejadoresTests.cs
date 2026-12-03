using HabitacionesApi.Services;
using HotelComunicaciones;

namespace HabitacionesApi.Tests;

public class ManejadoresTests
{
    [Fact]
    public async Task CambiarEstado_con_origen_reservas_actualiza_el_estado()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);

        await ManejadoresHabitaciones.CambiarEstado(db, new CambiarEstadoHabitacion(h.Id, "Ocupada", "reservas"));

        Assert.Equal("Ocupada", db.Habitaciones.Single(x => x.Id == h.Id).Estado);
    }

    [Fact]
    public async Task CambiarEstado_permite_liberar_una_habitacion_ocupada()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        h.Estado = "Ocupada"; db.SaveChanges();

        await ManejadoresHabitaciones.CambiarEstado(db, new CambiarEstadoHabitacion(h.Id, "Limpieza", "reservas"));

        Assert.Equal("Limpieza", db.Habitaciones.Single(x => x.Id == h.Id).Estado);
    }

    [Fact]
    public async Task CambiarEstado_con_estado_invalido_lanza_400()
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresHabitaciones.CambiarEstado(db, new CambiarEstadoHabitacion(h.Id, "Volando", "reservas")));
        Assert.Equal(400, e.Estado);
        Assert.Equal("Estado no válido.", e.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("otro")]
    public async Task CambiarEstado_con_origen_distinto_de_reservas_lanza_400_y_no_cambia_nada(string? origen)
    {
        using var db = Datos.NuevoDb();
        var h = Datos.Habitacion(db);
        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresHabitaciones.CambiarEstado(db, new CambiarEstadoHabitacion(h.Id, "Ocupada", origen)));
        Assert.Equal(400, e.Estado);
        Assert.Equal("Origen no válido.", e.Message);
        Assert.Equal("Disponible", db.Habitaciones.Single(x => x.Id == h.Id).Estado);
    }

    [Fact]
    public async Task CambiarEstado_de_habitacion_inexistente_lanza_404()
    {
        using var db = Datos.NuevoDb();
        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresHabitaciones.CambiarEstado(db, new CambiarEstadoHabitacion(Guid.NewGuid(), "Ocupada", "reservas")));
        Assert.Equal(404, e.Estado);
        Assert.Equal("Habitación no encontrada.", e.Message);
    }
}
