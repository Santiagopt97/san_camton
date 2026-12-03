using System.Text.Json;

namespace HotelComunicaciones;

// Nombres con los que cada backend se identifica ante el hub (claim `svc` del token de servicio)
public static class Servicios
{
    public const string Auth = "auth-api";
    public const string Clientes = "clientes-api";
    public const string Habitaciones = "habitaciones-api";
    public const string Reservas = "reservas-api";
    public static IReadOnlyList<string> Todos { get; } = [Auth, Clientes, Habitaciones, Reservas];
}

// Métodos que un backend expone a los demás (el prefijo indica quién los atiende)
public static class Metodos
{
    public const string ReservasTieneVigentes = "reservas.tieneVigentes";
    public const string ReservasHuespedAlojado = "reservas.huespedAlojado";
    public const string HabitacionesCambiarEstado = "habitaciones.cambiarEstado";
    public const string ClientesRegistrarHuesped = "clientes.registrarHuesped";
    public const string ClientesQuitarFicha = "clientes.quitarFicha";
}

// Tipos de aviso que recibe recepción
public static class Eventos
{
    public const string ReservaNueva = "reserva.nueva";
    public const string ReservaCancelada = "reserva.cancelada";
    public const string CheckIn = "reserva.checkin";
    public const string CheckOut = "reserva.checkout";
    public const string HuespedRegistrado = "huesped.registrado";
}

public static class Codigos
{
    public const string Negocio = "negocio";
    public const string DestinoDesconectado = "destino_desconectado";
    public const string TiempoAgotado = "tiempo_agotado";
    public const string Error = "error";
}

public record ConsultaVigentes(Guid? HabitacionId, Guid? ClienteId);
public record HuespedAlojadoDto(Guid HabitacionId);
public record CambiarEstadoHabitacion(Guid HabitacionId, string Estado, string? Origen);
public record RegistrarHuespedDto(string TipoDocumento, string NumeroDocumento, string Nombres, string Apellidos, string Email, string? Telefono);
public record RegistroHuespedResultado(Guid ClienteId, bool Creada, string Nombres, string Apellidos);
public record QuitarFichaDto(Guid ClienteId);
public record Aviso(string Tipo, JsonElement Datos, DateTime Fecha);
public record RespuestaLlamada(bool Ok, JsonElement? Datos, string? Codigo, int? Estado, string? Mensaje);
