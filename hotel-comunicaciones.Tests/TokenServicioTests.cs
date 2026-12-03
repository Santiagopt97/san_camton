using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace HotelComunicaciones.Tests;

public class TokenServicioTests
{
    private const string Clave = "clave-de-prueba-de-al-menos-32-caracteres-xx";

    private static TokenValidationParameters Parametros(string clave) => new()
    {
        ValidIssuer = "hotel-auth", ValidAudience = "hotel-apis",
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(clave)),
        RoleClaimType = "role",
    };

    [Fact]
    public void El_token_lleva_role_servicio_y_svc()
    {
        var token = TokenServicio.Crear(Servicios.Reservas, Clave, "hotel-auth", "hotel-apis");
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal("servicio", jwt.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal("reservas-api", jwt.Claims.Single(c => c.Type == "svc").Value);
        Assert.Equal("hotel-auth", jwt.Issuer);
        Assert.Contains("hotel-apis", jwt.Audiences);
    }

    [Fact]
    public void El_token_valida_con_la_misma_clave_y_falla_con_otra()
    {
        var token = TokenServicio.Crear(Servicios.Auth, Clave, "hotel-auth", "hotel-apis");
        var h = new JwtSecurityTokenHandler();

        h.ValidateToken(token, Parametros(Clave), out _);
        Assert.ThrowsAny<SecurityTokenException>(() =>
            h.ValidateToken(token, Parametros("otra-clave-distinta-de-al-menos-32-caracteres"), out _));
    }

    [Fact]
    public void La_vida_por_defecto_es_de_10_minutos()
    {
        var token = TokenServicio.Crear(Servicios.Clientes, Clave, "hotel-auth", "hotel-apis");
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        var vida = jwt.ValidTo - DateTime.UtcNow;
        Assert.InRange(vida.TotalMinutes, 9, 11);
    }
}
