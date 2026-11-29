
namespace ConviTEC.Rutas.Modelos
{
    public class Conexion
    {
        public string ConexionId { get; set; }
        public string NodoOrigenId { get; set; }
        public string NodoDestinoId { get; set; }
        public int Minutos { get; set; }

        public Conexion(
            string conexionId,
            string nodoOrigenId,
            string nodoDestinoId,
            int minutos)
        {
            ConexionId = conexionId;
            NodoOrigenId = nodoOrigenId;
            NodoDestinoId = nodoDestinoId;
            Minutos = minutos;
        }
    }
}
