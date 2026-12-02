using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ConviTEC.Rutas.Integracion;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Api.Servicios
{
    // Adaptador HTTP hacia el módulo Pedidos de la misma sede. Sustituye a PuertoPedidosNoDisponible cuando
    // se configura Pedidos:Url. Pedidos debe persistir cada cambio antes de responder 200, de modo que repetir
    // la misma llamada tras un fallo de comunicación no duplique nada.
    public class PuertoPedidosHttp : IPuertoPedidos
    {
        public const string Encabezado = "X-ConviTEC-Interno";

        private readonly HttpClient http;
        private readonly string clave;

        public PuertoPedidosHttp(HttpClient http, string clave)
        {
            this.http = http ?? throw new ArgumentNullException(nameof(http));
            this.clave = clave ?? string.Empty;
        }

        public Carga[] TomarPendientes(string recorridoId, DateTimeOffset corteEn)
        {
            string cuerpo = JsonSerializer.Serialize(new { corteEn = corteEn.ToString("O") });
            using JsonDocument respuesta = Enviar(
                "interno/v1/recorridos/" + Uri.EscapeDataString(recorridoId) + "/cargas", cuerpo);

            if (respuesta.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new ExcepcionPedidos(
                    "PEDIDOS_NO_DISPONIBLE", "Pedidos devolvió una respuesta de cargas que no es un arreglo.");
            }

            Carga[] cargas = new Carga[respuesta.RootElement.GetArrayLength()];
            int n = 0;

            foreach (JsonElement elemento in respuesta.RootElement.EnumerateArray())
            {
                string? pedidoId = Texto(elemento, "pedidoId");
                string? destinoId = Texto(elemento, "destinoId");

                if (pedidoId == null || destinoId == null)
                {
                    throw new ExcepcionPedidos(
                        "PEDIDOS_NO_DISPONIBLE", "Pedidos devolvió una carga sin pedidoId o destinoId.");
                }

                cargas[n++] = new Carga(pedidoId, destinoId);
            }

            return cargas;
        }

        public ResultadoEntrega RegistrarEntrega(Entrega entrega)
        {
            string cuerpo = JsonSerializer.Serialize(new
            {
                pedidoId = entrega.PedidoId,
                recorridoId = entrega.RecorridoId,
                destinoId = entrega.DestinoId,
                entregadoEn = entrega.EntregadoEn.ToString("O"),
                minutosTraslado = entrega.MinutosTraslado
            });

            using JsonDocument respuesta = Enviar("interno/v1/entregas", cuerpo);
            string? pedidoId = Texto(respuesta.RootElement, "pedidoId");
            string? estado = Texto(respuesta.RootElement, "estado");

            if (pedidoId == null || estado == null)
            {
                throw new ExcepcionPedidos(
                    "PEDIDOS_NO_DISPONIBLE", "Pedidos devolvió un acuse de entrega incompleto.");
            }

            return new ResultadoEntrega(pedidoId, estado);
        }

        private JsonDocument Enviar(string ruta, string cuerpo)
        {
            using HttpRequestMessage solicitud = new HttpRequestMessage(HttpMethod.Post, ruta)
            {
                Content = new StringContent(cuerpo, Encoding.UTF8, "application/json")
            };
            solicitud.Headers.Add(Encabezado, clave);

            try
            {
                using HttpResponseMessage respuesta = http.Send(solicitud);
                string texto = new System.IO.StreamReader(respuesta.Content.ReadAsStream(), Encoding.UTF8).ReadToEnd();

                if (!respuesta.IsSuccessStatusCode)
                {
                    string codigo = "PEDIDOS_NO_DISPONIBLE";
                    string mensaje = "Pedidos respondió " + (int)respuesta.StatusCode + ".";

                    try
                    {
                        using JsonDocument error = JsonDocument.Parse(texto);
                        codigo = Texto(error.RootElement, "codigo") ?? codigo;
                        mensaje = Texto(error.RootElement, "mensaje") ?? mensaje;
                    }
                    catch (JsonException)
                    {
                        // El cuerpo no es JSON: se conserva el mensaje genérico.
                    }

                    throw new ExcepcionPedidos(codigo, mensaje);
                }

                return JsonDocument.Parse(texto);
            }
            catch (Exception e) when (e is HttpRequestException || e is JsonException ||
                                      e is TaskCanceledException || e is System.IO.IOException)
            {
                throw new ExcepcionPedidos(
                    "PEDIDOS_NO_DISPONIBLE", "Sin respuesta válida del módulo Pedidos: " + e.Message);
            }
        }

        private static string? Texto(JsonElement objeto, string campo)
        {
            if (objeto.ValueKind == JsonValueKind.Object &&
                objeto.TryGetProperty(campo, out JsonElement valor) &&
                valor.ValueKind == JsonValueKind.String)
            {
                return valor.GetString();
            }

            return null;
        }
    }
}
