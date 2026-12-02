using System;
using ConviTEC.Rutas.Grafo;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Api.Servicios
{
    // Responde si hay camino entre un origen y un destino. El origen puede ser el identificador de una sede
    // (se usa su nodo) o directamente un nodo del grafo. La búsqueda es la misma del grafo (Dijkstra): no basta
    // con que el destino exista en la lista de destinos.
    public class ServicioValidacionRutasApi
    {
        private readonly GrafoRutas grafo;
        private readonly Sede[] sedes;

        public ServicioValidacionRutasApi(GrafoRutas grafo, Sede[] sedes)
        {
            this.grafo = grafo ?? throw new ArgumentNullException(nameof(grafo));
            this.sedes = sedes ?? throw new ArgumentNullException(nameof(sedes));
        }

        public bool EsAlcanzable(string origen, string destino)
        {
            string nodoOrigen = origen;

            for (int i = 0; i < sedes.Length; i++)
            {
                if (string.Equals(sedes[i].SedeId, origen, StringComparison.Ordinal))
                {
                    nodoOrigen = sedes[i].NodoId;
                    break;
                }
            }

            string[] camino = grafo.BuscarCamino(nodoOrigen, destino, out int _);

            return camino.Length > 0;
        }
    }
}
