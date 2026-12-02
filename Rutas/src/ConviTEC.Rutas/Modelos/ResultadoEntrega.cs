namespace ConviTEC.Rutas.Modelos
{
    public class ResultadoEntrega
    {
        public string PedidoId { get; set; }
        public string Estado { get; set; }

        public ResultadoEntrega(string pedidoId, string estado)
        {
            PedidoId = pedidoId;
            Estado = estado;
        }
    }
}