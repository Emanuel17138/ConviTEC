
using System;
using System.IO;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Grafo;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Recorridos;
using Xunit;

namespace ConviTEC.Rutas.Tests
{
    public class ConstructorRecorridosTests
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

        private ConstructorRecorridos CrearConstructor()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("DEST_HEREDIA", "HER"),
                new Destino("DEST_CARTAGO", "CAR"),
                new Destino("DEST_LIBERIA", "LIB")
            };

            return new ConstructorRecorridos(grafo, destinos);
        }

        [Fact]
        public void ConstruirParadas_DebeOrdenarDestinosPorMenorTiempo()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-003", "DEST_CARTAGO"),
                new Carga("PED-002", "DEST_HEREDIA"),
                new Carga("PED-001", "DEST_HEREDIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Parada[] paradas = constructor.ConstruirParadas(
                "SJ",
                cargas,
                corteEn,
                out int minutosTotales
            );

            Assert.Equal(2, paradas.Length);

            // Primera parada: Heredia.
            Assert.Equal("DEST_HEREDIA", paradas[0].DestinoId);
            Assert.Equal(20, paradas[0].MinutosTramo);
            Assert.Equal(20, paradas[0].MinutosAcumulados);

            // Segunda parada: Cartago.
            Assert.Equal("DEST_CARTAGO", paradas[1].DestinoId);
            Assert.Equal(65, paradas[1].MinutosTramo);
            Assert.Equal(85, paradas[1].MinutosAcumulados);

            Assert.Equal(
                corteEn.AddMinutes(20),
                paradas[0].LlegadaEn
            );

            Assert.Equal(
                corteEn.AddMinutes(85),
                paradas[1].LlegadaEn
            );

            // Tiempo total del recorrido.
            Assert.Equal(85, minutosTotales);


        }

        [Fact]
        public void ConstruirParadas_DebeAgruparYOrdenarPedidos()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-005", "DEST_HEREDIA"),
                new Carga("PED-002", "DEST_HEREDIA"),
                new Carga("PED-003", "DEST_CARTAGO"),
                new Carga("PED-001", "DEST_HEREDIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Parada[] paradas = constructor.ConstruirParadas(
                "SJ",
                cargas,
                corteEn,
                out int minutosTotales
            );

            Assert.Equal(2, paradas.Length);

            string[] pedidosEsperados =
            {
                "PED-001",
                "PED-002",
                "PED-005"
            };

            Assert.Equal(pedidosEsperados, paradas[0].PedidoIds);

            Assert.Single(paradas[1].PedidoIds);
            Assert.Equal("PED-003", paradas[1].PedidoIds[0]);
        }

        [Fact]
        public void ConstruirParadas_DebeResolverEmpatesPorNodoId()
        {
            DatosRutas datos = new DatosRutas();

            datos.Nodos = new Nodo[]
            {
                new Nodo("S", "Origen"),
                new Nodo("A", "Destino A"),
                new Nodo("B", "Destino B")
            };

            datos.Conexiones = new Conexion[]
            {
                new Conexion("R01", "S", "A", 10),
                new Conexion("R02", "S", "B", 10)
            };

            GrafoRutas grafo = new GrafoRutas(datos);

            Destino[] destinos =
            {
                new Destino("DEST_B", "B"),
                new Destino("DEST_A", "A")
            };

            ConstructorRecorridos constructor =
                new ConstructorRecorridos(grafo, destinos);

            Carga[] cargas =
            {
                new Carga("PED-002", "DEST_B"),
                new Carga("PED-001", "DEST_A")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Parada[] paradas = constructor.ConstruirParadas(
                "S",
                cargas,
                corteEn,
                out int minutosTotales
            );

            Assert.Equal(2, paradas.Length);

            Assert.Equal("DEST_A", paradas[0].DestinoId);
            Assert.Equal("DEST_B", paradas[1].DestinoId);

            Assert.Equal(10, paradas[0].MinutosTramo);
            Assert.Equal(20, paradas[1].MinutosTramo);
            Assert.Equal(30, minutosTotales);
        }
        [Fact]
        public void ConstruirParadas_SinCargas_DebeRetornarArregloVacio()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas = new Carga[0];  

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Parada[] paradas = constructor.ConstruirParadas(
                "SJ",
                cargas,
                corteEn,
                out int minutosTotales
            );

            Assert.Empty(paradas);
            Assert.Equal(0, minutosTotales);
        }

        [Fact]
        public void ConstruirParadas_DestinoDesconocido_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_INEXISTENTE")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<InvalidOperationException>(() =>
                constructor.ConstruirParadas(
                    "SJ",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_DestinoInalcanzable_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_LIBERIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<InvalidOperationException>(() =>
                constructor.ConstruirParadas(
                    "SJ",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_MismoNodoOrigen_DebeTenerCeroMinutos()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("DEST_SJ", "SJ")
            };

            ConstructorRecorridos constructor =
                new ConstructorRecorridos(grafo, destinos);

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_SJ")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Parada[] paradas = constructor.ConstruirParadas(
                "SJ",
                cargas,
                corteEn,
                out int minutosTotales
            );

            Assert.Single(paradas);

            Assert.Equal("DEST_SJ", paradas[0].DestinoId);

            Assert.Single(paradas[0].Camino);
            Assert.Equal("SJ", paradas[0].Camino[0]);

            Assert.Equal(0, paradas[0].MinutosTramo);
            Assert.Equal(0, paradas[0].MinutosAcumulados);
            Assert.Equal(corteEn, paradas[0].LlegadaEn);

            Assert.Equal(0, minutosTotales);
        }

        [Fact]
        public void Constructor_NodoDestinoInexistente_DebeLanzarExcepcion()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("DEST_INVALIDO", "NODO_X")
            };

            Assert.Throws<ArgumentException>(() =>
                new ConstructorRecorridos(grafo, destinos)
            );
        }

        [Fact]
        public void Constructor_DestinosDuplicados_DebeLanzarExcepcion()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("DEST_HEREDIA", "HER"),
                new Destino("DEST_HEREDIA", "SJ")
            };

            Assert.Throws<ArgumentException>(() =>
                new ConstructorRecorridos(grafo, destinos)
            );
        }

        [Fact]
        public void Constructor_DestinoConIdVacio_DebeLanzarExcepcion()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("", "HER")
            };

            Assert.Throws<ArgumentException>(() =>
                new ConstructorRecorridos(grafo, destinos)
            );
        }

        [Fact]
        public void Constructor_DestinoConNodoVacio_DebeLanzarExcepcion()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("DEST_HEREDIA", "")
            };

            Assert.Throws<ArgumentException>(() =>
                new ConstructorRecorridos(grafo, destinos)
            );
        }

        [Fact]
        public void ConstruirParadas_CargaNula_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                null!
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "SJ",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_PedidoIdVacio_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("", "DEST_HEREDIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "SJ",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_DestinoIdVacio_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "SJ",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_OrigenVacio_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_HEREDIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_OrigenInexistente_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_HEREDIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "NODO_INEXISTENTE",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void Constructor_DestinosDebeMantenerCopiaIndependiente()
        {
            GrafoRutas grafo = CrearGrafo();

            Destino[] destinos =
            {
                new Destino("DEST_HEREDIA", "HER")
            };

            ConstructorRecorridos constructor =
                new ConstructorRecorridos(grafo, destinos);

            // Modificamos el arreglo y el objeto originales.
            destinos[0].DestinoId = "DEST_CARTAGO";
            destinos[0].NodoId = "CAR";

            destinos[0] = new Destino("DEST_OTRO", "CAR");

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_HEREDIA")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Parada[] paradas = constructor.ConstruirParadas(
                "SJ",
                cargas,
                corteEn,
                out int minutosTotales
            );

            Assert.Single(paradas);
            Assert.Equal("DEST_HEREDIA", paradas[0].DestinoId);
            Assert.Equal(20, minutosTotales);
        }

        [Fact]
        public void ConstruirParadas_PedidoDuplicado_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_HEREDIA"),
                new Carga("PED-001", "DEST_CARTAGO")
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0,
                TimeSpan.FromHours(-6)
            );

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "SJ",
                    cargas,
                    corteEn,
                    out int minutosTotales
                )
            );
        }

        [Fact]
        public void ConstruirParadas_CargaNulaDespuesDeUnaValida_DebeLanzarExcepcion()
        {
            ConstructorRecorridos constructor = CrearConstructor();

            Carga[] cargas =
            {
                new Carga("PED-001", "DEST_HEREDIA"),
                null!
            };

            DateTimeOffset corteEn = new DateTimeOffset(
                2026, 11, 29, 11, 0, 0, TimeSpan.FromHours(-6));

            Assert.Throws<ArgumentException>(() =>
                constructor.ConstruirParadas(
                    "SJ", cargas, corteEn, out int minutosTotales));
        }
    }
}
