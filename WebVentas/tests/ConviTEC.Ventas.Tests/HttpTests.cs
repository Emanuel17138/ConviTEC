using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace ConviTEC.Ventas.Tests;

public sealed class HttpTests
{
    private static readonly string Evento = """
        {"pedidoId":"10000000-0000-4000-8000-000000000001","sedeId":"SJ","recorridoId":"30000000-0000-4000-8000-000000000001","destinoId":"HER","entregadoEn":"2026-11-25T11:20:00-06:00","minutosTraslado":20,"lineas":[{"productoId":"CAF","nombre":"Café","cantidad":2,"precioUnitarioCentimos":150000}],"totalCentimos":300000}
        """;

    private sealed class ServicioRutas : HttpMessageHandler
    {
        public int ConsultasSiguiente { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            var path = req.RequestUri!.AbsolutePath;
            string cuerpo = path switch
            {
                "/api/v1/recorridos" => """[{"recorridoId":"uno","sedeId":"SJ"},{"recorridoId":"otro","sedeId":"LIB"}]""",
                "/api/v1/recorridos/otro" => """{"sedeId":"LIB"}""",
                "/api/v1/recorridos/uno" => """{"sedeId":"SJ"}""",
                "/api/v1/recorridos/uno/siguiente" => """{"parada":null}""",
                _ => throw new Exception("Petición inesperada " + path)
            };
            if (path.EndsWith("/siguiente")) ConsultasSiguiente++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(cuerpo, Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task ContratosHttpVentaLocalRecuperacionYConsultas()
    {
        string dir = Directory.CreateTempSubdirectory("convitec-http-").FullName;
        try
        {
            for (int arranque = 0; arranque < 2; arranque++)
            {
                var builder = WebApplication.CreateBuilder();
                builder.Configuration["sede"] = "SJ"; builder.Configuration["datos"] = dir;
                builder.Configuration["CONVITEC_CLAVE_ENTREGAS"] = "solo-pruebas";
                builder.Logging.ClearProviders();
                var memoria = new ServidorMemoria(); builder.Services.AddSingleton<IServer>(memoria);
                await using var app = ServidorWeb.Crear(builder);
                await app.StartAsync();
                if (arranque == 0) Assert.Equal("[]", (await memoria.Solicitar("/api/v1/ventas")).Cuerpo);
                Assert.Equal(404, (await memoria.Solicitar("/interno/v1/entregas", Evento)).Estado);
                Assert.Equal(400, (await memoria.Solicitar("/interno/v1/entregas", "{}", "solo-pruebas")).Estado);
                Assert.Equal(200, (await memoria.Solicitar("/interno/v1/entregas", Evento, "solo-pruebas")).Estado);
                var conflicto = Evento.Replace("HER", "CAR");
                Assert.Equal(409, (await memoria.Solicitar("/interno/v1/entregas", conflicto, "solo-pruebas")).Estado);
                var ventas = await memoria.Solicitar("/api/v1/ventas");
                Assert.Equal(200, ventas.Estado);
                using var doc = JsonDocument.Parse(ventas.Cuerpo); Assert.Equal(1, doc.RootElement.GetArrayLength());
                Assert.Contains("300000", (await memoria.Solicitar("/api/v1/estadisticas/ingresos")).Cuerpo);
                Assert.Contains("CAF", (await memoria.Solicitar("/api/v1/estadisticas/producto-estrella")).Cuerpo);
                Assert.Contains("\"unidades\":2", (await memoria.Solicitar("/api/v1/estadisticas/productos")).Cuerpo);
                Assert.Contains("\"colonesPorMinuto\":150", (await memoria.Solicitar("/api/v1/estadisticas/peores-pedidos")).Cuerpo);
                Assert.Equal(503, (await memoria.Solicitar("/api/v1/pedidos")).Estado);
                await app.StopAsync();
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task FiltraRecorridosYVerificaSedeAntesDeConsultarSiguiente()
    {
        string dir = Directory.CreateTempSubdirectory("convitec-http-").FullName;
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.Configuration["sede"] = "SJ"; builder.Configuration["datos"] = dir;
            builder.Configuration["Modulos:Rutas"] = "http://localhost:5201";
            builder.Logging.ClearProviders();
            var memoria = new ServidorMemoria(); builder.Services.AddSingleton<IServer>(memoria);
            var rutas = new ServicioRutas();
            builder.Services.AddSingleton<IHttpClientFactory>(new ClientePrueba(rutas));
            await using var app = ServidorWeb.Crear(builder);
            await app.StartAsync();
            var lista = await memoria.Solicitar("/api/v1/recorridos");
            Assert.Equal(200, lista.Estado); Assert.DoesNotContain("LIB", lista.Cuerpo);
            Assert.Equal(404, (await memoria.Solicitar("/api/v1/recorridos/otro/siguiente")).Estado);
            Assert.Equal(0, rutas.ConsultasSiguiente);
            Assert.Equal(200, (await memoria.Solicitar("/api/v1/recorridos/uno/siguiente")).Estado);
            Assert.Equal(1, rutas.ConsultasSiguiente);
            await app.StopAsync();
        }
        finally { Directory.Delete(dir, true); }
    }

    private sealed class RutasConSedeNoTexto : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent("""[{"recorridoId":"raro","sedeId":5},{"recorridoId":"uno","sedeId":"SJ"}]""",
                    Encoding.UTF8, "application/json")
            });
    }

    [Fact]
    public async Task IgnoraRegistrosAjenosCuyoSedeIdNoEsTexto()
    {
        string dir = Directory.CreateTempSubdirectory("convitec-http-").FullName;
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.Configuration["sede"] = "SJ"; builder.Configuration["datos"] = dir;
            builder.Configuration["Modulos:Rutas"] = "http://localhost:5201";
            builder.Logging.ClearProviders();
            var memoria = new ServidorMemoria(); builder.Services.AddSingleton<IServer>(memoria);
            builder.Services.AddSingleton<IHttpClientFactory>(new ClientePrueba(new RutasConSedeNoTexto()));
            await using var app = ServidorWeb.Crear(builder);
            await app.StartAsync();
            var lista = await memoria.Solicitar("/api/v1/recorridos");
            Assert.Equal(200, lista.Estado);
            Assert.DoesNotContain("raro", lista.Cuerpo); Assert.Contains("uno", lista.Cuerpo);
            await app.StopAsync();
        }
        finally { Directory.Delete(dir, true); }
    }

    private sealed class RutasEscritura : HttpMessageHandler
    {
        public string? CuerpoInicio { get; private set; }
        public int Entregas { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            var path = req.RequestUri!.AbsolutePath;
            string cuerpo;
            switch (path)
            {
                case "/api/v1/recorridos" when req.Method == HttpMethod.Post:
                    CuerpoInicio = await req.Content!.ReadAsStringAsync(token);
                    cuerpo = """{"recorridoId":"nuevo","sedeId":"SJ","estado":"EN_CURSO"}"""; break;
                case "/api/v1/recorridos/uno": cuerpo = """{"sedeId":"SJ"}"""; break;
                case "/api/v1/recorridos/otro": cuerpo = """{"sedeId":"LIB"}"""; break;
                case "/api/v1/recorridos/uno/entregas":
                    Entregas++; cuerpo = """{"pedidoId":"p","estado":"ENTREGADO"}"""; break;
                default: throw new Exception("Petición inesperada " + path);
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task IniciarRecorridoUsaLaSedeDeLaInstanciaYConfirmarEntregaVerificaLaSedeDelRecorrido()
    {
        string dir = Directory.CreateTempSubdirectory("convitec-http-").FullName;
        try
        {
            var builder = WebApplication.CreateBuilder();
            builder.Configuration["sede"] = "SJ"; builder.Configuration["datos"] = dir;
            builder.Configuration["Modulos:Rutas"] = "http://localhost:5201";
            builder.Logging.ClearProviders();
            var memoria = new ServidorMemoria(); builder.Services.AddSingleton<IServer>(memoria);
            var rutas = new RutasEscritura();
            builder.Services.AddSingleton<IHttpClientFactory>(new ClientePrueba(rutas));
            await using var app = ServidorWeb.Crear(builder);
            await app.StartAsync();

            // El navegador intenta imponer otra sede y campos de más: solo pasan recorridoId y corteEn.
            var inicio = await memoria.Solicitar("/api/v1/recorridos",
                """{"sedeId":"LIB","recorridoId":"abc","corteEn":"2026-11-25T10:00:00-06:00","extra":1}""");
            Assert.Equal(200, inicio.Estado); Assert.Contains("nuevo", inicio.Cuerpo);
            using (var enviado = JsonDocument.Parse(rutas.CuerpoInicio!))
            {
                Assert.Equal("SJ", enviado.RootElement.GetProperty("sedeId").GetString());
                Assert.Equal("abc", enviado.RootElement.GetProperty("recorridoId").GetString());
                Assert.False(enviado.RootElement.TryGetProperty("extra", out _));
            }
            Assert.Equal(400, (await memoria.Solicitar("/api/v1/recorridos", "[]")).Estado);
            Assert.Equal(400, (await memoria.Solicitar("/api/v1/recorridos", """{"recorridoId":5}""")).Estado);

            // Confirmar una entrega: un recorrido de otra sede nunca llega a Rutas; uno propio devuelve el acuse sin filtrarlo.
            Assert.Equal(404, (await memoria.Solicitar("/api/v1/recorridos/otro/entregas", """{"pedidoId":"p"}""")).Estado);
            Assert.Equal(0, rutas.Entregas);
            var entrega = await memoria.Solicitar("/api/v1/recorridos/uno/entregas", """{"pedidoId":"p"}""");
            Assert.Equal(200, entrega.Estado); Assert.Contains("ENTREGADO", entrega.Cuerpo);
            Assert.Equal(1, rutas.Entregas);
            await app.StopAsync();
        }
        finally { Directory.Delete(dir, true); }
    }

    private sealed class ClientePrueba(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string nombre) => new(handler, disposeHandler: false);
    }
}
