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

    private sealed class ClientePrueba(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string nombre) => new(handler, disposeHandler: false);
    }
}
