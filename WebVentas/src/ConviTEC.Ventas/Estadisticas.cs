using System;

namespace ConviTEC.Ventas;

public sealed record ProductoVendido(string ProductoId, long Unidades, decimal IngresosCentimos);
public sealed record Rendimiento(Guid PedidoId, long TotalCentimos, int MinutosTraslado)
{
    public decimal ColonesPorMinuto => TotalCentimos / 100m / MinutosTraslado;
}

public static class Estadisticas
{
    public static VentaEntregada[] Historial(VentaEntregada[] ventas)
    {
        Ordenar(ventas, (a, b) =>
        {
            int fecha = b.EntregadoEn.CompareTo(a.EntregadoEn);
            return fecha != 0 ? fecha : a.PedidoId.CompareTo(b.PedidoId);
        });
        return ventas;
    }

    public static decimal Ingresos(VentaEntregada[] ventas)
    {
        decimal total = 0;
        foreach (var venta in ventas) total += venta.TotalCentimos;
        return total;
    }

    public static ProductoVendido[] Productos(VentaEntregada[] ventas)
    {
        var productos = new Vector<ProductoVendido>();
        foreach (var venta in ventas)
        foreach (var linea in venta.Lineas)
        {
            int i = 0;
            while (i < productos.Cantidad && productos[i].ProductoId != linea.ProductoId) i++;
            if (i == productos.Cantidad) productos.Agregar(new(linea.ProductoId, 0, 0));
            var previo = productos[i];
            productos[i] = previo with
            {
                Unidades = checked(previo.Unidades + linea.Cantidad),
                IngresosCentimos = previo.IngresosCentimos + (decimal)linea.Cantidad * linea.PrecioUnitarioCentimos
            };
        }
        var resultado = productos.Copia();
        Ordenar(resultado, (a, b) => a.Unidades != b.Unidades ? b.Unidades.CompareTo(a.Unidades) :
            string.CompareOrdinal(a.ProductoId, b.ProductoId));
        return resultado;
    }

    public static ProductoVendido? Estrella(ProductoVendido[] productos)
    {
        ProductoVendido? mejor = null;
        foreach (var p in productos)
            if (mejor is null || p.IngresosCentimos > mejor.IngresosCentimos ||
                (p.IngresosCentimos == mejor.IngresosCentimos && string.CompareOrdinal(p.ProductoId, mejor.ProductoId) < 0))
                mejor = p;
        return mejor;
    }

    public static Rendimiento[] PeoresPedidos(VentaEntregada[] ventas)
    {
        var candidatos = new Vector<Rendimiento>();
        foreach (var v in ventas)
            if (v.MinutosTraslado > 0) candidatos.Agregar(new(v.PedidoId, v.TotalCentimos, v.MinutosTraslado));
        var resultado = candidatos.Copia();
        Ordenar(resultado, (a, b) =>
        {
            // Int128 admite el producto exacto de un importe Int64 por minutos Int32.
            int orden = ((Int128)a.TotalCentimos * b.MinutosTraslado)
                .CompareTo((Int128)b.TotalCentimos * a.MinutosTraslado);
            return orden != 0 ? orden : a.PedidoId.CompareTo(b.PedidoId);
        });
        return resultado;
    }

    // Inserción estable sobre el arreglo que se devuelve a la consulta.
    private static void Ordenar<T>(T[] datos, Comparison<T> comparar)
    {
        for (int i = 1; i < datos.Length; i++)
        {
            T actual = datos[i];
            int j = i;
            while (j > 0 && comparar(actual, datos[j - 1]) < 0)
            {
                datos[j] = datos[j - 1];
                j--;
            }
            datos[j] = actual;
        }
    }
}
