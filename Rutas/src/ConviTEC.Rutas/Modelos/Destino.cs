
namespace ConviTEC.Rutas.Modelos
{
    public class Destino
    {
        public string DestinoId { get; set; }

        public string NodoId { get; set; }

        public Destino(string destinoId, string nodoId)
        {
            DestinoId = destinoId;
            NodoId = nodoId;
        }
    }
}
