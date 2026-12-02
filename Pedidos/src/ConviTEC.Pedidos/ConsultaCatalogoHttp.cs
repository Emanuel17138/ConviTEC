using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos;

/// Lee el catálogo global desde el Inventario de la propia sede: <c>GET /api/v1/catalogo</c>, que responde
/// <c>[{producto:{productoId,nombre,precioUnitarioCentimos,...}, ofertas:[{sedeId,disponible,revision}]}]</c>.
public sealed class ConsultaCatalogoHttp : IConsultaCatalogoPedidos
{
    private readonly HttpClient _http;
    public ConsultaCatalogoHttp(HttpClient http) => _http = http ?? throw new ArgumentNullException(nameof(http));

    public async Task<ProductoCatalogo[]> ConsultarAsync(CancellationToken ct = default)
    {
        try
        {
            using HttpResponseMessage respuesta = await _http.GetAsync("api/v1/catalogo", ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.InventarioNoDisponible,
                    "Inventario respondió " + (int)respuesta.StatusCode + " al consultar el catálogo.");
            }
            using JsonDocument doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("El catálogo no es un arreglo.");

            ProductoCatalogo[] catalogo = new ProductoCatalogo[doc.RootElement.GetArrayLength()];
            int n = 0;
            foreach (JsonElement entrada in doc.RootElement.EnumerateArray())
            {
                JsonElement producto = entrada.GetProperty("producto");
                JsonElement ofertas = entrada.GetProperty("ofertas");
                OfertaCatalogo[] lista = new OfertaCatalogo[ofertas.GetArrayLength()];
                int k = 0;
                foreach (JsonElement oferta in ofertas.EnumerateArray())
                {
                    lista[k++] = new OfertaCatalogo
                    {
                        SedeId = oferta.GetProperty("sedeId").GetString() ?? string.Empty,
                        Disponible = oferta.GetProperty("disponible").GetInt32()
                    };
                }
                catalogo[n++] = new ProductoCatalogo
                {
                    ProductoId = producto.GetProperty("productoId").GetString() ?? string.Empty,
                    Nombre = producto.GetProperty("nombre").GetString() ?? string.Empty,
                    PrecioUnitarioCentimos = producto.GetProperty("precioUnitarioCentimos").GetInt64(),
                    Ofertas = lista
                };
            }
            return catalogo;
        }
        catch (Exception e) when (e is HttpRequestException || e is JsonException || e is KeyNotFoundException
                                   || e is InvalidOperationException || e is FormatException || e is TaskCanceledException)
        {
            throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.InventarioNoDisponible,
                "Sin catálogo válido de Inventario: " + e.Message);
        }
    }
}
