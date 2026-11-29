
using System;
using System.IO;
using System.Text.Json;

namespace ConviTEC.Rutas.Datos
{
    public class CargadorRutas
    {
        public static DatosRutas Cargar(string rutaArchivo)
        {
            if (!File.Exists(rutaArchivo))
            {
                throw new FileNotFoundException(
                    "No se encontró el archivo de rutas.",
                    rutaArchivo
                );
            }

            string contenido = File.ReadAllText(rutaArchivo);

            JsonSerializerOptions opciones = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            DatosRutas? datos = JsonSerializer.Deserialize<DatosRutas>(
                contenido,
                opciones
            );

            if (datos == null)
            {
                throw new InvalidOperationException(
                    "No se pudieron cargar los datos de rutas."
                );
            }

            ValidadorRutas.Validar(datos);

            return datos;
        }
    }
}
