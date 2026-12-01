using System;

namespace ConviTEC.Rutas.Modelos
{
    public class Parada
    {
        public string DestinoId { get; set; }
        public string[] Camino { get; set; }
        public string[] PedidoIds { get; set; }
        public int MinutosTramo { get; set; }
        public int MinutosAcumulados { get; set; }
        public DateTimeOffset LlegadaEn { get; set; }

        public Parada(
            string destinoId,
            string[] camino,
            string[] pedidoIds,
            int minutosTramo,
            int minutosAcumulados,
            DateTimeOffset llegadaEn)
        {
            DestinoId = destinoId;
            Camino = camino;
            PedidoIds = pedidoIds;
            MinutosTramo = minutosTramo;
            MinutosAcumulados = minutosAcumulados;
            LlegadaEn = llegadaEn;
        }
    }
}