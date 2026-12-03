using System.Text.Json;

namespace HotelComunicaciones;

// Métodos que un backend atiende cuando otro lo llama. Usar siempre con los tipos explícitos:
//   m.Mapear<ConsultaVigentes, bool>(Metodos.ReservasTieneVigentes, (sp, c) => ...)
public class ManejadoresLlamadas
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, Func<IServiceProvider, JsonElement, Task<object?>>> _manejadores = new();

    public void Mapear<TEntrada, TSalida>(string metodo, Func<IServiceProvider, TEntrada, Task<TSalida>> f) =>
        _manejadores[metodo] = async (sp, payload) => await f(sp, Leer<TEntrada>(payload));

    public void Mapear<TEntrada>(string metodo, Func<IServiceProvider, TEntrada, Task> f) =>
        _manejadores[metodo] = async (sp, payload) => { await f(sp, Leer<TEntrada>(payload)); return null; };

    internal bool TryObtener(string metodo, out Func<IServiceProvider, JsonElement, Task<object?>> f) =>
        _manejadores.TryGetValue(metodo, out f!);

    private static T Leer<T>(JsonElement payload) =>
        payload.Deserialize<T>(Json) ?? throw new ErrorDeNegocio(400, "Datos de la llamada no válidos.");
}
