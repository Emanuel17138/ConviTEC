using System;
using ConviTEC.Rutas.Integracion;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Api.Servicios
{
    public class PuertoPedidosNoDisponible : IPuertoPedidos
    {
        public Carga[] TomarPendientes(
            string recorridoId,
            DateTimeOffset corteEn)
        {
            throw new ExcepcionPedidos(
                "PEDIDOS_NO_DISPONIBLE",
                "La integración con el módulo de Pedidos todavía no está disponible."
            );
        }

        public ResultadoEntrega RegistrarEntrega(Entrega entrega)
        {
            throw new ExcepcionPedidos(
                "PEDIDOS_NO_DISPONIBLE",
                "La integración con el módulo de Pedidos todavía no está disponible."
            );
        }
    }
}
