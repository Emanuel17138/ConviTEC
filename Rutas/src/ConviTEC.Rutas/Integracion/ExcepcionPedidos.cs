using System;

namespace ConviTEC.Rutas.Integracion
{
    public class ExcepcionPedidos : Exception
    {
        public string Codigo { get; }

        public ExcepcionPedidos(string codigo, string mensaje)
            : base(mensaje)
        {
            Codigo = codigo;
        }
    }
}