using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos;

/// Envía la entrega a la web/Ventas de la misma sede: <c>POST /interno/v1/entregas</c> con la clave de la instancia en
/// <c>X-ConviTEC-Entregas</c>. Ventas guarda la venta con el pedidoId como clave, así que reenviar el mismo evento
/// es seguro. 200 = Enviada; 400 o 409 = rechazo definitivo; cualquier otro caso se reintenta.
public sealed class PuertoVentasHttp : IPuertoVentasPedidos
{
    private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly string _clave;

    public PuertoVentasHttp(HttpClient http, string clave)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _clave = clave ?? string.Empty;
    }

    public async Task<(ResultadoEnvioVenta Resultado, string Mensaje)> EnviarAsync(Pedido pedido, CancellationToken ct = default)
    {
        object[] lineas = new object[pedido.Lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            lineas[i] = new
            {
                productoId = pedido.Lineas[i].ProductoId,
                nombre = pedido.Lineas[i].Nombre,
                cantidad = pedido.Lineas[i].Cantidad,
                precioUnitarioCentimos = pedido.Lineas[i].PrecioUnitarioCentimos
            };
        }
        string cuerpo = JsonSerializer.Serialize(new
        {
            pedidoId = pedido.PedidoId,
            sedeId = pedido.SedeOrigenId,
            recorridoId = pedido.RecorridoId,
            destinoId = pedido.DestinoId,
            entregadoEn = pedido.EntregadoEn?.ToString("O"),
            minutosTraslado = pedido.MinutosTraslado,
            lineas,
            totalCentimos = pedido.CalcularTotalCentimos()
        }, Json);

        try
        {
            using HttpRequestMessage solicitud = new HttpRequestMessage(HttpMethod.Post, "interno/v1/entregas")
            {
                Content = new StringContent(cuerpo, Encoding.UTF8, "application/json")
            };
            solicitud.Headers.Add("X-ConviTEC-Entregas", _clave);
            using HttpResponseMessage respuesta = await _http.SendAsync(solicitud, ct);
            if (respuesta.IsSuccessStatusCode) return (ResultadoEnvioVenta.Enviada, string.Empty);

            string texto = await respuesta.Content.ReadAsStringAsync(ct);
            if (respuesta.StatusCode == HttpStatusCode.BadRequest || respuesta.StatusCode == HttpStatusCode.Conflict)
            {
                return (ResultadoEnvioVenta.Rechazada, "Ventas rechazó la entrega (" + (int)respuesta.StatusCode + "): " + texto);
            }
            return (ResultadoEnvioVenta.Reintentar, "Ventas respondió " + (int)respuesta.StatusCode + ".");
        }
        catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
        {
            return (ResultadoEnvioVenta.Reintentar, "Ventas no responde: " + e.Message);
        }
    }
}
