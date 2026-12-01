namespace ConviTEC.Rutas.Api.Modelos
{
    public class DestinoRespuesta
    {
        public string NodoId { get; set; }
        public string Nombre { get; set; }

        public DestinoRespuesta(string nodoId, string nombre)
        {
            NodoId = nodoId;
            Nombre = nombre;
        }
    }
}