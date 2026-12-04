using HotelComunicaciones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ReservasApi.Data;
using ReservasApi.Models;
using ReservasApi.Services;

namespace ReservasApi.Controllers;

// Reserva desde la landing, sin cuenta ni sesión. CORS propio ("publico"): sin credenciales, para que la landing
// no pueda usar la cookie de nadie. La ficha del cliente la crea (o la enlaza, si documento y correo coinciden)
// clientes-api a través del servicio de comunicaciones, igual que en el registro.
[ApiController]
[AllowAnonymous]
[EnableCors("publico")]
[Route("api/publico/reservas")]
public class PublicoReservasController(ReservasDbContext db, ReservaService svc, IComunicaciones com) : ControllerBase
{
    [HttpGet("disponibles")]
    [EnableRateLimiting("publico-lectura")]
    public async Task<IActionResult> Disponibles([FromQuery] DateOnly entrada, [FromQuery] DateOnly salida, [FromQuery] int huespedes = 1)
    {
        var (st, msg, libres) = await svc.DisponiblesAsync(entrada, salida, huespedes);
        return msg is null ? Ok(libres) : StatusCode(st, new { message = msg });
    }

    [HttpPost]
    [EnableRateLimiting("publico-reserva")]
    public async Task<IActionResult> Crear(ReservaPublicaDto dto)
    {
        // Primero lo que no depende del cliente: así una fecha ocupada no deja fichas creadas
        var (st, msg, _) = await svc.ValidarEstadia(dto.HabitacionId, dto.FechaEntrada, dto.FechaSalida, dto.Huespedes, null, esHuesped: true);
        if (msg is not null) return StatusCode(st, new { message = msg });

        var ficha = await com.LlamarAsync<RegistroHuespedResultado>(Servicios.Clientes, Metodos.ClientesRegistrarHuesped,
            new RegistrarHuespedDto(dto.TipoDocumento, dto.NumeroDocumento.Trim(), dto.Nombres.Trim(), dto.Apellidos.Trim(),
                dto.Email.Trim().ToLowerInvariant(), string.IsNullOrWhiteSpace(dto.Telefono) ? null : dto.Telefono.Trim()),
            HttpContext?.RequestAborted ?? default)
            ?? throw new LlamadaFallidaException(Codigos.Error, 503, LlamadaFallidaException.MensajeNoDisponible);

        var d = new ReservaDto { ClienteId = ficha.ClienteId, HabitacionId = dto.HabitacionId, FechaEntrada = dto.FechaEntrada,
            FechaSalida = dto.FechaSalida, Huespedes = dto.Huespedes, Notas = string.IsNullOrWhiteSpace(dto.Notas) ? null : dto.Notas.Trim() };
        var r = new Reserva { Id = Guid.NewGuid(), CreadoEn = DateTime.UtcNow, Estado = "Confirmada" };
        (st, msg) = await svc.Aplicar(d, r, null, esHuesped: true);
        if (msg is not null)
        {
            if (ficha.Creada) await QuitarFichaCreada(ficha.ClienteId);
            return StatusCode(st, new { message = msg });
        }

        db.Reservas.Add(r);
        try { await db.SaveChangesAsync(); }
        catch when (ficha.Creada)
        {
            await QuitarFichaCreada(ficha.ClienteId);
            throw;
        }
        await svc.AvisarAsync(Eventos.ReservaNueva, r);

        // Solo el comprobante: nada de la ficha del cliente (podía existir de antes)
        var hab = await db.Habitaciones.FindAsync(r.HabitacionId);
        return Ok(new ComprobanteReserva(r.Id, hab?.Numero ?? "", hab?.Tipo ?? "", r.FechaEntrada, r.FechaSalida,
            r.FechaSalida.DayNumber - r.FechaEntrada.DayNumber, r.Huespedes, r.Total, r.Estado));
    }

    // Compensación: la ficha recién creada no debe quedar huérfana. Sus errores no ocultan el original.
    private async Task QuitarFichaCreada(Guid clienteId)
    {
        try { await com.LlamarAsync(Servicios.Clientes, Metodos.ClientesQuitarFicha, new QuitarFichaDto(clienteId)); }
        catch { /* la ficha queda; el error que importa es el de la reserva */ }
    }
}
