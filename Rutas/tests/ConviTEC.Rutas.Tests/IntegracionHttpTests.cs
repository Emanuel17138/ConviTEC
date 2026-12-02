using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using ConviTEC.Rutas.Modelos;
using Microsoft.AspNetCore.Hosting;

namespace ConviTEC.Rutas.Tests
{
    // Endpoints que usan la web y Pedidos: validar ruta, iniciar recorrido y confirmar entrega.
    public class IntegracionHttpTests
    {
        private const string Pedido = "10000000-0000-4000-8000-0000000000a1";

        private sealed class FabricaDemostracion : FabricaApi
        {
            protected override void ConfigureWebHost(IWebHostBuilder builder)
            {
                base.ConfigureWebHost(builder);
                builder.UseSetting("Rutas:ModoDemostracion", "true");
            }
        }

        private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
        {
            using JsonDocument documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            return documento.RootElement.Clone();
        }

        [Theory]
        [InlineData("SEDE_SJ", "HER", true)]
        [InlineData("SJ", "LIM", true)]
        [InlineData("SEDE_LIB", "CAN", true)]
        [InlineData("SEDE_SJ", "NO_EXISTE", false)]
        [InlineData("NO_EXISTE", "HER", false)]
        public async Task ValidarRuta_UsaLaBusquedaDeCaminoDelGrafo(string origen, string destino, bool esperado)
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta = await cliente.GetAsync(
                    "/api/v1/rutas/validar?origen=" + origen + "&destino=" + destino);

                Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
                Assert.Equal(esperado, (await LeerAsync(respuesta)).GetProperty("alcanzable").GetBoolean());
            }
        }

        [Fact]
        public async Task ValidarRuta_SinParametros_Devuelve400()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta = await cliente.GetAsync("/api/v1/rutas/validar?origen=SEDE_SJ");

                Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            }
        }

        [Fact]
        public async Task IniciarRecorrido_SinSede_Devuelve400()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/v1/recorridos", new { });

                Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            }
        }

        [Fact]
        public async Task IniciarRecorrido_ConIdQueNoEsUuid_Devuelve400()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = "REC-1" });

                Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            }
        }

        [Fact]
        public async Task IniciarRecorrido_ConSedeDesconocida_Devuelve400()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos", new { sedeId = "OTRA" });

                Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            }
        }

        [Fact]
        public async Task IniciarRecorrido_TomaLasCargasDePedidos_YRepetirLoDevuelveIgual()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.Cargas = new[] { new Carga(Pedido, "HER") };
                string id = Guid.NewGuid().ToString();

                HttpResponseMessage primera = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });
                HttpResponseMessage repetida = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });

                Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
                JsonElement recorrido = await LeerAsync(primera);
                Assert.Equal(id, recorrido.GetProperty("recorridoId").GetString());
                Assert.Equal("SEDE_SJ", recorrido.GetProperty("sedeId").GetString());
                Assert.Equal("EN_CURSO", recorrido.GetProperty("estado").GetString());

                HttpResponseMessage lista = await cliente.GetAsync("/api/v1/recorridos");
                Assert.Equal(1, (await LeerAsync(lista)).GetArrayLength());
                Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
                Assert.Equal(id, (await LeerAsync(repetida)).GetProperty("recorridoId").GetString());
            }
        }

        [Fact]
        public async Task IniciarRecorrido_SiPedidosFalla_Devuelve503_YSePuedeReintentarConElMismoId()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                string id = Guid.NewGuid().ToString();
                fabrica.Puerto.FallarAlObtenerCargas = true;

                HttpResponseMessage fallida = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });

                Assert.Equal(HttpStatusCode.ServiceUnavailable, fallida.StatusCode);
                Assert.Equal("PEDIDOS_NO_DISPONIBLE", (await LeerAsync(fallida)).GetProperty("codigo").GetString());

                fabrica.Puerto.FallarAlObtenerCargas = false;
                fabrica.Puerto.Cargas = new[] { new Carga(Pedido, "HER") };
                HttpResponseMessage reintento = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });

                Assert.Equal(HttpStatusCode.OK, reintento.StatusCode);
            }
        }

        [Fact]
        public async Task ConfirmarEntrega_AntesDeLaHoraDeLlegada_Devuelve409()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.Cargas = new[] { new Carga(Pedido, "HER") };
                string id = Guid.NewGuid().ToString();
                await cliente.PostAsJsonAsync("/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });
                await cliente.GetAsync("/api/v1/recorridos/" + id + "/siguiente");

                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos/" + id + "/entregas", new { pedidoId = Pedido });

                Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
                Assert.Equal("ENTREGA_ANTICIPADA", (await LeerAsync(respuesta)).GetProperty("codigo").GetString());
            }
        }

        [Fact]
        public async Task ConfirmarEntrega_SinCalcularLaParada_Devuelve409()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.Cargas = new[] { new Carga(Pedido, "HER") };
                string id = Guid.NewGuid().ToString();
                await cliente.PostAsJsonAsync("/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });

                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos/" + id + "/entregas", new { pedidoId = Pedido });

                Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
                Assert.Equal("SIN_PARADA_EN_PROCESO", (await LeerAsync(respuesta)).GetProperty("codigo").GetString());
            }
        }

        [Fact]
        public async Task ConfirmarEntrega_RecorridoInexistente_Devuelve404()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos/" + Guid.NewGuid() + "/entregas", new { pedidoId = Pedido });

                Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
            }
        }

        [Fact]
        public async Task ConfirmarEntrega_EnModoDemostracion_NoEsperaLosMinutosSimulados_YFinalizaElRecorrido()
        {
            using (FabricaDemostracion fabrica = new FabricaDemostracion())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.Cargas = new[] { new Carga(Pedido, "HER") };
                string id = Guid.NewGuid().ToString();
                await cliente.PostAsJsonAsync("/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });
                await cliente.GetAsync("/api/v1/recorridos/" + id + "/siguiente");

                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos/" + id + "/entregas", new { pedidoId = Pedido });

                Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
                JsonElement acuse = await LeerAsync(respuesta);
                Assert.Equal(Pedido, acuse.GetProperty("pedidoId").GetString());
                Assert.Equal("ENTREGADO", acuse.GetProperty("estado").GetString());

                JsonElement recorrido = await LeerAsync(await cliente.GetAsync("/api/v1/recorridos/" + id));
                Assert.Equal("FINALIZADO", recorrido.GetProperty("estado").GetString());
                Assert.Equal(20, recorrido.GetProperty("minutosTotales").GetInt32());
            }
        }

        [Fact]
        public async Task ConfirmarEntrega_DePedidoQueNoEstaEnLaParada_Devuelve400()
        {
            using (FabricaDemostracion fabrica = new FabricaDemostracion())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.Cargas = new[] { new Carga(Pedido, "HER") };
                string id = Guid.NewGuid().ToString();
                await cliente.PostAsJsonAsync("/api/v1/recorridos", new { sedeId = "SEDE_SJ", recorridoId = id });
                await cliente.GetAsync("/api/v1/recorridos/" + id + "/siguiente");

                HttpResponseMessage respuesta = await cliente.PostAsJsonAsync(
                    "/api/v1/recorridos/" + id + "/entregas", new { pedidoId = "otro-pedido" });

                Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
            }
        }
    }
}
