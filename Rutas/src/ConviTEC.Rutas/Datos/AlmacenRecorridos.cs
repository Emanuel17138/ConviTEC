using System;
using System.IO;
using System.Text.Json;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Datos
{
    public class AlmacenRecorridos
    {
        private readonly string rutaArchivo;

        private readonly JsonSerializerOptions opciones;

        public AlmacenRecorridos(string rutaArchivo)
        {
            if (string.IsNullOrWhiteSpace(rutaArchivo))
            {
                throw new ArgumentException(
                    "La ruta del archivo no puede estar vacía."
                );
            }

            this.rutaArchivo = rutaArchivo;

            opciones = new JsonSerializerOptions
            {
                WriteIndented = true
            };
        }

        public void Guardar(EstadoPersistenciaRecorridos estado)
        {
            if (estado == null)
            {
                throw new ArgumentNullException(nameof(estado));
            }

            string? directorio = Path.GetDirectoryName(rutaArchivo);

            if (!string.IsNullOrWhiteSpace(directorio))
            {
                Directory.CreateDirectory(directorio);
            }

            string json = JsonSerializer.Serialize(estado, opciones);

            string rutaTemporal = rutaArchivo + ".tmp";

            File.WriteAllText(rutaTemporal, json);

            File.Move(rutaTemporal, rutaArchivo, true);
        }

        public EstadoPersistenciaRecorridos Cargar()
        {
            if (!File.Exists(rutaArchivo))
            {
                return new EstadoPersistenciaRecorridos();
            }

            string json = File.ReadAllText(rutaArchivo);

            EstadoPersistenciaRecorridos? estado;

            try
            {
                estado =
                    JsonSerializer.Deserialize<EstadoPersistenciaRecorridos>(
                        json,
                        opciones
                    );
            }
            catch (JsonException excepcion)
            {
                throw new InvalidDataException(
                    "El archivo de recorridos contiene un JSON inválido.",
                    excepcion
                );
            }

            if (estado == null)
            {
                throw new InvalidDataException(
                    "El archivo de recorridos no contiene un estado válido."
                );
            }

            return estado;
        }
    }
}