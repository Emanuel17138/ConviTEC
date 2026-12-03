using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;
using ConviTEC.Inventario.Mensajeria;

namespace ConviTEC.Pedidos;

/// Dirección HTTP de la Inventario de una sede proveedora.
public sealed class DestinoInventario
{
    public string SedeId { get; }
    public Uri Url { get; }

    public DestinoInventario(string sedeId, Uri url)
    {
        if (string.IsNullOrWhiteSpace(sedeId)) throw new ArgumentException("La sede es obligatoria.", nameof(sedeId));
        SedeId = sedeId;
        Url = url ?? throw new ArgumentNullException(nameof(url));
    }
}

/// Transporte HTTP de los comandos de stock, alternativo a RabbitMQ: envía el mismo sobre v1 a
/// <c>POST /interno/v1/comandos-stock</c> de la Inventario de la sede proveedora y lee el sobre <c>stock.resultado</c>
/// de la respuesta. Un reintento reenvía el sobre completo con el mismo mensajeId, así que no duplica el efecto.
public sealed class ClienteStockPedidosHttp : IClienteStockPedidos
{
    private const string Ruta = "interno/v1/comandos-stock";
    private const string Encabezado = "X-ConviTEC-Interno";
    private const int Intentos = 3;

    private sealed class SinPublicador : IPublicadorMensajes
    {
        public Task PublicarAsync(string claveRuta, Sobre sobre, CancellationToken cancelacion = default) =>
            throw new InvalidOperationException("Este transporte no publica en RabbitMQ.");
    }

    private readonly ClienteInventario _cliente;
    private readonly DestinoInventario[] _destinos;
    private readonly HttpClient _http;
    private readonly string _clave;

    public ClienteStockPedidosHttp(string sede, DestinoInventario[] destinos, HttpClient http, string clave)
    {
        _cliente = new ClienteInventario(sede, new SinPublicador());
        _destinos = destinos ?? throw new ArgumentNullException(nameof(destinos));
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _clave = clave ?? string.Empty;
    }

    public Task<ResultadoStock> ReservarAsync(string pedidoId, string proveedora, LineaReserva[] lineas, CancellationToken ct = default) =>
        EjecutarAsync(proveedora, _cliente.CrearReservar(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId, lineas), ct);

    public Task<ResultadoStock> ConfirmarAsync(string pedidoId, string proveedora, CancellationToken ct = default) =>
        EjecutarAsync(proveedora, _cliente.CrearConfirmar(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId), ct);

    public Task<ResultadoStock> LiberarAsync(string pedidoId, string proveedora, CancellationToken ct = default) =>
        EjecutarAsync(proveedora, _cliente.CrearLiberar(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId), ct);

    public Task<ResultadoStock> RevertirAsync(string pedidoId, string proveedora, CancellationToken ct = default) =>
        EjecutarAsync(proveedora, _cliente.CrearRevertir(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId), ct);

    private async Task<ResultadoStock> EjecutarAsync(string proveedora, Sobre comando, CancellationToken ct)
    {
        Uri? origen = null;
        for (int i = 0; i < _destinos.Length; i++)
        {
            if (_destinos[i].SedeId == proveedora) { origen = _destinos[i].Url; break; }
        }
        if (origen == null) throw new InvalidOperationException("No hay una dirección de Inventario configurada para la sede " + proveedora + ".");

        byte[] cuerpo = CodificadorSobre.Codificar(comando);
        Exception? ultimo = null;
        for (int intento = 0; intento < Intentos; intento++)
        {
            if (intento > 0) await Task.Delay(300 * intento, ct);
            try
            {
                using HttpRequestMessage solicitud = new HttpRequestMessage(HttpMethod.Post, new Uri(origen, Ruta))
                {
                    Content = new ByteArrayContent(cuerpo)
                };
                solicitud.Headers.Add(Encabezado, _clave);
                using HttpResponseMessage respuesta = await _http.SendAsync(solicitud, ct);

                if (respuesta.StatusCode == HttpStatusCode.ServiceUnavailable)
                {
                    ultimo = new InvalidOperationException("La sede " + proveedora + " pidió reintentar (503).");
                    continue;
                }
                if (respuesta.StatusCode != HttpStatusCode.OK)
                {
                    throw new InvalidOperationException(
                        "La sede " + proveedora + " respondió " + (int)respuesta.StatusCode + " al comando " + comando.Tipo + ".");
                }

                byte[] bytes = await respuesta.Content.ReadAsByteArrayAsync(ct);
                if (!CodificadorSobre.TryDecodificar(bytes, out Sobre? sobre, out string motivo)
                    || !ClienteInventario.TryLeerResultado(sobre!, out ResultadoStock? resultado, out motivo))
                {
                    throw new InvalidOperationException("Respuesta de stock inválida de " + proveedora + ": " + motivo);
                }
                return resultado!;
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
            {
                ultimo = e;
            }
        }
        throw new InvalidOperationException("Sin respuesta de la sede " + proveedora + ": " + ultimo?.Message, ultimo);
    }
}
