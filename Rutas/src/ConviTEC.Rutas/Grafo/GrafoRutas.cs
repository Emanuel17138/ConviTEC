using System;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Datos;

namespace ConviTEC.Rutas.Grafo
{
    public class GrafoRutas
    {
        private const int INFINITO = int.MaxValue;

        private Nodo[] nodos;
        private int[,] matriz = new int[0, 0];

        
        public GrafoRutas(DatosRutas datos)
        {
            nodos = new Nodo[datos.Nodos.Length];

            // Copiar los nodos para no modificar los datos originales
            for (int i = 0; i < datos.Nodos.Length; i++)
            {
                nodos[i] = datos.Nodos[i];
            }

            // Ordenar los nodos por identificador
            OrdenarNodos(nodos);

            // Construir la matriz de adyacencia
            ConstruirMatriz(datos.Conexiones);
        }


        private void OrdenarNodos(Nodo[] arreglo)
        {
            for (int i = 0; i < arreglo.Length - 1; i++)
            {
                int indiceMenor = i;

                for (int j = i + 1; j < arreglo.Length; j++)
                {
                    int comparacion = string.Compare(
                        arreglo[j].NodoId,
                        arreglo[indiceMenor].NodoId,
                        StringComparison.Ordinal
                    );

                    if (comparacion < 0)
                    {
                        indiceMenor = j;
                    }
                }

                if (indiceMenor != i)
                {
                    Nodo temporal = arreglo[i];
                    arreglo[i] = arreglo[indiceMenor];
                    arreglo[indiceMenor] = temporal;
                }
            }
        }

        private void ConstruirMatriz(Conexion[] conexiones)
        {
            int cantidad = nodos.Length;

            matriz = new int[cantidad, cantidad];

            // Inicializar la matriz
            for (int i = 0; i < cantidad; i++)
            {
                for (int j = 0; j < cantidad; j++)
                {
                    if (i == j)
                    {
                        matriz[i, j] = 0;
                    }
                    else
                    {
                        matriz[i, j] = INFINITO;
                    }
                }
            }

            // Agregar las conexiones
            for (int i = 0; i < conexiones.Length; i++)
            {
                Conexion conexion = conexiones[i];

                int origen = ObtenerIndiceNodo(conexion.NodoOrigenId);
                int destino = ObtenerIndiceNodo(conexion.NodoDestinoId);

                matriz[origen, destino] = conexion.Minutos;
                matriz[destino, origen] = conexion.Minutos;
            }
        }

        private int ObtenerIndiceNodo(string nodoId)
        {
            for (int i = 0; i < nodos.Length; i++)
            {
                if (nodos[i].NodoId == nodoId)
                {
                    return i;
                }
            }

            return -1;
        }

        public Nodo[] ObtenerNodos()
        {
            Nodo[] copia = new Nodo[nodos.Length];

            for (int i = 0; i < nodos.Length; i++)
            {
                copia[i] = nodos[i];
            }

            return copia;
        }

        public int ObtenerMinutos(string origenId, string destinoId)
        {
            int origen = ObtenerIndiceNodo(origenId);
            int destino = ObtenerIndiceNodo(destinoId);

            if (origen == -1 || destino == -1)
            {
                return INFINITO;
            }

            return matriz[origen, destino];
        }

        public bool ExisteConexion(string origenId, string destinoId)
        {
            int minutos = ObtenerMinutos(origenId, destinoId);

            return minutos != INFINITO;
        }

        private void InicializarDijkstra(
            int origen,
            out int[] distancias,
            out bool[] visitados,
            out int[] anteriores)
        {
            int cantidad = nodos.Length;

            distancias = new int[cantidad];
            visitados = new bool[cantidad];
            anteriores = new int[cantidad];

            for (int i = 0; i < cantidad; i++)
            {
                distancias[i] = INFINITO;
                visitados[i] = false;
                anteriores[i] = -1;
            }

            // La distancia desde el origen hasta sí mismo es cero.
            distancias[origen] = 0;
        }
        
        private int ObtenerSiguienteNodo(
            int[] distancias,
            bool[] visitados)
        {
            int indiceMenor = -1;

            for (int i = 0; i < nodos.Length; i++)
            {
                if (visitados[i] || distancias[i] == INFINITO)
                {
                    continue;
                }

                if (indiceMenor == -1 ||
                    distancias[i] < distancias[indiceMenor])
                {
                    indiceMenor = i;
                }
                else if (distancias[i] == distancias[indiceMenor])
                {
                    int comparacion = string.Compare(
                        nodos[i].NodoId,
                        nodos[indiceMenor].NodoId,
                        StringComparison.Ordinal
                    );

                    if (comparacion < 0)
                    {
                        indiceMenor = i;
                    }
                }
            }

            return indiceMenor;
        }

        private void ActualizarDistancias(
            int nodoActual,
            int[] distancias,
            bool[] visitados,
            int[] anteriores)
        {
            for (int vecino = 0; vecino < nodos.Length; vecino++)
            {
                // Ignorar nodos ya visitados.
                if (visitados[vecino])
                {
                    continue;
                }

                int minutosConexion = matriz[nodoActual, vecino];

                // Ignorar posiciones sin conexión directa.
                if (minutosConexion == INFINITO)
                {
                    continue;
                }

                // Evitar desbordamientos de enteros.
                if (distancias[nodoActual] > INFINITO - minutosConexion)
                {
                    continue;
                }

                // Calcular el tiempo acumulado.
                int nuevaDistancia =
                    distancias[nodoActual] + minutosConexion;

                // Actualizar solamente si encontramos un camino menor.
                if (nuevaDistancia < distancias[vecino])
                {
                    distancias[vecino] = nuevaDistancia;
                    anteriores[vecino] = nodoActual;
                }
            }
        }

        private void EjecutarDijkstra(
            int origen,
            out int[] distancias,
            out int[] anteriores)
        {
            bool[] visitados;

            // Preparar los arreglos.
            InicializarDijkstra(
                origen,
                out distancias,
                out visitados,
                out anteriores
            );

            // Procesar los nodos alcanzables.
            while (true)
            {
                int nodoActual = ObtenerSiguienteNodo(
                    distancias,
                    visitados
                );

                // No quedan nodos alcanzables por procesar.
                if (nodoActual == -1)
                {
                    break;
                }

                // Marcar el nodo como visitado.
                visitados[nodoActual] = true;

                // Actualizar las distancias de sus vecinos.
                ActualizarDistancias(
                    nodoActual,
                    distancias,
                    visitados,
                    anteriores
                );
            }
        }

        private int[] ReconstruirCamino(
            int origen,
            int destino,
            int[] anteriores)
        {
            int[] caminoTemporal = new int[nodos.Length];
            int cantidad = 0;

            int actual = destino;

            // Recorrer desde el destino hasta el origen.
            while (actual != -1)
            {
                caminoTemporal[cantidad] = actual;
                cantidad++;

                if (actual == origen)
                {
                    break;
                }

                actual = anteriores[actual];
            }

            // Comprobar que realmente llegamos al origen.
            if (cantidad == 0 ||
                caminoTemporal[cantidad - 1] != origen)
            {
                return new int[0];
            }

            // Crear el camino definitivo en orden correcto.
            int[] camino = new int[cantidad];

            for (int i = 0; i < cantidad; i++)
            {
                camino[i] = caminoTemporal[cantidad - 1 - i];
            }

            return camino;
        }

        public string[] BuscarCamino(
            string origenId,
            string destinoId,
            out int minutosTotales)
        {
            minutosTotales = INFINITO;

            // Buscar los índices de los nodos.
            int origen = ObtenerIndiceNodo(origenId);
            int destino = ObtenerIndiceNodo(destinoId);

            // Comprobar que ambos nodos existan.
            if (origen == -1 || destino == -1)
            {
                return new string[0];
            }

            // Ejecutar Dijkstra desde el origen.
            EjecutarDijkstra(
                origen,
                out int[] distancias,
                out int[] anteriores
            );

            // Comprobar si el destino es alcanzable.
            if (distancias[destino] == INFINITO)
            {
                return new string[0];
            }

            // Reconstruir el camino.
            int[] indicesCamino = ReconstruirCamino(
                origen,
                destino,
                anteriores
            );

            // Convertir los índices en identificadores.
            string[] camino = new string[indicesCamino.Length];

            for (int i = 0; i < indicesCamino.Length; i++)
            {
                camino[i] = nodos[indicesCamino[i]].NodoId;
            }

            minutosTotales = distancias[destino];

            return camino;
        }

    }
}
