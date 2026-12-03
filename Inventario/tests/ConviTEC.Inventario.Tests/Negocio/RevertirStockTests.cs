using System;
using ConviTEC.Inventario.Dominio;
using ConviTEC.Inventario.Mensajeria;
using ConviTEC.Inventario.Negocio;
using ConviTEC.Inventario.Tests.Mensajeria;
using ConviTEC.Inventario.Tests.Persistencia;

namespace ConviTEC.Inventario.Tests.Negocio;

/// stock.revertir: la compensación que permite cancelar un pedido aunque otra sede ya haya confirmado.
public class RevertirStockTests
{
    private const long Precio = 150000;
    private static readonly string[] Remotas = { "SJ" };

    private static (InventarioLocal Inventario, ProveedorStock Proveedor, DirectorioTemporal Dir) Crear(int existencia)
    {
        DirectorioTemporal dir = new DirectorioTemporal();
        InventarioLocal inventario = FabricaInventario.CrearCon(
            dir, "LIB", Remotas, null, new[] { FabricaInventario.Stock("CAF", existencia, 0, Precio) });
        return (inventario, new ProveedorStock(inventario), dir);
    }

    private static SolicitudReserva Reserva(string mensajeId, string pedidoId, int cantidad) =>
        new SolicitudReserva(mensajeId, "SJ", pedidoId, new[] { new LineaSolicitada("CAF", cantidad, Precio) });

    private static SolicitudDecision Decision(string mensajeId, string pedidoId, string origen = "SJ") =>
        new SolicitudDecision(mensajeId, origen, pedidoId);

    private static void Cantidades(InventarioLocal inventario, int existencia, int reservada)
    {
        Assert.True(inventario.BuscarStock("CAF", out StockLocal? stock));
        Assert.Equal(existencia, stock.Existencia);
        Assert.Equal(reservada, stock.Reservada);
    }

    [Fact]
    public void RevertirUnaReservaVigente_LiberaLasUnidadesRetenidas()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            proveedor.Reservar(Reserva("m-1", "p-1", 3));
            Cantidades(inventario, 5, 3);

            ResultadoStock r = proveedor.Revertir(Decision("m-2", "p-1"));

            Assert.Equal(TiposComandoStock.Revertir, r.Operacion);
            Assert.Equal(CodigosResultado.Ok, r.Codigo);
            Assert.Equal(EstadoReserva.Liberada, r.EstadoReserva);
            Cantidades(inventario, 5, 0);
        }
    }

    [Fact]
    public void RevertirUnaConfirmacionYaDescontada_DevuelveLasUnidadesUnaSolaVez()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            proveedor.Reservar(Reserva("m-1", "p-1", 5));
            proveedor.Confirmar(Decision("m-2", "p-1"));
            Cantidades(inventario, 0, 0);

            ResultadoStock primera = proveedor.Revertir(Decision("m-3", "p-1"));
            ResultadoStock mismoMensaje = proveedor.Revertir(Decision("m-3", "p-1"));
            ResultadoStock otroMensaje = proveedor.Revertir(Decision("m-4", "p-1"));

            Assert.Equal(EstadoReserva.Devuelta, primera.EstadoReserva);
            Assert.Equal(CodigosResultado.Ok, primera.Codigo);
            Assert.Equal(EstadoReserva.Devuelta, mismoMensaje.EstadoReserva);
            Assert.Equal(EstadoReserva.Devuelta, otroMensaje.EstadoReserva);
            Cantidades(inventario, 5, 0);
            Assert.True(inventario.BuscarLote("p-1", out LoteReserva? lote));
            Assert.Equal(EstadoReserva.Devuelta, lote.Estado);
        }
    }

    [Fact]
    public void RevertirSinHaberReservado_BloqueaUnaReservaQueLlegueTarde()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            ResultadoStock revertido = proveedor.Revertir(Decision("m-1", "p-1"));
            ResultadoStock tardia = proveedor.Reservar(Reserva("m-2", "p-1", 2));

            Assert.Equal(EstadoReserva.Liberada, revertido.EstadoReserva);
            Assert.Equal(CodigosResultado.EstadoIncompatible, tardia.Codigo);
            Cantidades(inventario, 5, 0);
        }
    }

    [Fact]
    public void DespuesDeRevertir_NoSePuedeConfirmarNiLiberarDeNuevoUnaConfirmacion()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            proveedor.Reservar(Reserva("m-1", "p-1", 2));
            proveedor.Confirmar(Decision("m-2", "p-1"));
            proveedor.Revertir(Decision("m-3", "p-1"));

            ResultadoStock confirmar = proveedor.Confirmar(Decision("m-4", "p-1"));
            ResultadoStock liberar = proveedor.Liberar(Decision("m-5", "p-1"));

            Assert.Equal(CodigosResultado.EstadoIncompatible, confirmar.Codigo);
            Assert.Equal(EstadoReserva.Devuelta, confirmar.EstadoReserva);
            Assert.Equal(CodigosResultado.EstadoIncompatible, liberar.Codigo);
            Cantidades(inventario, 5, 0);
        }
    }

    [Fact]
    public void RevertirUnPedidoDeOtraCoordinadora_SeRechazaSinTocarNada()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            proveedor.Reservar(Reserva("m-1", "p-1", 2));
            proveedor.Confirmar(Decision("m-2", "p-1"));

            ResultadoStock ajeno = proveedor.Revertir(Decision("m-3", "p-1", origen: "ALA"));

            Assert.Equal(CodigosResultado.EstadoIncompatible, ajeno.Codigo);
            Cantidades(inventario, 3, 0);
        }
    }

    [Fact]
    public void LaDevolucionSobreviveAUnReinicio_YRepetirlaNoDevuelveDeMas()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            proveedor.Reservar(Reserva("m-1", "p-1", 5));
            proveedor.Confirmar(Decision("m-2", "p-1"));
            proveedor.Revertir(Decision("m-3", "p-1"));

            InventarioLocal reiniciado = FabricaInventario.Recargar(dir, "LIB", "SJ");
            Cantidades(reiniciado, 5, 0);
            Assert.True(reiniciado.BuscarLote("p-1", out LoteReserva? lote));
            Assert.Equal(EstadoReserva.Devuelta, lote.Estado);

            ResultadoStock repetido = new ProveedorStock(reiniciado).Revertir(Decision("m-3", "p-1"));
            ResultadoStock otro = new ProveedorStock(reiniciado).Revertir(Decision("m-9", "p-1"));

            Assert.Equal(EstadoReserva.Devuelta, repetido.EstadoReserva);
            Assert.Equal(EstadoReserva.Devuelta, otro.EstadoReserva);
            Cantidades(reiniciado, 5, 0);
        }
    }

    [Fact]
    public void LaDevolucionDejaLaDifusionDelCatalogoPendiente()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            proveedor.Reservar(Reserva("m-1", "p-1", 5));
            proveedor.Confirmar(Decision("m-2", "p-1"));
            proveedor.Revertir(Decision("m-3", "p-1"));

            SalidaPendiente salida = Assert.Single(inventario.ConsultarSalidasPendientes());
            Assert.Equal(5, salida.Disponible);
        }
    }

    [Fact]
    public void ElManejadorYElClienteHablanElComandoRevertir()
    {
        (InventarioLocal inventario, ProveedorStock proveedor, DirectorioTemporal dir) = Crear(5);
        using (dir)
        {
            ManejadorComandosStock manejador = new ManejadorComandosStock("LIB", proveedor);
            ClienteInventario cliente = new ClienteInventario("SJ", new PublicadorFalso());
            Assert.Contains(TiposComandoStock.Revertir, manejador.Tipos);

            manejador.Manejar(cliente.CrearReservar("a-1", "LIB", "p-1", new[] { new LineaReserva("CAF", 5, Precio) }));
            manejador.Manejar(cliente.CrearConfirmar("a-2", "LIB", "p-1"));
            ResultadoDespacho resultado = manejador.Manejar(cliente.CrearRevertir("a-3", "LIB", "p-1"));

            Assert.Equal(AccionConsumo.Acusar, resultado.Accion);
            Assert.True(ClienteInventario.TryLeerResultado(resultado.Salidas[0].Sobre, out ResultadoStock? r, out string motivo), motivo);
            Assert.Equal(EstadoReserva.Devuelta, r!.EstadoReserva);
            Cantidades(inventario, 5, 0);
        }
    }
}
