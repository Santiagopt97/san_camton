using System.Collections.Concurrent;

namespace ComunicacionesApi;

// Qué conexión atiende hoy a cada backend. Si un backend se reconecta, la conexión nueva sustituye a la vieja.
public class RegistroServicios
{
    private readonly ConcurrentDictionary<string, string> _conexiones = new();

    public void Registrar(string servicio, string conexionId) => _conexiones[servicio] = conexionId;

    // Solo quita el registro si sigue apuntando a esa conexión: la vieja no debe borrar a la nueva
    public void Quitar(string servicio, string conexionId) =>
        ((ICollection<KeyValuePair<string, string>>)_conexiones).Remove(new(servicio, conexionId));

    public string? Buscar(string servicio) => _conexiones.TryGetValue(servicio, out var id) ? id : null;
}
