using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.RegularExpressions;

namespace ReservasApi.Models;

public static class EstadosReserva
{
    public static readonly string[] Validos = ["Confirmada", "Check-in", "Check-out", "Cancelada"];
}

[Table("reservas", Schema = "public")]
public class Reserva
{
    [Column("id")] public Guid Id { get; set; }
    [Column("cliente_id")] public Guid ClienteId { get; set; }
    [Column("habitacion_id")] public Guid HabitacionId { get; set; }
    [Column("fecha_entrada")] public DateOnly FechaEntrada { get; set; }
    [Column("fecha_salida")] public DateOnly FechaSalida { get; set; }
    [Column("huespedes")] public int Huespedes { get; set; } = 1;
    [Column("total")] public decimal Total { get; set; }
    [Column("estado")] public string Estado { get; set; } = "Confirmada";
    [Column("notas")] public string? Notas { get; set; }
    [Column("creado_en")] public DateTime CreadoEn { get; set; } = DateTime.UtcNow;
}

// Vistas de solo lectura de las tablas de otros módulos (misma base de datos)
[Table("clientes", Schema = "public")]
public class ClienteRef
{
    [Column("id")] public Guid Id { get; set; }
    [Column("nombres")] public string Nombres { get; set; } = "";
    [Column("apellidos")] public string Apellidos { get; set; } = "";
    [Column("numero_documento")] public string NumeroDocumento { get; set; } = "";
    [Column("activo")] public bool Activo { get; set; }
}

[Table("habitaciones", Schema = "public")]
public class HabitacionRef
{
    [Column("id")] public Guid Id { get; set; }
    [Column("numero")] public string Numero { get; set; } = "";
    [Column("tipo")] public string Tipo { get; set; } = "";
    [Column("capacidad")] public int Capacidad { get; set; }
    [Column("precio_noche")] public decimal PrecioNoche { get; set; }
    [Column("estado")] public string Estado { get; set; } = "";
    [Column("activo")] public bool Activo { get; set; }
}

[Table("habitacion_imagenes", Schema = "public")]
public class HabitacionImagenRef
{
    [Column("id")] public Guid Id { get; set; }
    [Column("habitacion_id")] public Guid HabitacionId { get; set; }
    [Column("url")] public string Url { get; set; } = "";
    [Column("orden")] public int Orden { get; set; }
    [Column("creado_en")] public DateTime CreadoEn { get; set; }
}

public class ReservaDto
{
    [Required] public Guid ClienteId { get; set; }
    [Required] public Guid HabitacionId { get; set; }
    [Required] public DateOnly FechaEntrada { get; set; }
    [Required] public DateOnly FechaSalida { get; set; }
    [Range(1, 20)] public int Huespedes { get; set; } = 1;
    [MaxLength(500)] public string? Notas { get; set; }
}

public class EstadoDto { [Required] public string Estado { get; set; } = ""; }

public record ReservaVista(Guid Id, Guid ClienteId, Guid HabitacionId, DateOnly FechaEntrada, DateOnly FechaSalida,
    int Huespedes, decimal Total, string Estado, string? Notas, string Cliente, string Habitacion, string Tipo);

public class ReservaHuespedDto
{
    [Required] public Guid HabitacionId { get; set; }
    [Required] public DateOnly FechaEntrada { get; set; }
    [Required] public DateOnly FechaSalida { get; set; }
    [Range(1, 20)] public int Huespedes { get; set; } = 1;
    [MaxLength(500)] public string? Notas { get; set; }
}

// Reserva desde la landing: datos de la estadía y del huésped (mismas reglas que el registro de auth-api)
public class ReservaPublicaDto : IValidatableObject
{
    [Required] public Guid HabitacionId { get; set; }
    [Required] public DateOnly FechaEntrada { get; set; }
    [Required] public DateOnly FechaSalida { get; set; }
    [Range(1, 20, ErrorMessage = "El número de huéspedes debe estar entre 1 y 20.")] public int Huespedes { get; set; } = 1;
    [MaxLength(500)] public string? Notas { get; set; }

    [Required(ErrorMessage = "El tipo de documento es obligatorio."), RegularExpression("^(CC|CE|TI|PA)$", ErrorMessage = "Tipo de documento no válido.")]
    public string TipoDocumento { get; set; } = "CC";
    [Required(ErrorMessage = "El número de documento es obligatorio."), MaxLength(30)] public string NumeroDocumento { get; set; } = "";
    [Required(ErrorMessage = "Los nombres son obligatorios."), MaxLength(80), RegularExpression(@"^\p{L}[\p{L}\s'.-]*$", ErrorMessage = "Los nombres solo pueden contener letras.")]
    public string Nombres { get; set; } = "";
    [Required(ErrorMessage = "Los apellidos son obligatorios."), MaxLength(80), RegularExpression(@"^\p{L}[\p{L}\s'.-]*$", ErrorMessage = "Los apellidos solo pueden contener letras.")]
    public string Apellidos { get; set; } = "";
    [Required(ErrorMessage = "El correo es obligatorio."), MaxLength(120)] public string Email { get; set; } = "";
    [MaxLength(30)] public string? Telefono { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext _)
    {
        var doc = NumeroDocumento.Trim();
        var ok = TipoDocumento == "PA" ? Regex.IsMatch(doc, @"^[A-Za-z0-9]{5,20}$") : Regex.IsMatch(doc, @"^\d{5,12}$");
        if (!ok) yield return new ValidationResult("Número de documento no válido para el tipo seleccionado.", [nameof(NumeroDocumento)]);
        if (!Regex.IsMatch(Email.Trim(), @"^[^\s@]+@[^\s@]+\.[^\s@]{2,}$"))
            yield return new ValidationResult("El correo no es válido.", [nameof(Email)]);
        if (!string.IsNullOrWhiteSpace(Telefono) && !Regex.IsMatch(Telefono.Trim(), @"^\+?[0-9][0-9\s()-]{6,19}$"))
            yield return new ValidationResult("El teléfono no es válido.", [nameof(Telefono)]);
    }
}

// Lo que ve quien reserva desde la landing
public record ComprobanteReserva(Guid Codigo, string Habitacion, string Tipo, DateOnly FechaEntrada, DateOnly FechaSalida,
    int Noches, int Huespedes, decimal Total, string Estado);
