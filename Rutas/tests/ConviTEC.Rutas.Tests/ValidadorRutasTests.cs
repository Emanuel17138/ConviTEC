
using System.IO;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Modelos;
using Xunit;

namespace ConviTEC.Rutas.Tests
{
    public class ValidadorRutasTests
    {
        private DatosRutas CrearDatosValidos()
        {
            return new DatosRutas
            {
                Nodos = new Nodo[]
                {
                    new Nodo("LIB", "Liberia"),
                    new Nodo("ALA", "Alajuela")
                },

                Conexiones = new Conexion[]
                {
                    new Conexion("R01", "LIB", "ALA", 65)
                },

                Sedes = new Sede[]
                {
                    new Sede(
                        "SEDE_LIB",
                        "Sede Liberia",
                        "Liberia, Guanacaste",
                        "LIB"
                    )
                }
            };
        }

        [Fact]
        public void Validar_DatosCorrectos_NoDebeLanzarExcepcion()
        {
            DatosRutas datos = CrearDatosValidos();

            ValidadorRutas.Validar(datos);
        }

        [Fact]
        public void Validar_NodosDuplicados_DebeLanzarExcepcion()
        {
            DatosRutas datos = CrearDatosValidos();

            datos.Nodos = new Nodo[]
            {
                new Nodo("LIB", "Liberia"),
                new Nodo("LIB", "Liberia repetida")
            };

            Assert.Throws<InvalidDataException>(
                () => ValidadorRutas.Validar(datos)
            );
        }

        [Fact]
        public void Validar_ConexionConNodoInexistente_DebeLanzarExcepcion()
        {
            DatosRutas datos = CrearDatosValidos();

            datos.Conexiones = new Conexion[]
            {
                new Conexion("R01", "LIB", "CAR", 65)
            };

            Assert.Throws<InvalidDataException>(
                () => ValidadorRutas.Validar(datos)
            );
        }

        [Fact]
        public void Validar_MinutosNegativos_DebeLanzarExcepcion()
        {
            DatosRutas datos = CrearDatosValidos();

            datos.Conexiones = new Conexion[]
            {
                new Conexion("R01", "LIB", "ALA", -10)
            };

            Assert.Throws<InvalidDataException>(
                () => ValidadorRutas.Validar(datos)
            );
        }

        [Fact]
        public void Validar_ConexionesDuplicadas_DebeLanzarExcepcion()
        {
            DatosRutas datos = CrearDatosValidos();

            datos.Conexiones = new Conexion[]
            {
                new Conexion("R01", "LIB", "ALA", 65),
                new Conexion("R01", "ALA", "LIB", 65)
            };

            Assert.Throws<InvalidDataException>(
                () => ValidadorRutas.Validar(datos)
            );
        }

        [Fact]
        public void Validar_SedeConNodoInexistente_DebeLanzarExcepcion()
        {
            DatosRutas datos = CrearDatosValidos();

            datos.Sedes = new Sede[]
            {
                new Sede(
                    "SEDE_CAR",
                    "Sede Cartago",
                    "Cartago",
                    "CAR"
                )
            };

            Assert.Throws<InvalidDataException>(
                () => ValidadorRutas.Validar(datos)
            );
        }
    }
}
