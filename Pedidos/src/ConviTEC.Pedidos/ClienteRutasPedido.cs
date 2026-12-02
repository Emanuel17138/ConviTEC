using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos;

public interface IClienteRutasPedido
{
    Task<bool> ExisteRutaAsync(string origenSedeId, string destinoId, CancellationToken ct = default);
}

/// Adaptador HTTP. Requiere que Rutas exponga el endpoint de validación descrito en docs/INTEGRACION.md.
public sealed class ClienteRutasPedido : IClienteRutasPedido
{
    private readonly HttpClient _http;
    public ClienteRutasPedido(HttpClient http) => _http = http ?? throw new ArgumentNullException(nameof(http));

    public async Task<bool> ExisteRutaAsync(string origenSedeId, string destinoId, CancellationToken ct = default)
    {
        string url = "api/v1/rutas/validar?origen=" + Uri.EscapeDataString(origenSedeId)
            + "&destino=" + Uri.EscapeDataString(destinoId);
        using HttpResponseMessage respuesta = await _http.GetAsync(url, ct);
        if (!respuesta.IsSuccessStatusCode) return false;
        using JsonDocument doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("alcanzable", out JsonElement valor)
            && valor.ValueKind == JsonValueKind.True;
    }
}
