
using System;
using System.IO;
using ConviTEC.Rutas.Datos;
using Xunit;

namespace ConviTEC.Rutas.Tests
{
    public class CargadorRutasTests
    {
        [Fact]
        public void Cargar_DebeLeerCorrectamenteLosDatos()
        {
            string ruta = Path.Combine(
                AppContext.BaseDirectory,
                "Datos",
                "rutas.json"
            );

            DatosRutas datos = CargadorRutas.Cargar(ruta);

            Assert.Equal(13, datos.Nodos.Length);
            Assert.Equal(15, datos.Conexiones.Length);
            Assert.Equal(4, datos.Sedes.Length);
        }
    }
}
