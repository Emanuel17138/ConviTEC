namespace ConviTEC.Rutas.Modelos
{
    public class MotivoRecorrido
    {
        public string Codigo { get; set; }
        public string Mensaje { get; set; }

        public MotivoRecorrido(string codigo, string mensaje)
        {
            Codigo = codigo;
            Mensaje = mensaje;
        }
    }
}