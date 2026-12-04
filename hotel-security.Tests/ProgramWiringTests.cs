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

    [Theory]
    [InlineData("auth-api")]
    [InlineData("clientes-api")]
    [InlineData("habitaciones-api")]
    [InlineData("reservas-api")]
    [InlineData("comunicaciones-api")]
    public void Las_5_APIs_aplican_las_cabeceras_reenviadas_antes_que_nada(string api)
    {
        var texto = File.ReadAllText(Path.Combine(Raiz(), api, "Program.cs"));

        var reenviadas = texto.IndexOf("app.UseCabecerasReenviadas();", StringComparison.Ordinal);
        Assert.True(reenviadas >= 0, $"{api}: falta app.UseCabecerasReenviadas()");
        var construir = texto.IndexOf(".Build();", StringComparison.Ordinal);
        Assert.True(construir >= 0 && reenviadas > construir, $"{api}: debe ir después de Build()");
        foreach (var otro in new[] { "app.UseSwagger", "app.UseCors();", "app.UseAuthentication();" })
        {
            var i = texto.IndexOf(otro, StringComparison.Ordinal);
            Assert.True(i < 0 || reenviadas < i, $"{api}: debe ir antes de {otro}");
        }
    }

    [Theory]
    [InlineData("auth-front")]
    [InlineData("habitaciones-front")]
    [InlineData("clientes-front")]
    [InlineData("reservas-front")]
    [InlineData("landing-front")]
    public void Cada_front_fija_el_prefijo_de_sus_archivos_con_ASSETS_BASE(string front)
    {
        var texto = File.ReadAllText(Path.Combine(Raiz(), front, "vite.config.js"));
        Assert.Contains("base: process.env.ASSETS_BASE ?? '/'", texto);
    }

    [Fact]
    public void La_imagen_de_los_fronts_recibe_ASSETS_BASE_al_compilar()
    {
        var texto = File.ReadAllText(Path.Combine(Raiz(), "docker", "front.Dockerfile"));
        Assert.Contains("ARG ASSETS_BASE", texto);
        Assert.Contains("ASSETS_BASE=${ASSETS_BASE}", texto);
    }

    // Bloque de un servicio del docker-compose.yml (desde «  nombre:» hasta el siguiente servicio)
    private static string BloqueServicio(string compose, string nombre)
    {
        var inicio = compose.IndexOf($"\n  {nombre}:", StringComparison.Ordinal);
        Assert.True(inicio >= 0, $"falta el servicio {nombre} en docker-compose.yml");
        var siguiente = System.Text.RegularExpressions.Regex.Match(compose[(inicio + 1)..], @"\n  [a-z][a-z0-9-]*:");
        return siguiente.Success ? compose.Substring(inicio, siguiente.Index + 1) : compose[inicio..];
    }

    [Fact]
    public void Solo_el_proxy_publica_puertos_y_en_127_0_0_1()
    {
        var compose = File.ReadAllText(Path.Combine(Raiz(), "docker-compose.yml"));
        var proxy = BloqueServicio(compose, "proxy");
        Assert.Contains("127.0.0.1:8080:8080", proxy);

        var sinProxy = compose.Replace(proxy, "");
        Assert.DoesNotContain("ports:", sinProxy);
        Assert.DoesNotContain("0.0.0.0", compose);
    }

    [Fact]
    public void El_tunel_esta_en_el_perfil_publico_y_apunta_al_proxy()
    {
        var compose = File.ReadAllText(Path.Combine(Raiz(), "docker-compose.yml"));
        var tunel = BloqueServicio(compose, "tunel");
        Assert.Contains("cloudflare/cloudflared", tunel);
        Assert.Contains("profiles: [publico]", tunel);
        Assert.Contains("--url http://proxy:8080", tunel);
        Assert.DoesNotContain("ports:", tunel);
        Assert.DoesNotContain("unless-stopped", tunel); // no debe volver a ponerse público solo tras reiniciar Docker
        Assert.Contains("restart: \"no\"", tunel);
    }

    [Fact]
    public void El_proxy_sobrescribe_X_Forwarded_For_con_la_IP_del_visitante()
    {
        var conf = File.ReadAllText(Path.Combine(Raiz(), "docker", "proxy", "nginx.conf"));
        Assert.DoesNotContain("$proxy_add_x_forwarded_for", conf); // encadenar haría que todos compartan la IP del túnel
        Assert.Contains("proxy_set_header X-Forwarded-For   $visitante_ip;", conf);
    }

    [Theory]
    [InlineData("auth-front", "auth")]
    [InlineData("habitaciones-front", "habitaciones")]
    [InlineData("clientes-front", "clientes")]
    [InlineData("reservas-front", "reservas")]
    [InlineData("landing-front", "landing")]
    public void Ningun_front_graba_localhost_y_cada_uno_lleva_su_prefijo(string servicio, string prefijo)
    {
        var compose = File.ReadAllText(Path.Combine(Raiz(), "docker-compose.yml"));
        var bloque = BloqueServicio(compose, servicio);
        Assert.DoesNotContain("localhost", bloque);
        Assert.Contains($"ASSETS_BASE: /a/{prefijo}/", bloque);
    }

    [Fact]
    public void La_configuracion_del_proxy_cubre_todas_las_rutas_y_el_WebSocket()
    {
        var conf = File.ReadAllText(Path.Combine(Raiz(), "docker", "proxy", "nginx.conf"));
        foreach (var ruta in new[]
        {
            "login|registro|admin|recepcion|huesped", "habitaciones", "clientes", "reservas|reservar|mis-reservas",
            "/api/auth", "/api/clientes", "/api/reportes/clientes", "/api/habitaciones", "/api/publico/habitaciones",
            "/graphql", "/api/reservas", "/api/mis-reservas", "/hub", "/a/",
        })
            Assert.Contains(ruta, conf);
        Assert.Contains("proxy_set_header Upgrade $http_upgrade;", conf);
        Assert.Contains("X-Forwarded-Proto", conf);
        Assert.Contains("limit_req", conf);
    }
}
