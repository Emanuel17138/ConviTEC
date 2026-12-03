namespace ConviTEC.Inventario.Dominio;

/// Valores del campo <c>tipo</c> del sobre v1 para los comandos de stock y su respuesta.
public static class TiposComandoStock
{
    public const string Reservar = "stock.reservar";
    public const string Confirmar = "stock.confirmar";
    public const string Liberar = "stock.liberar";

    /// Compensación idempotente de todo lo que un pedido haya hecho en la proveedora: libera una reserva, devuelve
    /// una confirmación ya descontada o bloquea una reserva tardía. Lleva el lote a un estado final.
    public const string Revertir = "stock.revertir";
    public const string Resultado = "stock.resultado";
}
