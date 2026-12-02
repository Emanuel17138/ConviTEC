using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos;

public interface IClienteRutasPedido
{
    /// True si hay camino desde la sede de origen hasta el destino. Lanza <see cref="ErrorPedidos"/> si Rutas no responde.
    Task<bool> ExisteRutaAsync(string origenSedeId, string destinoId, CancellationToken ct = default);
}

/// Adaptador HTTP hacia <c>GET /api/v1/rutas/validar?origen=&amp;destino=</c> de Rutas, que responde
/// <c>{"alcanzable": true|false}</c>. Un fallo de comunicación no se confunde con «sin ruta».
public sealed class ClienteRutasPedido : IClienteRutasPedido
{
    private readonly HttpClient _http;
    public ClienteRutasPedido(HttpClient http) => _http = http ?? throw new ArgumentNullException(nameof(http));

    public async Task<bool> ExisteRutaAsync(string origenSedeId, string destinoId, CancellationToken ct = default)
    {
        string url = "api/v1/rutas/validar?origen=" + Uri.EscapeDataString(origenSedeId)
            + "&destino=" + Uri.EscapeDataString(destinoId);
        try
        {
            using HttpResponseMessage respuesta = await _http.GetAsync(url, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.RutasNoDisponible,
                    "Rutas respondió " + (int)respuesta.StatusCode + " al validar la ruta.");
            }
            using JsonDocument doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("alcanzable", out JsonElement valor)
                || (valor.ValueKind != JsonValueKind.True && valor.ValueKind != JsonValueKind.False))
            {
                throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.RutasNoDisponible,
                    "Rutas devolvió una respuesta de validación inválida.");
            }
            return valor.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is HttpRequestException || e is JsonException || e is TaskCanceledException)
        {
            throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.RutasNoDisponible,
                "Sin respuesta válida de Rutas: " + e.Message);
        }
    }
}
