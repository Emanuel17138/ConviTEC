using System;

namespace ConviTEC.Ventas;

public sealed record LineaVenta(string ProductoId, string Nombre, int Cantidad, long PrecioUnitarioCentimos);
public sealed record VentaEntregada(Guid PedidoId, string SedeId, Guid RecorridoId, string DestinoId,
    DateTimeOffset EntregadoEn, int MinutosTraslado, LineaVenta[] Lineas, long TotalCentimos);
public sealed record AcuseVenta(Guid PedidoId);
public interface IPuertoVentas
{
    AcuseVenta RegistrarVenta(VentaEntregada venta);
}

public sealed class ErrorVenta(string codigo, string mensaje) : Exception(mensaje)
{
    public string Codigo { get; } = codigo;
}

internal static class Validacion
{
    internal static VentaEntregada Copiar(VentaEntregada venta) =>
        venta with { Lineas = (LineaVenta[])venta.Lineas.Clone() };

    internal static void Comprobar(VentaEntregada venta, string sede)
    {
        if (venta is null || venta.SedeId != sede || venta.PedidoId == Guid.Empty ||
            venta.RecorridoId == Guid.Empty || string.IsNullOrWhiteSpace(venta.DestinoId) ||
            venta.EntregadoEn == default || venta.MinutosTraslado < 0 || venta.Lineas is not { Length: > 0 })
            throw Invalida("Revise sede, identificadores, fecha, traslado y líneas.");

        decimal suma = 0;
        for (int i = 0; i < venta.Lineas.Length; i++)
        {
            var linea = venta.Lineas[i];
            if (linea is null || string.IsNullOrWhiteSpace(linea.ProductoId) ||
                string.IsNullOrWhiteSpace(linea.Nombre) || linea.Cantidad <= 0 || linea.PrecioUnitarioCentimos < 0)
                throw Invalida("Cada línea requiere producto, nombre, cantidad positiva y precio válido.");
            for (int j = 0; j < i; j++)
                if (venta.Lineas[j].ProductoId == linea.ProductoId)
                    throw Invalida("El producto aparece más de una vez.");
            suma += (decimal)linea.Cantidad * linea.PrecioUnitarioCentimos;
            if (suma > long.MaxValue) throw Invalida("El importe excede el máximo admitido.");
        }
        if (suma != venta.TotalCentimos) throw Invalida("El total difiere de las líneas históricas.");
    }

    internal static bool Iguales(VentaEntregada a, VentaEntregada b)
    {
        if (a with { Lineas = b.Lineas } != b || !a.EntregadoEn.EqualsExact(b.EntregadoEn) ||
            a.Lineas.Length != b.Lineas.Length) return false;
        for (int i = 0; i < a.Lineas.Length; i++)
            if (a.Lineas[i] != b.Lineas[i]) return false;
        return true;
    }

    private static ErrorVenta Invalida(string mensaje) => new("DATOS_INVALIDOS", mensaje);
}
