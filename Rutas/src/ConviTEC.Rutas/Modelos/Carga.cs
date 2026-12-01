namespace ConviTEC.Rutas.Modelos
{
    public class Carga
    {
        public string PedidoId { get; set; }
        public string DestinoId { get; set; }

        public Carga(string pedidoId, string destinoId)
        {
            PedidoId = pedidoId;
            DestinoId = destinoId;
        }
    }
}