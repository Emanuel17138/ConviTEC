using System;

namespace ConviTEC.Rutas.Modelos
{
    public class Recorrido
    {
        public string RecorridoId { get; set; }
        public string SedeId { get; set; }
        public DateTimeOffset CorteEn { get; set; }
        public string OrigenId { get; set; }
        public string UbicacionActualId { get; set; }
        public string Estado { get; set; }
        public MotivoRecorrido? Motivo { get; set; }
        public Parada[] Paradas { get; set; }
        public int? MinutosTotales { get; set; }

        public Recorrido(
            string recorridoId,
            string sedeId,
            DateTimeOffset corteEn,
            string origenId,
            string ubicacionActualId,
            string estado,
            MotivoRecorrido? motivo,
            Parada[] paradas,
            int? minutosTotales)
        {
            RecorridoId = recorridoId;
            SedeId = sedeId;
            CorteEn = corteEn;
            OrigenId = origenId;
            UbicacionActualId = ubicacionActualId;
            Estado = estado;
            Motivo = motivo;
            Paradas = paradas;
            MinutosTotales = minutosTotales;
        }
    }
}