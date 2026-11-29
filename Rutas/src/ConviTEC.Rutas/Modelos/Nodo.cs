
namespace ConviTEC.Rutas.Modelos
{
    public class Nodo
    {
        public string NodoId { get; set; }

        public string Nombre { get; set; }

        public Nodo(string nodoId, string nombre)
        {
            NodoId = nodoId;
            Nombre = nombre;
        }
    }
}
