using HotelComunicaciones;
using ReservasApi.Services;

namespace ReservasApi.Tests;

public class ManejadoresTests
{
    [Fact]
    public async Task TieneVigentes_por_habitacion_cuenta_Confirmada_y_Check_in_con_salida_futura()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db); var h1 = Datos.Habitacion(db, "101"); var h2 = Datos.Habitacion(db, "102"); var h3 = Datos.Habitacion(db, "103");
        Datos.Reserva(db, c.Id, h1.Id, "Confirmada", diasEntrada: 2);
        Datos.Reserva(db, c.Id, h2.Id, "Check-in", diasEntrada: -1);

        Assert.True(await ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(h1.Id, null)));
        Assert.True(await ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(h2.Id, null)));
        Assert.False(await ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(h3.Id, null)));
    }

    [Fact]
    public async Task TieneVigentes_ignora_Cancelada_Check_out_y_salidas_pasadas()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db); var h = Datos.Habitacion(db);
        Datos.Reserva(db, c.Id, h.Id, "Cancelada", diasEntrada: 2);
        Datos.Reserva(db, c.Id, h.Id, "Check-out", diasEntrada: -5, noches: 2);
        Datos.Reserva(db, c.Id, h.Id, "Confirmada", diasEntrada: -10, noches: 2); // salida pasada

        Assert.False(await ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(h.Id, null)));
    }

    [Fact]
    public async Task TieneVigentes_por_cliente()
    {
        using var db = Datos.NuevoDb();
        var ana = Datos.Cliente(db); var luis = Datos.Cliente(db, "Luis", "Gómez"); var h = Datos.Habitacion(db);
        Datos.Reserva(db, ana.Id, h.Id, "Confirmada", diasEntrada: 1);

        Assert.True(await ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(null, ana.Id)));
        Assert.False(await ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(null, luis.Id)));
    }

    [Fact]
    public async Task TieneVigentes_sin_habitacion_ni_cliente_lanza_ErrorDeNegocio_400()
    {
        using var db = Datos.NuevoDb();
        var e = await Assert.ThrowsAsync<ErrorDeNegocio>(() => ManejadoresReservas.TieneVigentes(db, new ConsultaVigentes(null, null)));
        Assert.Equal(400, e.Estado);
    }

    [Fact]
    public async Task HuespedAlojado_solo_con_reserva_en_Check_in()
    {
        using var db = Datos.NuevoDb();
        var c = Datos.Cliente(db); var alojada = Datos.Habitacion(db, "101"); var confirmada = Datos.Habitacion(db, "102");
        Datos.Reserva(db, c.Id, alojada.Id, "Check-in");
        Datos.Reserva(db, c.Id, confirmada.Id, "Confirmada");

        Assert.True(await ManejadoresReservas.HuespedAlojado(db, new HuespedAlojadoDto(alojada.Id)));
        Assert.False(await ManejadoresReservas.HuespedAlojado(db, new HuespedAlojadoDto(confirmada.Id)));
    }
}
