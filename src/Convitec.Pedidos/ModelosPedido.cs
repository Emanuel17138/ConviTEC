using System;

namespace ConviTEC.Pedidos;

public enum EstadoPedido
{
    EnProceso,
    PendienteEntrega,
    Cancelado,
    Entregado,
    RequiereRevision
}

public sealed class LineaPedido
{
    public string ProductoId { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public long PrecioUnitarioCentimos { get; set; }
    // Sede que confirmó disponibilidad en el catálogo global.
    public string ProveedoraSedeId { get; set; } = string.Empty;
}

public sealed class Pedido
{
    public string PedidoId { get; set; } = string.Empty;
    public string SedeOrigenId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
    public EstadoPedido Estado { get; set; }
    public LineaPedido[] Lineas { get; set; } = Array.Empty<LineaPedido>();
    public string MensajeEstado { get; set; } = string.Empty;

    public long CalcularTotalCentimos()
    {
        long total = 0;
        for (int i = 0; i < Lineas.Length; i++)
            total += (long)Lineas[i].Cantidad * Lineas[i].PrecioUnitarioCentimos;
        return total;
    }
}
