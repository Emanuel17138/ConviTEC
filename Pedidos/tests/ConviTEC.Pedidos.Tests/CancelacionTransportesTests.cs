using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Api;
using ConviTEC.Inventario.Dominio;
using ConviTEC.Inventario.Mensajeria;
using ConviTEC.Inventario.Negocio;
using ConviTEC.Inventario.Rabbit;
using Microsoft.AspNetCore.Builder;
using SedeReal = ConviTEC.Pedidos.Tests.CancelacionMultisedeTests.SedeReal;

namespace ConviTEC.Pedidos.Tests;

/// El mismo caso de aceptación (San José 5 cafés + Liberia 2, se piden 7, Liberia aplica la confirmación pero se pierde
/// su respuesta) por los DOS transportes reales de stock: HTTP contra dos Inventarios en Kestrel, y RabbitMQ contra un
/// broker. La lógica de cancelación es la misma de <see cref="ServicioPedidos"/>; estas pruebas demuestran que el
/// transporte no cambia el resultado. La de RabbitMQ necesita un broker en amqp://guest:guest@localhost:5672/ (o en
/// CONVITEC_RABBITMQ_TEST), igual que las de Inventario.
public class CancelacionTransportesTests : IDisposable
{
    private const string Clave = "clave-de-prueba";
    private readonly string _raiz = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "convitec-transportes-" + Guid.NewGuid().ToString("N"));

    public CancelacionTransportesTests() { System.IO.Directory.CreateDirectory(_raiz); }

    public void Dispose()
    {
        try { System.IO.Directory.Delete(_raiz, true); } catch (System.IO.IOException) { }
    }

    /// Delega en el transporte real y, después de que la sede aplicó el comando, pierde su respuesta.
    private sealed class PierdeRespuesta : IClienteStockPedidos
    {
        private readonly IClienteStockPedidos _real;
        private readonly string _sede;
        private readonly string _operacion;
        private int _veces = 1;
        public int Revertidas;

        public PierdeRespuesta(IClienteStockPedidos real, string sede, string operacion)
        {
            _real = real; _sede = sede; _operacion = operacion;
        }

        public Task<ResultadoStock> ReservarAsync(string p, string s, LineaReserva[] l, CancellationToken ct = default) => _real.ReservarAsync(p, s, l, ct);
        public Task<ResultadoStock> LiberarAsync(string p, string s, CancellationToken ct = default) => _real.LiberarAsync(p, s, ct);

        public async Task<ResultadoStock> ConfirmarAsync(string p, string s, CancellationToken ct = default)
        {
            ResultadoStock r = await _real.ConfirmarAsync(p, s, ct);
            if (_operacion == "confirmar" && s == _sede && _veces-- > 0) throw new InvalidOperationException("Respuesta perdida (simulado).");
            return r;
        }

        public Task<ResultadoStock> RevertirAsync(string p, string s, CancellationToken ct = default)
        {
            Revertidas++;
            return _real.RevertirAsync(p, s, ct);
        }
    }

    private static async Task AfirmarCasoAsync(IClienteStockPedidos transporte, string sj, string lib, SedeReal sedeSj, SedeReal sedeLib, string archivoPedidos)
    {
        CatalogoFalso catalogo = new CatalogoFalso
        {
            Productos = new[] { CatalogoFalso.Producto("CAF", "Café", CancelacionMultisedeTests.PrecioCafe, (sj, 5), (lib, 2)) }
        };
        VentasFalso ventas = new VentasFalso();
        ServicioPedidos servicio = new ServicioPedidos(sj, new RepositorioPedidosJson(archivoPedidos), transporte, new RutasFalso(),
            catalogo, ventas, () => new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-6)));

        (Pedido pedido, _) = await servicio.CrearPedidoAsync(Guid.NewGuid().ToString(), "HER",
            new[] { new LineaSolicitada { ProductoId = "CAF", Cantidad = 7 } });

        Assert.Equal(EstadoPedido.Cancelado, pedido.Estado);
        Assert.Equal(CodigosMotivo.ConfirmacionFallida, pedido.MotivoCodigo);
        Assert.Equal((5, 0), sedeSj.Cantidades());
        Assert.Equal((2, 0), sedeLib.Cantidades());
        Assert.Equal(EstadoReserva.Devuelta, sedeSj.EstadoLote(pedido.PedidoId));
        Assert.Equal(EstadoReserva.Devuelta, sedeLib.EstadoLote(pedido.PedidoId));
        Assert.Empty(ventas.Recibidos);
        Assert.Equal(0, ventas.Intentos);
    }

    private async Task<(WebApplication App, Uri Url)> ArrancarHttpAsync(SedeReal sede)
    {
        WebApplication app = ServidorSede.Crear(sede.Inventario, "http://127.0.0.1:0", null, null, sede.Despachador, Clave);
        await app.StartAsync();
        string direccion = "";
        foreach (string url in app.Urls) { direccion = url; break; }
        return (app, new Uri(direccion));
    }

    [Fact]
    public async Task PorHttp_RespuestaPerdidaTrasAplicarLaConfirmacion_SeCancelaYLosInventariosVuelven()
    {
        string sj = "SEDE_SJ", lib = "SEDE_LIB";
        SedeReal sedeSj = new SedeReal(_raiz, sj, 5, lib);
        SedeReal sedeLib = new SedeReal(_raiz, lib, 2, sj);
        (WebApplication appSj, Uri urlSj) = await ArrancarHttpAsync(sedeSj);
        (WebApplication appLib, Uri urlLib) = await ArrancarHttpAsync(sedeLib);
        try
        {
            using HttpClient http = new HttpClient();
            ClienteStockPedidosHttp real = new ClienteStockPedidosHttp(sj,
                new[] { new DestinoInventario(sj, urlSj), new DestinoInventario(lib, urlLib) }, http, Clave);
            PierdeRespuesta transporte = new PierdeRespuesta(real, lib, "confirmar");

            await AfirmarCasoAsync(transporte, sj, lib, sedeSj, sedeLib, System.IO.Path.Combine(_raiz, "pedidos-http.json"));

            Assert.Equal(2, transporte.Revertidas);
        }
        finally
        {
            await appSj.StopAsync(); await appSj.DisposeAsync();
            await appLib.StopAsync(); await appLib.DisposeAsync();
        }
    }

    [Fact]
    public async Task PorRabbitMq_RespuestaPerdidaTrasAplicarLaConfirmacion_SeCancelaYLosInventariosVuelven()
    {
        string prefijo = "T" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string sj = prefijo + "-SJ", lib = prefijo + "-LIB";
        string uri = Environment.GetEnvironmentVariable("CONVITEC_RABBITMQ_TEST") ?? ConexionRabbit.UriPorDefecto;

        ConexionRabbit conexion;
        try { conexion = await ConexionRabbit.ConectarAsync(uri); }
        catch (EnvioFallidoException e)
        {
            throw new InvalidOperationException($"Esta prueba necesita RabbitMQ en {uri} (o la variable CONVITEC_RABBITMQ_TEST). {e.Message}", e);
        }

        SedeReal sedeSj = new SedeReal(_raiz, sj, 5, lib);
        SedeReal sedeLib = new SedeReal(_raiz, lib, 2, sj);
        await conexion.DeclararTopologiaAsync(new[] { sj, lib });
        PublicadorRabbit publicadorSj = new PublicadorRabbit(conexion);
        PublicadorRabbit publicadorLib = new PublicadorRabbit(conexion);
        ConsumidorInventario consumidorSj = new ConsumidorInventario(conexion, sj, sedeSj.Despachador, publicadorSj);
        ConsumidorInventario consumidorLib = new ConsumidorInventario(conexion, lib, sedeLib.Despachador, publicadorLib);
        await consumidorSj.IniciarAsync();
        await consumidorLib.IniciarAsync();
        ClienteStockPedidosRabbit? real = null;
        try
        {
            real = await ClienteStockPedidosRabbit.CrearAsync(sj, uri, new[] { sj, lib });
            PierdeRespuesta transporte = new PierdeRespuesta(real, lib, "confirmar");

            await AfirmarCasoAsync(transporte, sj, lib, sedeSj, sedeLib, System.IO.Path.Combine(_raiz, "pedidos-rabbit.json"));

            Assert.Equal(2, transporte.Revertidas);
        }
        finally
        {
            if (real != null) await real.DisposeAsync();
            await consumidorSj.DisposeAsync();
            await consumidorLib.DisposeAsync();
            await publicadorSj.DisposeAsync();
            // El último en cerrar es dueño de la conexión compartida: se borran las colas de la prueba antes.
            RabbitMQ.Client.ConnectionFactory fabrica = new RabbitMQ.Client.ConnectionFactory { Uri = new Uri(uri) };
            await using (RabbitMQ.Client.IConnection limpieza = await fabrica.CreateConnectionAsync())
            await using (RabbitMQ.Client.IChannel canal = await limpieza.CreateChannelAsync())
            {
                foreach (string sede in new[] { sj, lib })
                {
                    await canal.QueueDeleteAsync(TopologiaConvitec.ColaInventario(sede), false, false);
                    await canal.QueueDeleteAsync(TopologiaConvitec.ColaPedidos(sede), false, false);
                }
            }
            await publicadorLib.DisposeAsync();
            await conexion.DisposeAsync();
        }
    }
}
