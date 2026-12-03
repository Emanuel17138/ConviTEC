using System;

namespace ConviTEC.Pedidos.Api;

/// Cuerpo de error común de la convención v1: {codigo, mensaje}.
public sealed record ErrorRespuesta(string Codigo, string Mensaje);

public sealed record MotivoRespuesta(string Codigo, string Mensaje);

public sealed record LineaRespuesta(string ProductoId, string Nombre, int Cantidad, long PrecioUnitarioCentimos);

public sealed record AsignacionRespuesta(string SedeId, string ProductoId, int Cantidad);

public sealed record ConciliacionRespuesta(string SedeId, string Fase);

/// Pedido tal como lo lee la web: sedeId, estado en texto, motivo, creadoEn, total, líneas con precios históricos y
/// las sedes que abastecen cada producto.
public sealed record PedidoRespuesta(
    string PedidoId,
    string SolicitudId,
    string SedeId,
    string Estado,
    MotivoRespuesta? Motivo,
    string DestinoId,
    DateTimeOffset CreadoEn,
    long TotalCentimos,
    LineaRespuesta[] Lineas,
    AsignacionRespuesta[] Asignaciones,
    ConciliacionRespuesta[] Conciliacion,
    string? RecorridoId,
    DateTimeOffset? EntregadoEn,
    int? MinutosTraslado,
    bool VentaEnviada)
{
    public static PedidoRespuesta Desde(Pedido p)
    {
        LineaRespuesta[] lineas = new LineaRespuesta[p.Lineas.Length];
        for (int i = 0; i < lineas.Length; i++)
        {
            lineas[i] = new LineaRespuesta(p.Lineas[i].ProductoId, p.Lineas[i].Nombre, p.Lineas[i].Cantidad, p.Lineas[i].PrecioUnitarioCentimos);
        }
        AsignacionRespuesta[] asignaciones = new AsignacionRespuesta[p.Asignaciones.Length];
        for (int i = 0; i < asignaciones.Length; i++)
        {
            asignaciones[i] = new AsignacionRespuesta(p.Asignaciones[i].SedeId, p.Asignaciones[i].ProductoId, p.Asignaciones[i].Cantidad);
        }
        ConciliacionRespuesta[] conciliacion = new ConciliacionRespuesta[p.Progreso.Length];
        for (int i = 0; i < conciliacion.Length; i++)
        {
            conciliacion[i] = new ConciliacionRespuesta(p.Progreso[i].SedeId, p.Progreso[i].Fase.ToString());
        }
        bool entregado = p.Estado == EstadoPedido.Entregado;
        return new PedidoRespuesta(
            p.PedidoId, p.SolicitudId, p.SedeOrigenId, TextoEstado.De(p.Estado),
            p.MotivoCodigo.Length == 0 && p.Estado != EstadoPedido.Cancelado && p.Estado != EstadoPedido.RequiereRevision
                ? null : new MotivoRespuesta(p.MotivoCodigo, p.MensajeEstado),
            p.DestinoId, p.FechaCreacion, p.CalcularTotalCentimos(), lineas, asignaciones, conciliacion,
            p.RecorridoId.Length == 0 ? null : p.RecorridoId, p.EntregadoEn, entregado ? p.MinutosTraslado : null, p.VentaEnviada);
    }
}

public sealed record LineaSolicitudDto(string? ProductoId, int Cantidad);

public sealed record SolicitudPedidoDto(string? SolicitudId, string? DestinoId, LineaSolicitudDto[]? Lineas);

public sealed record SolicitudCargasDto(DateTimeOffset? CorteEn);

public sealed record EntregaDto(string? PedidoId, string? RecorridoId, string? DestinoId, DateTimeOffset? EntregadoEn, int? MinutosTraslado);
