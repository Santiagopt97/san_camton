using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace HotelComunicaciones;

// Token con el que un backend se presenta ante el hub: lo firma con la misma JWT_KEY de las demás APIs
public static class TokenServicio
{
    public static string Crear(string servicio, string jwtKey, string issuer, string audience, TimeSpan? vida = null)
    {
        var credenciales = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(issuer, audience,
            [new("sub", servicio), new("role", "servicio"), new("svc", servicio)],
            expires: DateTime.UtcNow.Add(vida ?? TimeSpan.FromMinutes(10)), signingCredentials: credenciales);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
