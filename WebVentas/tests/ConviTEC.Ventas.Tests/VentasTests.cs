using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace ConviTEC.Ventas.Tests;

public sealed class VentasTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("convitec-").FullName;
    private static readonly DateTimeOffset Fecha = new(2026, 11, 25, 11, 20, 0, TimeSpan.FromHours(-6));
    private VentaEntregada Venta(int id, string producto, int unidades, long precio, int minutos) =>
        new(Guid.Parse($"00000000-0000-4000-8000-{id:D12}"), "SJ",
            Guid.Parse("30000000-0000-4000-8000-000000000001"), "HER", Fecha, minutos,
            [new(producto, producto, unidades, precio)], checked(unidades * precio));
    public void Dispose() => Directory.Delete(dir, true);

    [Fact]
    public void EjemploPanCafeYVentasSoloAlEntregar()
    {
        using var r = new RegistroVentas("SJ", dir);
        var pan = Venta(1, "PAN", 4, 50000, 20);
        var cafe = Venta(2, "CAF", 1, 300000, 60);
        r.RegistrarVenta(pan); r.RegistrarVenta(cafe);
        var ventas = r.Instantanea(); var productos = Estadisticas.Productos(ventas);
        Assert.Equal(500000m, Estadisticas.Ingresos(ventas));
        Assert.Equal("PAN", productos[0].ProductoId);
        Assert.Equal("CAF", Estadisticas.Estrella(productos)?.ProductoId);
        var peores = Estadisticas.PeoresPedidos(ventas);
        Assert.Equal(cafe.PedidoId, peores[0].PedidoId);
        Assert.Equal(50m, peores[0].ColonesPorMinuto);
        Assert.Equal(100m, peores[1].ColonesPorMinuto);
        Assert.Equal(2, r.Instantanea().Length);
    }

    [Fact]
    public void ReenviosConcurrentesYAcusePerdidoTrasReinicio()
    {
        var v = Venta(1, "PAN", 2, 100, 3);
        using (var r = new RegistroVentas("SJ", dir))
            Parallel.For(0, 20, _ => Assert.Equal(v.PedidoId, r.RegistrarVenta(v).PedidoId));
        using var recuperado = new RegistroVentas("SJ", dir);
        Assert.Equal(v.PedidoId, recuperado.RegistrarVenta(v).PedidoId);
        Assert.Equal("CLAVE_REUTILIZADA", Assert.Throws<ErrorVenta>(() =>
            recuperado.RegistrarVenta(v with { MinutosTraslado = 4 })).Codigo);
        Assert.Single(recuperado.Instantanea());
        Assert.Equal(200m, Estadisticas.Ingresos(recuperado.Instantanea()));
    }

    [Fact]
    public void VacioYTrasladoCero()
    {
        using var r = new RegistroVentas("SJ", dir);
        var vacio = r.Instantanea();
        Assert.Empty(Estadisticas.Historial(vacio)); Assert.Empty(Estadisticas.Productos(vacio));
        Assert.Null(Estadisticas.Estrella([])); Assert.Equal(0m, Estadisticas.Ingresos(vacio));
        r.RegistrarVenta(Venta(1, "CAF", 1, 150000, 0));
        Assert.Empty(Estadisticas.PeoresPedidos(r.Instantanea()));
        Assert.Equal(150000m, Estadisticas.Ingresos(r.Instantanea()));
    }

    [Fact]
    public void PrecioHistoricoYEmpatesOrdinales()
    {
        var a = Venta(3, "A", 1, 50, 1);
        var b = Venta(2, "B", 2, 100, 2);
        var c = Venta(1, "A", 1, 150, 3) with { EntregadoEn = Fecha.AddMinutes(1) };
        var ps = Estadisticas.Productos([b, a, c]);
        Assert.Equal(new ProductoVendido("A", 2, 200), ps[0]);
        Assert.Equal("A", Estadisticas.Estrella(ps)?.ProductoId);
        var h = Estadisticas.Historial([a,b,c]);
        Assert.Equal(c.PedidoId, h[0].PedidoId); Assert.Equal(b.PedidoId, h[1].PedidoId);
        var peores = Estadisticas.PeoresPedidos([a,c]);
        Assert.Equal(c.PedidoId, peores[0].PedidoId);
    }

    [Fact]
    public void RendimientosCasiIgualesConOrdenOpuestoAlId()
    {
        var alta = Venta(1, "A", 1, 100000, 3);
        var baja = Venta(2, "B", 1, 9999900, 300);
        var p = Estadisticas.PeoresPedidos([alta,baja]);
        Assert.Equal(Math.Round(p[0].ColonesPorMinuto, 2), Math.Round(p[1].ColonesPorMinuto, 2));
        Assert.Equal(baja.PedidoId, p[0].PedidoId);
    }

    [Fact]
    public void RechazaDatosInvalidosSinEfectos()
    {
        using var r = new RegistroVentas("SJ", dir);
        var v = Venta(1, "CAF", 1, 100, 1);
        VentaEntregada[] mal = [v with { SedeId="LIB" }, v with { PedidoId=Guid.Empty },
            v with { RecorridoId=Guid.Empty }, v with { MinutosTraslado=-1 }, v with { DestinoId="" },
            v with { EntregadoEn=default }, v with { TotalCentimos=0 }, v with { Lineas=[] },
            v with { Lineas=[v.Lineas[0],v.Lineas[0]] }, v with { Lineas=[new("X","X",-1,10)] },
            v with { Lineas=[new("X","X",1,-1)] }, v with { Lineas=[new("X","X",2,long.MaxValue)] }];
        foreach (var caso in mal)
            Assert.Equal("DATOS_INVALIDOS", Assert.Throws<ErrorVenta>(() => r.RegistrarVenta(caso)).Codigo);
        Assert.Empty(r.Instantanea()); Assert.Empty(Directory.GetFiles(dir, "*.json"));
    }

    [Fact]
    public void FalloDeDiscoPermiteReintentarYSnapshotEsIndependiente()
    {
        using var r = new RegistroVentas("SJ", dir);
        var v = Venta(1, "CAF", 1, 100, 1);
        var archivo = Path.Combine(dir, $"{v.PedidoId:D}.json.tmp");
        using (File.Open(archivo, FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.ThrowsAny<IOException>(() => r.RegistrarVenta(v));
        Assert.Empty(r.Instantanea());
        r.RegistrarVenta(v);
        v.Lineas[0] = new("X", "X", 9, 5);
        r.Instantanea()[0].Lineas[0] = v.Lineas[0];
        Assert.Equal("CAF", r.Instantanea()[0].Lineas[0].ProductoId);
    }

    [Fact]
    public void NoSirveEstadoCorruptoYExcluyeSegundoEscritor()
    {
        using (var r = new RegistroVentas("SJ", dir))
            Assert.ThrowsAny<IOException>(() => new RegistroVentas("SJ", dir));
        File.WriteAllText(Path.Combine(dir, "malo.json"), "{}");
        Assert.Throws<System.Text.Json.JsonException>(() => new RegistroVentas("SJ", dir));
    }
}
