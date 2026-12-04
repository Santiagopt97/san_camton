using System.Text;
using ComunicacionesApi;
using HotelSecurity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.IdentityModel.Tokens;

DotNetEnv.Env.Load(); // lee el archivo .env (si existe) hacia variables de entorno

var b = WebApplication.CreateBuilder(args);

var jwtKey = Environment.GetEnvironmentVariable("JWT_KEY")
    ?? throw new InvalidOperationException("Falta JWT_KEY en el .env (debe ser igual a la de auth-api)");
var jwtIssuer = Environment.GetEnvironmentVariable("JWT_ISSUER") ?? "hotel-auth";
var jwtAudience = Environment.GetEnvironmentVariable("JWT_AUDIENCE") ?? "hotel-apis";
var corsOrigins = Origenes.Parsear(Environment.GetEnvironmentVariable("CORS_ORIGINS"), Origenes.TodosLosFronts);

b.Services.AddSingleton<RegistroServicios>();
b.Services.AddSignalR(o => o.MaximumParallelInvocationsPerClient = 4);

b.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.Events = new JwtBearerEvents
    {
        // Los backends mandan su token en `access_token` (el WebSocket no lleva cabeceras); el navegador, la cookie
        OnMessageReceived = ctx =>
        {
            var token = ctx.Request.Query["access_token"].ToString();
            if (ctx.HttpContext.Request.Path.StartsWithSegments("/hub") && !string.IsNullOrEmpty(token))
            {
                ctx.Token = token;
                return Task.CompletedTask;
            }
            return TokenDesdeCookie.Leer(ctx);
        },
    };
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwtIssuer, ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        RoleClaimType = "role", NameClaimType = "name",
    };
});
b.Services.AddAuthorization();
b.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = b.Build();
app.UseCabecerasReenviadas();
app.UseCors();
app.UseCsrfHeader();
app.UseAuthentication(); app.UseAuthorization();
app.UseMiddleware<OrigenHubMiddleware>((object)corsOrigins);
app.MapHub<HotelHub>("/hub", o => o.Transports = HttpTransportType.WebSockets);
app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "comunicaciones-api" }));
app.Run();

// Permite que las pruebas arranquen el hub completo (WebApplicationFactory)
public partial class Program { }
