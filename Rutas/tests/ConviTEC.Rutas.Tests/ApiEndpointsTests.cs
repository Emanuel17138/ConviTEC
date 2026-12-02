
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Text.Json;
using System;
using System.Net.Http.Json;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Recorridos;
using Microsoft.Extensions.DependencyInjection;
using ConviTEC.Rutas.Integracion;

namespace ConviTEC.Rutas.Tests
{
    public class ApiEndpointsTests
    {
        [Fact]
        public async Task ObtenerDestinos_DebeDevolverEstado200()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta =
                    await cliente.GetAsync("/api/v1/destinos");

                Assert.Equal(
                    HttpStatusCode.OK,
                    respuesta.StatusCode
                );
            }
        }

        [Fact]
        public async Task ObtenerRecorridos_DebeDevolverEstado200()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta =
                    await cliente.GetAsync("/api/v1/recorridos");

                Assert.Equal(
                    HttpStatusCode.OK,
                    respuesta.StatusCode
                );
            }
        }

        [Fact]
        public async Task ObtenerRecorridoInexistente_DebeDevolver404()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta =
                    await cliente.GetAsync(
                        "/api/v1/recorridos/REC-999"
                    );

                Assert.Equal(
                    HttpStatusCode.NotFound,
                    respuesta.StatusCode
                );
            }
        }

        [Fact]
        public async Task ObtenerSiguienteParadaDeRecorridoInexistente_DebeDevolver404()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta =
                    await cliente.GetAsync(
                        "/api/v1/recorridos/REC-999/siguiente"
                    );

                Assert.Equal(
                    HttpStatusCode.NotFound,
                    respuesta.StatusCode
                );
            }
        }

        [Fact]
        public async Task ObtenerDestinos_DebeDevolverLos13DestinosOrdenados()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                HttpResponseMessage respuesta =
                    await cliente.GetAsync("/api/v1/destinos");

                respuesta.EnsureSuccessStatusCode();

                string contenido =
                    await respuesta.Content.ReadAsStringAsync();

                using (JsonDocument documento = JsonDocument.Parse(contenido))
                {
                    JsonElement raiz = documento.RootElement;

                    Assert.Equal(13, raiz.GetArrayLength());

                    JsonElement primerDestino = raiz[0]; 

                    Assert.Equal(
                        "ALA",
                        primerDestino.GetProperty("nodoId").GetString()
                    );

                    Assert.Equal(
                        "Alajuela",
                        primerDestino.GetProperty("nombre").GetString()
                    );
                }
            }
        }

        [Fact]
        public async Task ObtenerSiguienteParadaDeRecorridoFinalizado_DebeDevolverNull()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                ServicioRecorridos servicio =
                    fabrica.Services.GetRequiredService<ServicioRecorridos>();

                DateTimeOffset corteEn = new DateTimeOffset(
                    2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
                );

                servicio.IniciarRecorrido(
                    "REC-VACIO",
                    "SEDE_SJ",
                    corteEn
                );

                HttpResponseMessage respuesta =
                    await cliente.GetAsync(
                        "/api/v1/recorridos/REC-VACIO/siguiente"
                    );

                Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);

                string contenido =
                    await respuesta.Content.ReadAsStringAsync();

                using (JsonDocument documento = JsonDocument.Parse(contenido))
                {
                    Assert.True(
                        documento.RootElement.TryGetProperty(
                            "parada",
                            out JsonElement parada
                        )
                    );

                    Assert.Equal(JsonValueKind.Null, parada.ValueKind);
                }
            }
        }

        [Fact]
        public async Task ObtenerSiguienteParadaDeRecorridoBloqueado_DebeDevolver409()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.Cargas = new[]
                {
                    new Carga("PED-001", "LIB")
                };

                ServicioRecorridos servicio =
                    fabrica.Services.GetRequiredService<ServicioRecorridos>();

                DateTimeOffset corteEn = new DateTimeOffset(
                    2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
                );

                servicio.IniciarRecorrido(
                    "REC-BLOQUEADO",
                    "SEDE_SJ",
                    corteEn
                );

                HttpResponseMessage respuesta =
                    await cliente.GetAsync(
                        "/api/v1/recorridos/REC-BLOQUEADO/siguiente"
                    );

                Assert.Equal(
                    HttpStatusCode.Conflict,
                    respuesta.StatusCode
                );

                string contenido =
                    await respuesta.Content.ReadAsStringAsync();

                using (JsonDocument documento = JsonDocument.Parse(contenido))
                {
                    Assert.Equal(
                        "DESTINO_INALCANZABLE",
                        documento.RootElement.GetProperty("codigo").GetString()
                    );
                }
            }
        }

        [Fact]
        public async Task ObtenerSiguienteParadaConPedidosNoDisponible_DebeDevolver503()
        {
            using (FabricaApi fabrica = new FabricaApi())
            using (HttpClient cliente = fabrica.CreateClient())
            {
                fabrica.Puerto.FallarAlObtenerCargas = true;

                ServicioRecorridos servicio =
                    fabrica.Services.GetRequiredService<ServicioRecorridos>();

                DateTimeOffset corteEn = new DateTimeOffset(
                    2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-6)
                );

                Assert.Throws<ExcepcionPedidos>(() =>
                    servicio.IniciarRecorrido(
                        "REC-PEDIDOS-CAIDO",
                        "SEDE_SJ",
                        corteEn
                    )
                );

                HttpResponseMessage respuesta =
                    await cliente.GetAsync(
                        "/api/v1/recorridos/REC-PEDIDOS-CAIDO/siguiente"
                    );

                Assert.Equal(
                    HttpStatusCode.ServiceUnavailable,
                    respuesta.StatusCode
                );

                string contenido =
                    await respuesta.Content.ReadAsStringAsync();

                using (JsonDocument documento = JsonDocument.Parse(contenido))
                {
                    Assert.Equal(
                        "CARGAS_NO_DISPONIBLES",
                        documento.RootElement.GetProperty("codigo").GetString()
                    );
                }
            }
        }
    }
}
