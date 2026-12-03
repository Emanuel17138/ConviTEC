using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;

namespace ConviTEC.Pedidos;

public enum TipoError
{
    DatosInvalidos,
    Conflicto,
    NoEncontrado,
    DependenciaNoDisponible
}

/// Error de negocio o de integración con un código estable. La API lo traduce a 400, 409, 404 o 503.
public sealed class ErrorPedidos : Exception
{
    public TipoError Tipo { get; }
    public string Codigo { get; }

    public ErrorPedidos(TipoError tipo, string codigo, string mensaje) : base(mensaje)
    {
        Tipo = tipo;
        Codigo = codigo;
    }
}

/// Puerto hacia el stock de las sedes proveedoras. Lo implementan RabbitMQ y el transporte HTTP de Inventario.
public interface IClienteStockPedidos
{
    Task<ResultadoStock> ReservarAsync(string pedidoId, string proveedora, LineaReserva[] lineas, CancellationToken ct = default);
    Task<ResultadoStock> ConfirmarAsync(string pedidoId, string proveedora, CancellationToken ct = default);
    Task<ResultadoStock> LiberarAsync(string pedidoId, string proveedora, CancellationToken ct = default);

    /// Compensación idempotente (<c>stock.revertir</c>): deja el pedido sin efecto en la sede, esté reservado,
    /// confirmado o sin rastro. Es lo que usa la cancelación, porque a diferencia de liberar también devuelve
    /// una confirmación que ya descontó el stock.
    Task<ResultadoStock> RevertirAsync(string pedidoId, string proveedora, CancellationToken ct = default);
}

/// Puerto hacia el catálogo global de la sede (Inventario). Lanza <see cref="ErrorPedidos"/> si no está disponible.
public interface IConsultaCatalogoPedidos
{
    Task<ProductoCatalogo[]> ConsultarAsync(CancellationToken ct = default);
}

public enum ResultadoEnvioVenta
{
    Enviada,

    /// Ventas respondió con un rechazo definitivo (datos inválidos o clave reutilizada): no se reintenta.
    Rechazada,

    /// Ventas no respondió o falló: se reintenta con el mismo evento.
    Reintentar
}

/// Puerto hacia Ventas: entrega el evento de un pedido entregado. Debe ser idempotente por pedidoId (lo es).
public interface IPuertoVentasPedidos
{
    Task<(ResultadoEnvioVenta Resultado, string Mensaje)> EnviarAsync(Pedido pedido, CancellationToken ct = default);
}
