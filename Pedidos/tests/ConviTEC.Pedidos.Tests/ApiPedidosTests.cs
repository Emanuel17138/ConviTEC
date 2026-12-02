using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ConviTEC.Pedidos.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace ConviTEC.Pedidos.Tests;

/// La API real de Pedidos sobre Kestrel, con los demás módulos sustituidos por dobles.
public class ApiPedidosTests
{
    private const string Clave = "clave-de-prueba";
    private const string Solicitud = "11111111-1111-4111-8111-111111111111";

    private sealed class Servidor : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly string _directorio;
        private readonly bool _conservar;
        public HttpClient Cliente { get; }
        public Entorno Entorno { get; }

        public Servidor(WebApplication app, string directorio, Entorno entorno, bool conservar = false)
        {
            _conservar = conservar;
            _app = app;
            _directorio = directorio;
            Entorno = entorno;
            string direccion = "";
            foreach (string url in app.Urls) { direccion = url; break; }
            Cliente = new HttpClient { BaseAddress = new Uri(direccion) };
        }

        public async ValueTask DisposeAsync()
        {
            Cliente.Dispose();
            await _app.StopAsync();
            await _app.DisposeAsync();
            if (!_conservar) { try { Directory.Delete(_directorio, true); } catch (IOException) { } }
        }
    }

    private static async Task<Servidor> ArrancarAsync(string? clave = Clave, string? directorio = null, Entorno? entorno = null, bool conservar = false)
    {
        entorno ??= new Entorno();
        directorio ??= Path.Combine(Path.GetTempPath(), "convitec-pedidos-" + Guid.NewGuid().ToString("N"));
        string[] args =
        {
            "--sede", Entorno.Sede, "--datos", directorio,
            "--inventarios", Entorno.Sede + "=http://127.0.0.1:1",
            "--CONVITEC_CLAVE_INTERNA", clave ?? ""
        };
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IClienteStockPedidos>(entorno.Stock);
        builder.Services.AddSingleton<IConsultaCatalogoPedidos>(entorno.Catalogo);
        builder.Services.AddSingleton<IClienteRutasPedido>(entorno.Rutas);
        builder.Services.AddSingleton<IPuertoVentasPedidos>(entorno.Ventas);
        WebApplication app = await ServidorPedidos.CrearAsync(builder);
        await app.StartAsync();
        return new Servidor(app, directorio, entorno, conservar);
    }

    private static object Cuerpo(string solicitud = Solicitud, string destino = "HER", int cantidad = 4, string producto = "PAN") =>
        new { solicitudId = solicitud, destinoId = destino, lineas = new[] { new { productoId = producto, cantidad } } };

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        using JsonDocument doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private static HttpRequestMessage Interno(string ruta, object cuerpo, string? clave = Clave)
    {
        HttpRequestMessage solicitud = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(cuerpo) };
        if (clave != null) solicitud.Headers.Add(ServidorPedidos.EncabezadoInterno, clave);
        return solicitud;
    }

    [Fact]
    public async Task PostPedido_Responde201ConLaFormaQueLeeLaWeb()
    {
        await using Servidor s = await ArrancarAsync();

        HttpResponseMessage respuesta = await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo());

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.StartsWith("application/json", respuesta.Content.Headers.ContentType?.MediaType);
        JsonElement p = await LeerAsync(respuesta);
        Assert.True(Guid.TryParse(p.GetProperty("pedidoId").GetString(), out _));
        Assert.Equal(Entorno.Sede, p.GetProperty("sedeId").GetString());
        Assert.Equal("PENDIENTE_DESPACHO", p.GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.Null, p.GetProperty("motivo").ValueKind);
        Assert.Equal("HER", p.GetProperty("destinoId").GetString());
        Assert.Equal(200000, p.GetProperty("totalCentimos").GetInt64());
        JsonElement linea = p.GetProperty("lineas")[0];
        Assert.Equal("Pan", linea.GetProperty("nombre").GetString());
        Assert.Equal(50000, linea.GetProperty("precioUnitarioCentimos").GetInt64());
        JsonElement asignacion = p.GetProperty("asignaciones")[0];
        Assert.Equal(Entorno.Sede, asignacion.GetProperty("sedeId").GetString());
        Assert.Equal(4, asignacion.GetProperty("cantidad").GetInt32());
        Assert.True(DateTimeOffset.TryParse(p.GetProperty("creadoEn").GetString(), out _));
    }

    [Fact]
    public async Task PostPedidoRepetido_Responde200ConElMismoPedido()
    {
        await using Servidor s = await ArrancarAsync();

        JsonElement primero = await LeerAsync(await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo()));
        HttpResponseMessage repetida = await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo());

        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.Equal(primero.GetProperty("pedidoId").GetString(), (await LeerAsync(repetida)).GetProperty("pedidoId").GetString());
        Assert.Equal(1, s.Entorno.Stock.Contar("reservar"));
    }

    [Fact]
    public async Task PostPedidoConOtroContenido_Responde409()
    {
        await using Servidor s = await ArrancarAsync();
        await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo(cantidad: 1));

        HttpResponseMessage respuesta = await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo(cantidad: 2));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("CLAVE_REUTILIZADA", (await LeerAsync(respuesta)).GetProperty("codigo").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("no es json")]
    [InlineData("{\"solicitudId\":\"x\",\"destinoId\":\"HER\",\"lineas\":[null]}")]
    [InlineData("{\"solicitudId\":\"11111111-1111-4111-8111-111111111111\",\"destinoId\":\"HER\",\"lineas\":[{\"productoId\":\"PAN\",\"cantidad\":0}]}")]
    public async Task PostPedidoInvalido_Responde400ConElCuerpoComun(string json)
    {
        await using Servidor s = await ArrancarAsync();

        HttpResponseMessage respuesta = await s.Cliente.PostAsync("/api/v1/pedidos", new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("DATOS_INVALIDOS", (await LeerAsync(respuesta)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task PostPedidoSinContentTypeJson_Responde400()
    {
        await using Servidor s = await ArrancarAsync();

        HttpResponseMessage respuesta = await s.Cliente.PostAsync("/api/v1/pedidos", new StringContent("{}", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task SiRutasNoResponde_Responde503ConElCodigoDeDependencia_SinCrearNada()
    {
        await using Servidor s = await ArrancarAsync();
        s.Entorno.Rutas.Caido = true;

        HttpResponseMessage respuesta = await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        Assert.Equal("DEPENDENCIA_NO_DISPONIBLE", (await LeerAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, (await LeerAsync(await s.Cliente.GetAsync("/api/v1/pedidos"))).GetArrayLength());
    }

    [Fact]
    public async Task UnPedidoCancelado_ExponeElMotivoParaLaWeb()
    {
        await using Servidor s = await ArrancarAsync();

        JsonElement p = await LeerAsync(await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo(cantidad: 99, producto: "CAF")));

        Assert.Equal("CANCELADO", p.GetProperty("estado").GetString());
        Assert.Equal("STOCK_INSUFICIENTE", p.GetProperty("motivo").GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrEmpty(p.GetProperty("motivo").GetProperty("mensaje").GetString()));
    }

    [Fact]
    public async Task GetPedidos_PendientesYDetalle()
    {
        await using Servidor s = await ArrancarAsync();
        JsonElement creado = await LeerAsync(await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo()));
        string id = creado.GetProperty("pedidoId").GetString()!;

        JsonElement historial = await LeerAsync(await s.Cliente.GetAsync("/api/v1/pedidos"));
        JsonElement pendientes = await LeerAsync(await s.Cliente.GetAsync("/api/v1/pedidos/pendientes"));
        HttpResponseMessage detalle = await s.Cliente.GetAsync("/api/v1/pedidos/" + id);
        HttpResponseMessage ajeno = await s.Cliente.GetAsync("/api/v1/pedidos/no-existe");

        Assert.Equal(1, historial.GetArrayLength());
        Assert.Equal(1, pendientes.GetArrayLength());
        Assert.Equal(id, (await LeerAsync(detalle)).GetProperty("pedidoId").GetString());
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Equal("PEDIDO_DESCONOCIDO", (await LeerAsync(ajeno)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task LosEndpointsInternos_NoExistenSinLaClaveCorrecta()
    {
        await using Servidor s = await ArrancarAsync();
        object cargas = new { corteEn = DateTimeOffset.Now };

        HttpResponseMessage sinClave = await s.Cliente.SendAsync(Interno("/interno/v1/recorridos/r-1/cargas", cargas, null));
        HttpResponseMessage otraClave = await s.Cliente.SendAsync(Interno("/interno/v1/recorridos/r-1/cargas", cargas, "otra"));
        HttpResponseMessage entrega = await s.Cliente.SendAsync(Interno("/interno/v1/entregas", new { }, "otra"));

        Assert.Equal(HttpStatusCode.NotFound, sinClave.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otraClave.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, entrega.StatusCode);
    }

    [Fact]
    public async Task SinClaveInterna_ElArranqueConTransporteHttpFalla()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ArrancarAsync(clave: ""));
    }

    [Fact]
    public async Task FlujoCompleto_CrearTomarCargasEntregarYEnviarLaVenta()
    {
        await using Servidor s = await ArrancarAsync();
        JsonElement creado = await LeerAsync(await s.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo()));
        string id = creado.GetProperty("pedidoId").GetString()!;
        string recorrido = Guid.NewGuid().ToString();

        HttpResponseMessage cargasRespuesta = await s.Cliente.SendAsync(Interno(
            "/interno/v1/recorridos/" + recorrido + "/cargas", new { corteEn = DateTimeOffset.Now.AddMinutes(5) }));
        JsonElement cargas = await LeerAsync(cargasRespuesta);

        Assert.Equal(HttpStatusCode.OK, cargasRespuesta.StatusCode);
        Assert.Equal(id, cargas[0].GetProperty("pedidoId").GetString());
        Assert.Equal("HER", cargas[0].GetProperty("destinoId").GetString());
        Assert.Equal("EN_REPARTO", (await LeerAsync(await s.Cliente.GetAsync("/api/v1/pedidos/" + id))).GetProperty("estado").GetString());

        HttpResponseMessage entrega = await s.Cliente.SendAsync(Interno("/interno/v1/entregas", new
        {
            pedidoId = id, recorridoId = recorrido, destinoId = "HER",
            entregadoEn = DateTimeOffset.Now, minutosTraslado = 20
        }));
        JsonElement acuse = await LeerAsync(entrega);

        Assert.Equal(HttpStatusCode.OK, entrega.StatusCode);
        Assert.Equal(id, acuse.GetProperty("pedidoId").GetString());
        Assert.Equal("ENTREGADO", acuse.GetProperty("estado").GetString());
        Assert.Single(s.Entorno.Ventas.Recibidos);
        JsonElement final = await LeerAsync(await s.Cliente.GetAsync("/api/v1/pedidos/" + id));
        Assert.Equal(20, final.GetProperty("minutosTraslado").GetInt32());
        Assert.Equal(0, (await LeerAsync(await s.Cliente.GetAsync("/api/v1/pedidos/pendientes"))).GetArrayLength());
    }

    [Fact]
    public async Task EntregaInvalidaOEnConflicto_RespondeConCodigosHttpClaros()
    {
        await using Servidor s = await ArrancarAsync();

        HttpResponseMessage incompleta = await s.Cliente.SendAsync(Interno("/interno/v1/entregas", new { pedidoId = "p" }));
        HttpResponseMessage desconocida = await s.Cliente.SendAsync(Interno("/interno/v1/entregas", new
        {
            pedidoId = "no-existe", recorridoId = "r", destinoId = "HER", entregadoEn = DateTimeOffset.Now, minutosTraslado = 1
        }));
        HttpResponseMessage sinCorte = await s.Cliente.SendAsync(Interno("/interno/v1/recorridos/r/cargas", new { }));

        Assert.Equal(HttpStatusCode.BadRequest, incompleta.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, desconocida.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, sinCorte.StatusCode);
    }

    [Fact]
    public async Task UnSegundoServidorSobreElMismoDirectorio_NoArranca()
    {
        string directorio = Path.Combine(Path.GetTempPath(), "convitec-pedidos-" + Guid.NewGuid().ToString("N"));
        await using Servidor primero = await ArrancarAsync(directorio: directorio);

        await Assert.ThrowsAnyAsync<IOException>(() => ArrancarAsync(directorio: directorio));
    }

    [Fact]
    public async Task LosPedidosSobreviven_AReiniciarElServidor()
    {
        string directorio = Path.Combine(Path.GetTempPath(), "convitec-pedidos-" + Guid.NewGuid().ToString("N"));
        string id;
        await using (Servidor primero = await ArrancarAsync(directorio: directorio, conservar: true))
        {
            id = (await LeerAsync(await primero.Cliente.PostAsJsonAsync("/api/v1/pedidos", Cuerpo()))).GetProperty("pedidoId").GetString()!;
        }
        await using Servidor segundo = new Servidor(await ReabrirAsync(directorio), directorio, new Entorno());

        HttpResponseMessage respuesta = await segundo.Cliente.GetAsync("/api/v1/pedidos/" + id);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    private static async Task<WebApplication> ReabrirAsync(string directorio)
    {
        Entorno entorno = new Entorno();
        string[] args =
        {
            "--sede", Entorno.Sede, "--datos", directorio,
            "--inventarios", Entorno.Sede + "=http://127.0.0.1:1", "--CONVITEC_CLAVE_INTERNA", Clave
        };
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IClienteStockPedidos>(entorno.Stock);
        builder.Services.AddSingleton<IConsultaCatalogoPedidos>(entorno.Catalogo);
        builder.Services.AddSingleton<IClienteRutasPedido>(entorno.Rutas);
        builder.Services.AddSingleton<IPuertoVentasPedidos>(entorno.Ventas);
        WebApplication app = await ServidorPedidos.CrearAsync(builder);
        await app.StartAsync();
        return app;
    }
}
