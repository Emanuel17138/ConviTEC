using System;
using ConviTEC.Rutas.Modelos;

namespace ConviTEC.Rutas.Integracion
{
    public interface IPuertoPedidos
    {
        Carga[] TomarPendientes(
            string recorridoId,
            DateTimeOffset corteEn
        );

        ResultadoEntrega RegistrarEntrega(
            Entrega entrega
        );
    }
}