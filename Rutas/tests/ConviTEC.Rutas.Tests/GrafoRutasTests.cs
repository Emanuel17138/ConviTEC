
using System;
using System.IO;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Grafo;
using ConviTEC.Rutas.Modelos;
using Xunit;

namespace ConviTEC.Rutas.Tests
{
    public class GrafoRutasTests
    {
        private GrafoRutas CrearGrafo()
        {
            string ruta = Path.Combine(
                AppContext.BaseDirectory,
                "Datos",
                "rutas.json"
            );

            DatosRutas datos = CargadorRutas.Cargar(ruta);

            return new GrafoRutas(datos);
        }

        [Fact]
        public void CrearGrafo_DebeContenerTreceNodos()
        {
            GrafoRutas grafo = CrearGrafo();

            Assert.Equal(13, grafo.ObtenerNodos().Length);
        }

        [Fact]
        public void CrearGrafo_DebeOrdenarLosNodosPorIdentificador()
        {
            GrafoRutas grafo = CrearGrafo();

            var nodos = grafo.ObtenerNodos();

            for (int i = 0; i < nodos.Length - 1; i++)
            {
                Assert.True(
                    string.Compare(
                        nodos[i].NodoId,
                        nodos[i + 1].NodoId,
                        StringComparison.Ordinal
                    ) < 0
                );
            }
        }

        [Fact]
        public void ObtenerMinutos_DebeDevolverLosMinutosCorrectos()
        {
            GrafoRutas grafo = CrearGrafo();

            Assert.Equal(65, grafo.ObtenerMinutos("LIB", "CAN"));
            Assert.Equal(45, grafo.ObtenerMinutos("SJ", "CAR"));
            Assert.Equal(15, grafo.ObtenerMinutos("CAR", "PAR"));
        }

        [Fact]
        public void ObtenerMinutos_DebeSerBidireccional()
        {
            GrafoRutas grafo = CrearGrafo();

            Assert.Equal(
                grafo.ObtenerMinutos("LIB", "CAN"),
                grafo.ObtenerMinutos("CAN", "LIB")
            );
        }

        [Fact]
        public void ObtenerMinutos_SinConexionDebeDevolverInfinito()
        {
            GrafoRutas grafo = CrearGrafo();

            Assert.Equal(
                int.MaxValue,
                grafo.ObtenerMinutos("LIB", "CAR")
            );
        }

        [Fact]
        public void ExisteConexion_DebeIdentificarConexionesDirectas()
        {
            GrafoRutas grafo = CrearGrafo();

            Assert.True(grafo.ExisteConexion("LIB", "CAN"));
            Assert.False(grafo.ExisteConexion("LIB", "CAR"));
        }

        [Fact]
        public void BuscarCamino_DebeEncontrarLaRutaMasCorta()
        {
            GrafoRutas grafo = CrearGrafo();

            string[] camino = grafo.BuscarCamino(
                "PUN",
                "CAR",
                out int minutos
            );

            string[] esperado = { "PUN", "ALA", "SJ", "CAR" };

            Assert.Equal(esperado, camino);
            Assert.Equal(160, minutos);
        }

        [Fact]
        public void BuscarCamino_MismoOrigenYDestino_DebeDevolverCero()
        {
            GrafoRutas grafo = CrearGrafo();

            string[] camino = grafo.BuscarCamino(
                "SJ",
                "SJ",
                out int minutos
            );

            Assert.Equal(new string[] { "SJ" }, camino);
            Assert.Equal(0, minutos);
        }

        [Fact]
        public void BuscarCamino_DestinosInalcanzables_DebeDevolverCaminoVacio()
        {
            GrafoRutas grafo = CrearGrafo();

            string[] camino = grafo.BuscarCamino(
                "LIB",
                "CAR",
                out int minutos
            );

            Assert.Empty(camino);
            Assert.Equal(int.MaxValue, minutos);
        }

        [Fact]
        public void BuscarCamino_NodoInexistente_DebeDevolverCaminoVacio()
        {
            GrafoRutas grafo = CrearGrafo();

            string[] camino = grafo.BuscarCamino(
                "LIB",
                "XXX",
                out int minutos
            );

            Assert.Empty(camino);
            Assert.Equal(int.MaxValue, minutos);
        }

        [Fact]
        public void BuscarCamino_CostosIguales_DebeConservarElPrimerPredecesor()
        {
            DatosRutas datos = new DatosRutas();

            datos.Nodos = new Nodo[]
            {
                new Nodo("S", "Origen"),
                new Nodo("A", "Alternativa A"),
                new Nodo("B", "Alternativa B"),
                new Nodo("D", "Destino")
            };

            datos.Conexiones = new Conexion[]
            {
                new Conexion("R01", "S", "A", 1),
                new Conexion("R02", "S", "B", 1),
                new Conexion("R03", "A", "D", 1),
                new Conexion("R04", "B", "D", 1)
            };

            GrafoRutas grafo = new GrafoRutas(datos);

            string[] camino = grafo.BuscarCamino(
                "S",
                "D",
                out int minutos
            );

            string[] esperado = { "S", "A", "D" };

            Assert.Equal(esperado, camino);
            Assert.Equal(2, minutos);
        }

    }
}
