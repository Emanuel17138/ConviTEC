
using System;
using System.IO;
using ConviTEC.Rutas.Api.Servicios;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Integracion;
using ConviTEC.Rutas.Modelos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ConviTEC.Rutas.Tests
{
    public class FabricaApi : WebApplicationFactory<Program>
    {
        public PuertoPedidosPrueba Puerto { get; }

        private readonly string rutaPersistencia;

        public FabricaApi()
        {
            Puerto = new PuertoPedidosPrueba();

            rutaPersistencia = Path.Combine(
                Path.GetTempPath(),
                "ConviTEC-Rutas-" + Guid.NewGuid().ToString("N") + ".json"
            );
        }

        protected override void ConfigureWebHost(
            IWebHostBuilder builder)
        {
            builder.ConfigureTestServices(servicios =>
            {
                servicios.RemoveAll<IPuertoPedidos>();
                servicios.AddSingleton<IPuertoPedidos>(Puerto);

                servicios.RemoveAll<AlmacenRecorridos>();
                servicios.AddSingleton(
                    new AlmacenRecorridos(rutaPersistencia)
                );
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing && File.Exists(rutaPersistencia))
            {
                File.Delete(rutaPersistencia);
            }
        }
    }

    public class PuertoPedidosPrueba : IPuertoPedidos
    {
        public Carga[] Cargas { get; set; } = Array.Empty<Carga>();

        public bool FallarAlObtenerCargas { get; set; }

        public Carga[] TomarPendientes(
            string recorridoId,
            DateTimeOffset corteEn)
        {
            if (FallarAlObtenerCargas)
            {
                throw new ExcepcionPedidos(
                    "PEDIDOS_NO_DISPONIBLE",
                    "El módulo de Pedidos no está disponible."
                );
            }

            return Cargas;
        }

        public ResultadoEntrega RegistrarEntrega(Entrega entrega)
        {
            return new ResultadoEntrega(
                entrega.PedidoId,
                "ENTREGADO"
            );
        }
    }
}
