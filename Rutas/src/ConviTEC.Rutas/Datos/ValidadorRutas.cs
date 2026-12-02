
using System;
using System.IO;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Datos
{
    public class ValidadorRutas
    {
        public static void Validar(DatosRutas datos)
        {
            if (datos == null)
            {
                throw new InvalidDataException(
                    "Los datos de rutas no pueden ser nulos."
                );
            }

            if (datos.Nodos == null ||
                datos.Conexiones == null ||
                datos.Sedes == null)
            {
                throw new InvalidDataException(
                    "Falta una sección del archivo JSON."
                );
            }

            // Validar nodos
            for (int i = 0; i < datos.Nodos.Length; i++)
            {
                Nodo nodo = datos.Nodos[i];

                if (nodo == null ||
                    string.IsNullOrWhiteSpace(nodo.NodoId) ||
                    string.IsNullOrWhiteSpace(nodo.Nombre))
                {
                    throw new InvalidDataException(
                        "Existe un nodo con información incompleta."
                    );
                }

                for (int j = i + 1; j < datos.Nodos.Length; j++)
                {
                    if (datos.Nodos[j] != null &&
                        nodo.NodoId == datos.Nodos[j].NodoId)
                    {
                        throw new InvalidDataException(
                            "Existen identificadores de nodo repetidos: "
                            + nodo.NodoId
                        );
                    }
                }
            }

            // Validar conexiones
            for (int i = 0; i < datos.Conexiones.Length; i++)
            {
                Conexion conexion = datos.Conexiones[i];

                if (conexion == null ||
                    string.IsNullOrWhiteSpace(conexion.ConexionId) ||
                    string.IsNullOrWhiteSpace(conexion.NodoOrigenId) ||
                    string.IsNullOrWhiteSpace(conexion.NodoDestinoId))
                {
                    throw new InvalidDataException(
                        "Existe una conexión con información incompleta."
                    );
                }

                if (conexion.Minutos <= 0)
                {
                    throw new InvalidDataException(
                        "Los minutos de una conexión deben ser positivos."
                    );
                }

                if (!ExisteNodo(datos.Nodos, conexion.NodoOrigenId) ||
                    !ExisteNodo(datos.Nodos, conexion.NodoDestinoId))
                {
                    throw new InvalidDataException(
                        "Una conexión hace referencia a un nodo inexistente."
                    );
                }

                for (int j = i + 1; j < datos.Conexiones.Length; j++)
                {
                    if (datos.Conexiones[j] != null &&
                        conexion.ConexionId == datos.Conexiones[j].ConexionId)
                    {
                        throw new InvalidDataException(
                            "Existen identificadores de conexión repetidos: "
                            + conexion.ConexionId
                        );
                    }
                }
            }

            // Validar sedes
            for (int i = 0; i < datos.Sedes.Length; i++)
            {
                Sede sede = datos.Sedes[i];

                if (sede == null ||
                    string.IsNullOrWhiteSpace(sede.SedeId) ||
                    string.IsNullOrWhiteSpace(sede.Nombre) ||
                    string.IsNullOrWhiteSpace(sede.Ubicacion) ||
                    string.IsNullOrWhiteSpace(sede.NodoId))
                {
                    throw new InvalidDataException(
                        "Existe una sede con información incompleta."
                    );
                }

                if (!ExisteNodo(datos.Nodos, sede.NodoId))
                {
                    throw new InvalidDataException(
                        "Una sede está asociada a un nodo inexistente."
                    );
                }

                for (int j = i + 1; j < datos.Sedes.Length; j++)
                {
                    if (datos.Sedes[j] != null &&
                        sede.SedeId == datos.Sedes[j].SedeId)
                    {
                        throw new InvalidDataException(
                            "Existen identificadores de sede repetidos: "
                            + sede.SedeId
                        );
                    }
                }
            }
        }

        private static bool ExisteNodo(Nodo[] nodos, string nodoId)
        {
            for (int i = 0; i < nodos.Length; i++)
            {
                if (nodos[i] != null && nodos[i].NodoId == nodoId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
