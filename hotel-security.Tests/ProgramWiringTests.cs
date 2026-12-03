namespace HotelSecurity.Tests;

// Guardia de regresión para las 4 APIs: solo habitaciones-api tiene pruebas con la API arrancada, así que aquí se comprueba
// que ninguna pierda el cableado de la sesión por cookie (lectura del token, CORS con credenciales y protección CSRF en su orden).
public class ProgramWiringTests
{
    private static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !(Directory.Exists(Path.Combine(d.FullName, "hotel-security")) && Directory.Exists(Path.Combine(d.FullName, "auth-api"))))
            d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del repositorio");
    }

    [Theory]
    [InlineData("auth-api")]
    [InlineData("clientes-api")]
    [InlineData("habitaciones-api")]
    [InlineData("reservas-api")]
    public void La_API_lee_la_cookie_acepta_credenciales_y_aplica_CSRF_antes_de_autenticar(string api)
    {
        var texto = File.ReadAllText(Path.Combine(Raiz(), api, "Program.cs"));

        Assert.Contains("OnMessageReceived = TokenDesdeCookie.Leer", texto);
        Assert.Contains(".AllowCredentials()", texto);

        var cors = texto.IndexOf("app.UseCors();", StringComparison.Ordinal);
        var csrf = texto.IndexOf("app.UseCsrfHeader();", StringComparison.Ordinal);
        var auth = texto.IndexOf("app.UseAuthentication();", StringComparison.Ordinal);
        Assert.True(cors >= 0, $"{api}: falta app.UseCors()");
        Assert.True(csrf > cors, $"{api}: app.UseCsrfHeader() debe ir después de app.UseCors()");
        Assert.True(auth > csrf, $"{api}: app.UseCsrfHeader() debe ir antes de app.UseAuthentication()");
    }

    [Theory]
    [InlineData("auth-api", "Auth")]
    [InlineData("clientes-api", "Clientes")]
    [InlineData("habitaciones-api", "Habitaciones")]
    [InlineData("reservas-api", "Reservas")]
    public void Los_4_backends_se_registran_en_el_servicio_de_comunicaciones(string api, string nombre)
    {
        var texto = File.ReadAllText(Path.Combine(Raiz(), api, "Program.cs"));

        Assert.Contains($"AddComunicaciones(Servicios.{nombre}", texto);
        Assert.Contains("Filters.Add<LlamadaFallidaFilter>()", texto);
    }

    [Fact]
    public void El_hub_aplica_CORS_CSRF_y_autenticacion_en_ese_orden()
    {
        var texto = File.ReadAllText(Path.Combine(Raiz(), "comunicaciones-api", "Program.cs"));

        var cors = texto.IndexOf("app.UseCors();", StringComparison.Ordinal);
        var csrf = texto.IndexOf("app.UseCsrfHeader();", StringComparison.Ordinal);
        var auth = texto.IndexOf("app.UseAuthentication();", StringComparison.Ordinal);
        var origen = texto.IndexOf("UseMiddleware<OrigenHubMiddleware>", StringComparison.Ordinal);
        Assert.True(cors >= 0, "falta app.UseCors()");
        Assert.True(csrf > cors, "app.UseCsrfHeader() debe ir después de app.UseCors()");
        Assert.True(auth > csrf, "app.UseCsrfHeader() debe ir antes de app.UseAuthentication()");
        Assert.True(origen > auth, "la comprobación de Origin necesita al usuario ya autenticado");
    }
}
