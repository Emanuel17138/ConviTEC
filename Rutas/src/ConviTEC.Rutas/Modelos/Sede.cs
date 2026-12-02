
namespace ConviTEC.Rutas.Modelos
{
    public class Sede
    {
        public string SedeId { get; set; }

        public string Nombre { get; set; }

        public string Ubicacion { get; set; }

        public string NodoId { get; set; }

        public Sede(string sedeId, string nombre, string ubicacion, string nodoId)
        {
            SedeId = sedeId;
            Nombre = nombre;
            Ubicacion = ubicacion;
            NodoId = nodoId;
        }
    }
}
