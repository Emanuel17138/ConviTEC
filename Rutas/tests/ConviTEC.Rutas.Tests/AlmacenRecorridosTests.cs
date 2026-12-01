
using System;
using System.IO;
using Xunit;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Tests
{
    public class AlmacenRecorridosTests
    {
        [Fact]
        public void GuardarYCargar_DebeConservarElEstado()
        {
            string directorio = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString()
            );

            string ruta = Path.Combine(
                directorio,
                "recorridos.json"
            );

            try
            {
                AlmacenRecorridos almacen =
                    new AlmacenRecorridos(ruta);

                EstadoPersistenciaRecorridos estado =
                    new EstadoPersistenciaRecorridos();

                estado.CargasPendientes = new Carga[][]
                {
                    new Carga[]
                    {
                        new Carga("PED-001", "HER"),
                        new Carga("PED-002", "HER")
                    }
                };

                estado.ParadasEnProceso = new Parada?[]
                {
                    new Parada(
                        "HER",
                        new string[] { "SJ", "HER" },
                        new string[] { "PED-001", "PED-002" },
                        20,
                        20,
                        new DateTimeOffset(
                            2026, 11, 30, 11, 20, 0,
                            TimeSpan.FromHours(-6)
                        )
                    )
                };

                estado.MinutosAcumulados = new int[] { 0 };

                estado.ConfirmacionesEnProceso = new bool[][]
                {
                    new bool[] { true, false }
                };

                estado.CargasObtenidas = new bool[] { true };

                almacen.Guardar(estado);

                EstadoPersistenciaRecorridos recuperado =
                    almacen.Cargar();

                Assert.Equal(
                    "PED-001",
                    recuperado.CargasPendientes[0][0].PedidoId
                );

                Assert.Equal(
                    "HER",
                    recuperado.ParadasEnProceso[0]!.DestinoId
                );

                Assert.Equal(
                    new string[] { "SJ", "HER" },
                    recuperado.ParadasEnProceso[0]!.Camino
                );

                Assert.Equal(
                    20,
                    recuperado.ParadasEnProceso[0]!.MinutosAcumulados
                );

                Assert.True(
                    recuperado.ConfirmacionesEnProceso[0][0]
                );

                Assert.False(
                    recuperado.ConfirmacionesEnProceso[0][1]
                );

                Assert.True(
                    recuperado.CargasObtenidas[0]
                );

                Assert.True(File.Exists(ruta));
            }
            finally
            {
                if (Directory.Exists(directorio))
                {
                    Directory.Delete(directorio, true);
                }
            }
        }

        [Fact]
        public void Cargar_SinArchivo_DebeRetornarEstadoVacio()
        {
            string ruta = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString(),
                "recorridos.json"
            );

            AlmacenRecorridos almacen =
                new AlmacenRecorridos(ruta);

            EstadoPersistenciaRecorridos estado =
                almacen.Cargar();

            Assert.Empty(estado.Recorridos);
            Assert.Empty(estado.CargasPendientes);
            Assert.Empty(estado.ParadasEnProceso);
            Assert.Empty(estado.MinutosAcumulados);
            Assert.Empty(estado.ConfirmacionesEnProceso);
            Assert.Empty(estado.CargasObtenidas);
        }

        [Fact]
        public void Cargar_JsonInvalido_DebeLanzarInvalidDataException()
        {
            string directorio = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString()
            );

            string ruta = Path.Combine(
                directorio,
                "recorridos.json"
            );

            try
            {
                Directory.CreateDirectory(directorio);

                File.WriteAllText(ruta, "{ JSON inválido");

                AlmacenRecorridos almacen =
                    new AlmacenRecorridos(ruta);

                InvalidDataException excepcion =
                    Assert.Throws<InvalidDataException>(
                        () => almacen.Cargar()
                    );

                Assert.IsType<System.Text.Json.JsonException>(
                    excepcion.InnerException
                );
            }
            finally
            {
                if (Directory.Exists(directorio))
                {
                    Directory.Delete(directorio, true);
                }
            }
        }

        [Fact]
        public void Cargar_ArchivoVacio_DebeLanzarInvalidDataException()
        {
            string directorio = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString()
            );

            string ruta = Path.Combine(
                directorio,
                "recorridos.json"
            );

            try
            {
                Directory.CreateDirectory(directorio);
                File.WriteAllText(ruta, "");

                AlmacenRecorridos almacen =
                    new AlmacenRecorridos(ruta);

                InvalidDataException excepcion =
                    Assert.Throws<InvalidDataException>(
                        () => almacen.Cargar()
                    );

                Assert.IsType<System.Text.Json.JsonException>(
                    excepcion.InnerException
                );
            }
            finally
            {
                if (Directory.Exists(directorio))
                {
                    Directory.Delete(directorio, true);
                }
            }
        }
    }
}
