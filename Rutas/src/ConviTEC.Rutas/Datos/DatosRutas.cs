
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Datos
{
    public class DatosRutas
    {
        public Nodo[] Nodos { get; set; }
        public Conexion[] Conexiones { get; set; }
        public Sede[] Sedes { get; set; }

        public DatosRutas()
        {
            Nodos = new Nodo[0];
            Conexiones = new Conexion[0];
            Sedes = new Sede[0];
        }
    }
}
