using System;

namespace ConviTEC.Pedidos;

/// Estados del pedido. En el contrato HTTP viajan como texto en mayúsculas (ver <see cref="TextoEstado"/>).
/// RESERVANDO, CONFIRMANDO y CANCELANDO son transitorios: la web consulta de nuevo hasta que cambian.
public enum EstadoPedido
{
    Reservando,
    Confirmando,
    PendienteDespacho,
    EnReparto,
    Entregado,
    Cancelando,
    Cancelado,
    RequiereRevision
}

public static class TextoEstado
{
    public static string De(EstadoPedido estado) => estado switch
    {
        EstadoPedido.Reservando => "RESERVANDO",
        EstadoPedido.Confirmando => "CONFIRMANDO",
        EstadoPedido.PendienteDespacho => "PENDIENTE_DESPACHO",
        EstadoPedido.EnReparto => "EN_REPARTO",
        EstadoPedido.Entregado => "ENTREGADO",
        EstadoPedido.Cancelando => "CANCELANDO",
        EstadoPedido.Cancelado => "CANCELADO",
        _ => "REQUIERE_REVISION"
    };
}

/// Códigos del motivo con que un pedido se cancela o queda en revisión.
public static class CodigosMotivo
{
    public const string StockInsuficiente = "STOCK_INSUFICIENTE";
    public const string ReservaRechazada = "RESERVA_RECHAZADA";
    public const string InventarioNoDisponible = "INVENTARIO_NO_DISPONIBLE";
    public const string DestinoInalcanzable = "DESTINO_INALCANZABLE";
    public const string RutasNoDisponible = "RUTAS_NO_DISPONIBLE";
    public const string ConfirmacionParcial = "CONFIRMACION_PARCIAL";

    /// Una sede rechazó la confirmación o no respondió: el pedido se cancela y se revierte lo que otras sedes ya descontaron.
    public const string ConfirmacionFallida = "CONFIRMACION_FALLIDA";
    public const string LiberacionIncompleta = "LIBERACION_INCOMPLETA";
    public const string InterrumpidoAlReiniciar = "INTERRUMPIDO_AL_REINICIAR";
}

/// Línea que pide el dependiente: solo producto y cantidad. El nombre y el precio salen del catálogo global.
public sealed class LineaSolicitada
{
    public string ProductoId { get; set; } = string.Empty;
    public int Cantidad { get; set; }
}

/// Línea del pedido con el precio histórico vigente al crearlo.
public sealed class LineaPedido
{
    public string ProductoId { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public int Cantidad { get; set; }
    public long PrecioUnitarioCentimos { get; set; }
}

/// Lo que Pedidos sabe del stock de un pedido en una sede proveedora. Se guarda con el pedido, siempre ANTES de
/// llamar a la sede, para que un reinicio sepa dónde quedó la operación. Los valores avanzan en este orden; los
/// que terminan en «Enviada» significan «el comando salió y no se conoce el resultado».
public enum FaseSede
{
    /// Todavía no se le envió nada: no hay nada que deshacer.
    Pendiente,

    /// Se envió la reserva y no hay respuesta: pudo quedar hecha.
    ReservaEnviada,

    /// La sede respondió que reservó.
    Reservada,

    /// Se envió la confirmación y no hay respuesta: la sede pudo descontar el stock.
    ConfirmacionEnviada,

    /// La sede respondió que confirmó (el stock está descontado).
    Confirmada,

    /// El inventario de la sede quedó conciliado: la sede acusó que el pedido no tiene efecto en su stock
    /// (liberado o devuelto). Estado final de la cancelación.
    Conciliada
}

public sealed class ProgresoSede
{
    public string SedeId { get; set; } = string.Empty;
    public FaseSede Fase { get; set; }
}

/// Parte de una línea que abastece una sede proveedora (puede ser la propia). Una línea puede repartirse entre varias.
public sealed class AsignacionPedido
{
    public string SedeId { get; set; } = string.Empty;
    public string ProductoId { get; set; } = string.Empty;
    public int Cantidad { get; set; }
}

public sealed class Pedido
{
    public string PedidoId { get; set; } = string.Empty;

    /// Clave de repetición que envía la web: reintentar con la misma solicitud devuelve el mismo pedido.
    public string SolicitudId { get; set; } = string.Empty;

    /// Sede que recibe el pedido y la que registra la venta.
    public string SedeOrigenId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public DateTimeOffset FechaCreacion { get; set; }
    public EstadoPedido Estado { get; set; }
    public string MotivoCodigo { get; set; } = string.Empty;
    public string MensajeEstado { get; set; } = string.Empty;
    public LineaPedido[] Lineas { get; set; } = Array.Empty<LineaPedido>();
    public AsignacionPedido[] Asignaciones { get; set; } = Array.Empty<AsignacionPedido>();

    /// Progreso del stock en cada sede proveedora (una entrada por sede). Los archivos anteriores a este campo
    /// lo traen vacío y <see cref="ServicioPedidos"/> lo reconstruye al iniciar.
    public ProgresoSede[] Progreso { get; set; } = Array.Empty<ProgresoSede>();

    // Datos de la entrega, que llena Rutas al confirmarla.
    public string RecorridoId { get; set; } = string.Empty;
    public DateTimeOffset? EntregadoEn { get; set; }
    public int MinutosTraslado { get; set; }

    /// La venta se envía a Ventas después de persistir ENTREGADO. Mientras sea false se reintenta.
    public bool VentaEnviada { get; set; }

    /// Si Ventas rechazó definitivamente la entrega (datos inválidos o clave reutilizada), el motivo; no se reintenta.
    public string VentaRechazo { get; set; } = string.Empty;

    public long CalcularTotalCentimos()
    {
        long total = 0;
        for (int i = 0; i < Lineas.Length; i++)
        {
            total += (long)Lineas[i].Cantidad * Lineas[i].PrecioUnitarioCentimos;
        }
        return total;
    }
}

/// Lo que Rutas informa al confirmar la entrega de un pedido.
public sealed class EntregaRecibida
{
    public string PedidoId { get; set; } = string.Empty;
    public string RecorridoId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
    public DateTimeOffset EntregadoEn { get; set; }
    public int MinutosTraslado { get; set; }
}

/// Pedido pendiente de despacho que Rutas toma para un recorrido.
public sealed class CargaPedido
{
    public string PedidoId { get; set; } = string.Empty;
    public string DestinoId { get; set; } = string.Empty;
}

/// Oferta de una sede para un producto del catálogo global.
public sealed class OfertaCatalogo
{
    public string SedeId { get; set; } = string.Empty;
    public int Disponible { get; set; }
}

/// Producto del catálogo global con el precio vigente y las ofertas de cada sede.
public sealed class ProductoCatalogo
{
    public string ProductoId { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public long PrecioUnitarioCentimos { get; set; }
    public OfertaCatalogo[] Ofertas { get; set; } = Array.Empty<OfertaCatalogo>();
}
