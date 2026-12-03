using System.IdentityModel.Tokens.Jwt;
using HotelSecurity;
using System.Security.Claims;
using System.Text;
using AuthApi.Data;
using AuthApi.Models;
using HotelComunicaciones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AuthApi.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthDbContext db, IConfiguration cfg, IComunicaciones com) : ControllerBase
{
    [EnableRateLimiting("auth")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var u = await db.Usuarios.FirstOrDefaultAsync(x => x.Email == dto.Email.Trim().ToLower());
        if (u is null || !u.Activo || !BCrypt.Net.BCrypt.Verify(dto.Password, u.PasswordHash))
            return Unauthorized(new { message = "Correo o contraseña incorrectos." });

        return IniciarSesion(u);
    }

    // Registro público: crea la cuenta de un huésped; su ficha de cliente la crea clientes-api por el servicio de comunicaciones
    [EnableRateLimiting("auth")]
    [HttpPost("registro")]
    public async Task<IActionResult> Registro(RegistroDto dto)
    {
        var email = dto.Email.Trim().ToLower();
        if (await db.Usuarios.AnyAsync(x => x.Email == email))
            return Conflict(new { message = "Ya existe una cuenta con ese correo." });

        var ficha = await com.LlamarAsync<RegistroHuespedResultado>(Servicios.Clientes, Metodos.ClientesRegistrarHuesped,
            new RegistrarHuespedDto(dto.TipoDocumento, dto.NumeroDocumento.Trim(), dto.Nombres.Trim(), dto.Apellidos.Trim(), email,
                string.IsNullOrWhiteSpace(dto.Telefono) ? null : dto.Telefono.Trim()), HttpContext.RequestAborted)
            ?? throw new LlamadaFallidaException(Codigos.Error, 503, LlamadaFallidaException.MensajeNoDisponible);

        if (await db.Usuarios.AnyAsync(x => x.ClienteId == ficha.ClienteId))
            return Conflict(new { message = "Ese documento ya tiene una cuenta." });

        var u = new Usuario
        {
            Id = Guid.NewGuid(), Email = email, Nombre = $"{ficha.Nombres} {ficha.Apellidos}".Trim(),
            Perfil = "huesped", ClienteId = ficha.ClienteId, PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
        };
        db.Usuarios.Add(u);
        try { await db.SaveChangesAsync(); }
        catch when (ficha.Creada)
        {
            await QuitarFichaCreada(ficha.ClienteId);
            throw;
        }
        await com.NotificarAsync(Eventos.HuespedRegistrado, new { nombre = u.Nombre });
        return IniciarSesion(u);
    }

    // Compensación: si el usuario no se pudo guardar, la ficha recién creada no debe quedar huérfana. Sus errores no ocultan el original.
    private async Task QuitarFichaCreada(Guid clienteId)
    {
        try { await com.LlamarAsync(Servicios.Clientes, Metodos.ClientesQuitarFicha, new QuitarFichaDto(clienteId)); }
        catch { /* la ficha queda; el error que importa es el del guardado */ }
    }

    // Pone la cookie de sesión y no devuelve ningún dato del usuario
    private IActionResult IniciarSesion(Usuario u)
    {
        var (token, expira) = EmitirToken(u);
        SesionCookie.Poner(Response, token, expira);
        return NoContent();
    }

    // El token solo lleva lo que las APIs necesitan: quién es (sub), su perfil (role) y, si es huésped, su ficha (cliente_id)
    private (string Token, DateTime Expira) EmitirToken(Usuario u)
    {
        var jwt = cfg.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var expira = DateTime.UtcNow.AddMinutes(jwt.GetValue("ExpiraMinutos", 120));
        var claims = new List<Claim> { new("sub", u.Id.ToString()), new("role", u.Perfil) };
        if (u.ClienteId is not null) claims.Add(new Claim("cliente_id", u.ClienteId.ToString()!));
        var token = new JwtSecurityToken(jwt["Issuer"], jwt["Audience"], claims,
            expires: expira, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expira);
    }

    // Quién soy: solo lo necesario para la interfaz. Se lee de la base de datos, no del token.
    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var id)) return Unauthorized();
        var u = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.Activo);
        return u is null ? Unauthorized() : Ok(new { nombre = u.Nombre, perfil = u.Perfil });
    }

    // Una cookie HttpOnly solo la puede borrar el servidor
    [HttpPost("logout")]
    public IActionResult Logout()
    {
        SesionCookie.Borrar(Response);
        return NoContent();
    }
}
