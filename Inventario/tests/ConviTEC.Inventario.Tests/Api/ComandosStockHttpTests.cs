using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using ConviTEC.Inventario.Api;
using ConviTEC.Inventario.Api.Http;
using ConviTEC.Inventario.Dominio;
using ConviTEC.Inventario.Mensajeria;
using ConviTEC.Inventario.Negocio;
using ConviTEC.Inventario.Tests.Negocio;
using ConviTEC.Inventario.Tests.Persistencia;
using Microsoft.AspNetCore.Builder;

namespace ConviTEC.Inventario.Tests.Api;

/// POST /interno/v1/comandos-stock: el mismo sobre y el mismo manejador que RabbitMQ, sin broker.
public class ComandosStockHttpTests
{
    private const string Clave = "clave-de-prueba";
    private const long Precio = 150000;

    private sealed class Sede : IAsyncDisposable
    {
        private readonly DirectorioTemporal _dir;
        private readonly WebApplication _app;
        public InventarioLocal Inventario { get; }
        public HttpClient Cliente { get; }

        public Sede(DirectorioTemporal dir, InventarioLocal inventario, WebApplication app)
        {
            _dir = dir;
            _app = app;
            Inventario = inventario;
            string direccion = "";
            foreach (string url in app.Urls)
            {
                direccion = url;
                break;
            }
            Cliente = new HttpClient { BaseAddress = new Uri(direccion) };
        }

        public async ValueTask DisposeAsync()
        {
            Cliente.Dispose();
            await _app.StopAsync();
            await _app.DisposeAsync();
            _dir.Dispose();
        }
    }

    private static async Task<Sede> ArrancarAsync(string? clave = Clave, bool conDespachador = true)
    {
        DirectorioTemporal dir = new DirectorioTemporal();
        InventarioLocal inventario = FabricaInventario.CrearCon(
            dir, "LIB", new[] { "SJ" }, null, new[] { FabricaInventario.Stock("CAF", 5, 0, Precio) });
        DespachadorInventario despachador = new DespachadorInventario("LIB");
        despachador.Registrar(new ManejadorComandosStock("LIB", new ProveedorStock(inventario)));
        WebApplication app = ServidorSede.Crear(
            inventario, "http://127.0.0.1:0", null, null, conDespachador ? despachador : null, clave);
        await app.StartAsync();
        return new Sede(dir, inventario, app);
    }

    private static Sobre Reservar(string mensajeId, string pedidoId, int cantidad) =>
        Sobre.ConCuerpoTexto("stock.reservar", mensajeId, mensajeId, "SJ", "LIB",
            $"{{\"pedidoId\":\"{pedidoId}\",\"lineas\":[{{\"productoId\":\"CAF\",\"cantidad\":{cantidad},\"precioUnitarioCentimos\":{Precio}}}]}}");

    private static Sobre Decision(string tipo, string mensajeId, string pedidoId) =>
        Sobre.ConCuerpoTexto(tipo, mensajeId, mensajeId, "SJ", "LIB", $"{{\"pedidoId\":\"{pedidoId}\"}}");

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, byte[] cuerpo, string? clave = Clave)
    {
        using HttpRequestMessage solicitud = new HttpRequestMessage(HttpMethod.Post, RutasComandosStock.Ruta)
        {
            Content = new ByteArrayContent(cuerpo)
        };
        if (clave != null)
        {
            solicitud.Headers.Add(RutasComandosStock.Encabezado, clave);
        }
        return await cliente.SendAsync(solicitud);
    }

    private static async Task<ResultadoStock> LeerResultadoAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        byte[] bytes = await respuesta.Content.ReadAsByteArrayAsync();
        Assert.True(CodificadorSobre.TryDecodificar(bytes, out Sobre? sobre, out string motivo), motivo);
        Assert.Equal("SJ", sobre!.DestinoSedeId);
        Assert.True(ClienteInventario.TryLeerResultado(sobre, out ResultadoStock? resultado, out motivo), motivo);
        return resultado!;
    }

    [Fact]
    public async Task Reservar_ResponderElResultadoQueRabbitHabriaPublicado()
    {
        await using Sede sede = await ArrancarAsync();

        HttpResponseMessage respuesta = await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Reservar("m-1", "p-1", 2)));

        ResultadoStock resultado = await LeerResultadoAsync(respuesta);
        Assert.Equal(CodigosResultado.Ok, resultado.Codigo);
        Assert.Equal(EstadoReserva.Reservada, resultado.EstadoReserva);
        Assert.True(sede.Inventario.BuscarStock("CAF", out StockLocal? stock));
        Assert.Equal(2, stock.Reservada);
    }

    [Fact]
    public async Task ElMismoComandoReenviado_NoReservaDosVeces()
    {
        await using Sede sede = await ArrancarAsync();
        byte[] comando = CodificadorSobre.Codificar(Reservar("m-1", "p-1", 2));

        ResultadoStock primero = await LeerResultadoAsync(await EnviarAsync(sede.Cliente, comando));
        ResultadoStock repetido = await LeerResultadoAsync(await EnviarAsync(sede.Cliente, comando));

        Assert.Equal(primero.Codigo, repetido.Codigo);
        Assert.Equal(primero.EstadoReserva, repetido.EstadoReserva);
        Assert.True(sede.Inventario.BuscarStock("CAF", out StockLocal? stock));
        Assert.Equal(2, stock.Reservada);
    }

    [Fact]
    public async Task ReservarYConfirmar_DescuentaLaExistencia()
    {
        await using Sede sede = await ArrancarAsync();

        await LeerResultadoAsync(await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Reservar("m-1", "p-1", 2))));
        ResultadoStock confirmado = await LeerResultadoAsync(
            await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Decision("stock.confirmar", "m-2", "p-1"))));

        Assert.Equal(EstadoReserva.Confirmada, confirmado.EstadoReserva);
        Assert.True(sede.Inventario.BuscarStock("CAF", out StockLocal? stock));
        Assert.Equal(3, stock.Existencia);
        Assert.Equal(0, stock.Reservada);
    }

    [Fact]
    public async Task Revertir_DevuelveUnaConfirmacionYRepetirloNoDevuelveDeMas()
    {
        await using Sede sede = await ArrancarAsync();
        await LeerResultadoAsync(await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Reservar("m-1", "p-1", 5))));
        await LeerResultadoAsync(await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Decision("stock.confirmar", "m-2", "p-1"))));

        ResultadoStock primero = await LeerResultadoAsync(
            await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Decision("stock.revertir", "m-3", "p-1"))));
        ResultadoStock segundo = await LeerResultadoAsync(
            await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Decision("stock.revertir", "m-4", "p-1"))));

        Assert.Equal(EstadoReserva.Devuelta, primero.EstadoReserva);
        Assert.Equal(EstadoReserva.Devuelta, segundo.EstadoReserva);
        Assert.True(sede.Inventario.BuscarStock("CAF", out StockLocal? stock));
        Assert.Equal(5, stock.Existencia);
        Assert.Equal(0, stock.Reservada);
    }

    [Fact]
    public async Task StockInsuficiente_SeInformaEnElResultadoSinFallarElHttp()
    {
        await using Sede sede = await ArrancarAsync();

        ResultadoStock resultado = await LeerResultadoAsync(
            await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Reservar("m-1", "p-1", 99))));

        Assert.Equal(CodigosResultado.StockInsuficiente, resultado.Codigo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("otra-clave")]
    public async Task SinLaClaveCorrecta_ElEndpointNoExiste(string? clave)
    {
        await using Sede sede = await ArrancarAsync();

        HttpResponseMessage respuesta = await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Reservar("m-1", "p-1", 1)), clave);

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.True(sede.Inventario.BuscarStock("CAF", out StockLocal? stock));
        Assert.Equal(0, stock.Reservada);
    }

    [Fact]
    public async Task SobreIlegible_Responde400ConElCuerpoComun()
    {
        await using Sede sede = await ArrancarAsync();

        HttpResponseMessage respuesta = await EnviarAsync(sede.Cliente, Encoding.UTF8.GetBytes("no es un sobre"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains("SOBRE_DESCARTADO", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SobreDeOtraSede_SeDescarta()
    {
        await using Sede sede = await ArrancarAsync();
        Sobre ajeno = Sobre.ConCuerpoTexto("stock.reservar", "m-9", "m-9", "SJ", "ALA", "{\"pedidoId\":\"p\",\"lineas\":[]}");

        HttpResponseMessage respuesta = await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(ajeno));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(Clave, false)]
    public async Task SinClaveOSinDespachador_NoSeExpone(string? clave, bool conDespachador)
    {
        await using Sede sede = await ArrancarAsync(clave, conDespachador);

        HttpResponseMessage respuesta = await EnviarAsync(sede.Cliente, CodificadorSobre.Codificar(Reservar("m-1", "p-1", 1)));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}
