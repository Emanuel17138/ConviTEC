using System;

namespace ConviTEC.Rutas.Modelos
{
    public class Entrega
    {
        public string PedidoId { get; set; }
        public string RecorridoId { get; set; }
        public string DestinoId { get; set; }
        public DateTimeOffset EntregadoEn { get; set; }
        public int MinutosTraslado { get; set; }

        public Entrega(
            string pedidoId,
            string recorridoId,
            string destinoId,
            DateTimeOffset entregadoEn,
            int minutosTraslado)
        {
            PedidoId = pedidoId;
            RecorridoId = recorridoId;
            DestinoId = destinoId;
            EntregadoEn = entregadoEn;
            MinutosTraslado = minutosTraslado;
        }
    }
}