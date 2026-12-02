using ConviTEC.Rutas.Api.Modelos;
using ConviTEC.Rutas.Grafo;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Api.Servicios
{
    public class ServicioDestinosApi
    {
        private readonly GrafoRutas grafo;

        public ServicioDestinosApi(GrafoRutas grafo)
        {
            this.grafo = grafo;
        }

        public DestinoRespuesta[] ObtenerDestinos()
        {
            Nodo[] nodos = grafo.ObtenerNodos();

            DestinoRespuesta[] destinos =
                new DestinoRespuesta[nodos.Length];

            for (int i = 0; i < nodos.Length; i++)
            {
                destinos[i] = new DestinoRespuesta(
                    nodos[i].NodoId,
                    nodos[i].Nombre
                );
            }

            return destinos;
        }
    }
}