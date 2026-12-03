using System;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos.Tests;

public class ServicioPedidosTests
{
    // ───────────── Crear el pedido ─────────────

    [Fact]
    public async Task PedidoConStockLocal_QuedaPendienteDeDespacho_ConPreciosYNombresDelCatalogo()
    {
        Entorno e = new Entorno();

        Pedido p = await e.CrearAsync(("PAN", 4), ("CAF", 1));

        Assert.Equal(EstadoPedido.PendienteDespacho, p.Estado);
        Assert.Equal(Entorno.Sede, p.SedeOrigenId);
        Assert.Equal(2, p.Lineas.Length);
        Assert.Equal("Pan", p.Lineas[0].Nombre);
        Assert.Equal(50000, p.Lineas[0].PrecioUnitarioCentimos);
        Assert.Equal(4 * 50000 + 300000, p.CalcularTotalCentimos());
        Assert.All(p.Asignaciones, a => Assert.Equal(Entorno.Sede, a.SedeId));
        Assert.Equal(1, e.Stock.Contar("reservar"));
        Assert.Equal(1, e.Stock.Contar("confirmar"));
        Assert.Equal(0, e.Stock.Contar("liberar"));
        Assert.Single(e.Repo.Guardado);
    }

    [Fact]
    public async Task UnaLineaSeReparteEntreLaSedePropiaYLasDemas()
    {
        Entorno e = new Entorno();

        Pedido p = await e.CrearAsync(("CAF", 7));

        Assert.Equal(EstadoPedido.PendienteDespacho, p.Estado);
        Assert.Equal(2, p.Asignaciones.Length);
        Assert.Equal(Entorno.Sede, p.Asignaciones[0].SedeId);
        Assert.Equal(5, p.Asignaciones[0].Cantidad);
        Assert.Equal("SEDE_LIB", p.Asignaciones[1].SedeId);
        Assert.Equal(2, p.Asignaciones[1].Cantidad);
        Assert.Equal(2, e.Stock.Contar("reservar"));
        Assert.Equal(2, e.Stock.Contar("confirmar"));
    }

    [Fact]
    public async Task ReintentarLaMismaSolicitud_DevuelveElMismoPedidoSinReservarOtraVez()
    {
        Entorno e = new Entorno();
        string solicitud = Entorno.NuevaSolicitud();
        LineaSolicitada[] lineas = Entorno.Lineas(("PAN", 2));

        (Pedido primero, bool existentePrimero) = await e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, lineas);
        (Pedido segundo, bool existenteSegundo) = await e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, lineas);

        Assert.False(existentePrimero);
        Assert.True(existenteSegundo);
        Assert.Equal(primero.PedidoId, segundo.PedidoId);
        Assert.Equal(1, e.Stock.Contar("reservar"));
        Assert.Single(await e.Servicio.ObtenerHistorialAsync());
    }

    [Fact]
    public async Task LaMismaSolicitudConOtroContenido_EsUnConflicto()
    {
        Entorno e = new Entorno();
        string solicitud = Entorno.NuevaSolicitud();
        await e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, Entorno.Lineas(("PAN", 2)));

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() =>
            e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, Entorno.Lineas(("PAN", 3))));

        Assert.Equal(TipoError.Conflicto, error.Tipo);
        Assert.Equal("CLAVE_REUTILIZADA", error.Codigo);
    }

    [Theory]
    [InlineData("no-es-uuid", "HER", "PAN", 1)]
    [InlineData("11111111-1111-4111-8111-111111111111", "", "PAN", 1)]
    [InlineData("11111111-1111-4111-8111-111111111111", "HER", "", 1)]
    [InlineData("11111111-1111-4111-8111-111111111111", "HER", "PAN", 0)]
    [InlineData("11111111-1111-4111-8111-111111111111", "HER", "PAN", -2)]
    public async Task DatosInvalidos_SeRechazanSinCrearElPedido(string solicitud, string destino, string producto, int cantidad)
    {
        Entorno e = new Entorno();

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() =>
            e.Servicio.CrearPedidoAsync(solicitud, destino, Entorno.Lineas((producto, cantidad))));

        Assert.Equal(TipoError.DatosInvalidos, error.Tipo);
        Assert.Empty(await e.Servicio.ObtenerHistorialAsync());
    }

    [Fact]
    public async Task UnProductoRepetidoOSinLineas_SeRechaza()
    {
        Entorno e = new Entorno();

        await Assert.ThrowsAsync<ErrorPedidos>(() => e.Servicio.CrearPedidoAsync(
            Entorno.NuevaSolicitud(), Entorno.Destino, Entorno.Lineas(("PAN", 1), ("PAN", 2))));
        await Assert.ThrowsAsync<ErrorPedidos>(() => e.Servicio.CrearPedidoAsync(
            Entorno.NuevaSolicitud(), Entorno.Destino, Array.Empty<LineaSolicitada>()));
    }

    [Fact]
    public async Task ProductoQueNoExisteEnElCatalogo_SeRechazaSinCrearElPedido()
    {
        Entorno e = new Entorno();

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() => e.CrearAsync(("FANTASMA", 1)));

        Assert.Equal("PRODUCTO_DESCONOCIDO", error.Codigo);
        Assert.Empty(await e.Servicio.ObtenerHistorialAsync());
    }

    [Fact]
    public async Task SinStockSuficienteEnNingunaSede_QuedaCanceladoSinTocarElStock()
    {
        Entorno e = new Entorno();

        Pedido p = await e.CrearAsync(("CAF", 10));

        Assert.Equal(EstadoPedido.Cancelado, p.Estado);
        Assert.Equal(CodigosMotivo.StockInsuficiente, p.MotivoCodigo);
        Assert.Empty(e.Stock.Llamadas);
    }

    [Fact]
    public async Task DestinoInalcanzable_QuedaCanceladoSinReservarNada()
    {
        Entorno e = new Entorno();
        e.Rutas.Alcanzable = false;

        Pedido p = await e.CrearAsync(("PAN", 1));

        Assert.Equal(EstadoPedido.Cancelado, p.Estado);
        Assert.Equal(CodigosMotivo.DestinoInalcanzable, p.MotivoCodigo);
        Assert.Empty(e.Stock.Llamadas);
    }

    [Fact]
    public async Task SiRutasNoResponde_NoSeCreaNadaYSePuedeReintentarLaMismaSolicitud()
    {
        Entorno e = new Entorno();
        e.Rutas.Caido = true;
        string solicitud = Entorno.NuevaSolicitud();
        LineaSolicitada[] lineas = Entorno.Lineas(("PAN", 1));

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() => e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, lineas));

        Assert.Equal(TipoError.DependenciaNoDisponible, error.Tipo);
        Assert.Empty(await e.Servicio.ObtenerHistorialAsync());
        Assert.Empty(e.Stock.Llamadas);

        e.Rutas.Caido = false;
        (Pedido reintento, bool existente) = await e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, lineas);
        Assert.False(existente);
        Assert.Equal(EstadoPedido.PendienteDespacho, reintento.Estado);
    }

    [Fact]
    public async Task SiElCatalogoNoResponde_NoSeCreaNada()
    {
        Entorno e = new Entorno();
        e.Catalogo.Caido = true;

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() => e.CrearAsync(("PAN", 1)));

        Assert.Equal(TipoError.DependenciaNoDisponible, error.Tipo);
        Assert.Empty(await e.Servicio.ObtenerHistorialAsync());
    }

    // ───────────── Cancelaciones y fallos de stock ─────────────

    [Fact]
    public async Task SiUnaSedeRechazaLaReserva_SeRevierteLaQueYaSeHizoYNoLaRechazada()
    {
        Entorno e = new Entorno();
        e.Stock.RechazaReserva.Add("SEDE_LIB");

        Pedido p = await e.CrearAsync(("CAF", 7));

        Assert.Equal(EstadoPedido.Cancelado, p.Estado);
        Assert.Equal(CodigosMotivo.StockInsuficiente, p.MotivoCodigo);
        Assert.Contains("revertir:" + Entorno.Sede + ":" + p.PedidoId, e.Stock.Llamadas);
        Assert.DoesNotContain("revertir:SEDE_LIB:" + p.PedidoId, e.Stock.Llamadas);
        Assert.Equal(0, e.Stock.Contar("confirmar"));
    }

    [Fact]
    public async Task SiSePierdeLaRespuestaDeUnaReserva_SeRevierteTambienEsaSedePorSeguridad()
    {
        Entorno e = new Entorno();
        e.Stock.SinRespuestaAlReservar.Add("SEDE_LIB");

        Pedido p = await e.CrearAsync(("CAF", 7));

        Assert.Equal(EstadoPedido.Cancelado, p.Estado);
        Assert.Equal(CodigosMotivo.InventarioNoDisponible, p.MotivoCodigo);
        Assert.Contains("revertir:SEDE_LIB:" + p.PedidoId, e.Stock.Llamadas);
        Assert.Contains("revertir:" + Entorno.Sede + ":" + p.PedidoId, e.Stock.Llamadas);
    }

    [Fact]
    public async Task SiUnaSedeNoRespondeLaReversion_ElPedidoSigueCancelandoYNoSeDaPorCancelado()
    {
        Entorno e = new Entorno();
        e.Stock.RechazaReserva.Add("SEDE_LIB");
        e.Stock.FallaRevertir.Add(Entorno.Sede);

        Pedido p = await e.CrearAsync(("CAF", 7));

        Assert.Equal(EstadoPedido.Cancelando, p.Estado);
        Assert.Equal(CodigosMotivo.StockInsuficiente, p.MotivoCodigo);
        Assert.Contains("Conciliación pendiente", p.MensajeEstado);

        // Cuando la sede vuelve, el reintento (tarea de fondo) concilia y recién entonces queda CANCELADO.
        e.Stock.FallaRevertir.Clear();
        await e.Servicio.ReintentarCancelacionesAsync();
        Pedido final = await e.Servicio.ObtenerAsync(p.PedidoId);
        Assert.Equal(EstadoPedido.Cancelado, final.Estado);
        Assert.Equal(CodigosMotivo.StockInsuficiente, final.MotivoCodigo);
        Assert.All(final.Progreso, g => Assert.Equal(FaseSede.Conciliada, g.Fase));
    }

    [Fact]
    public async Task SiUnaSedeRechazaLaReversion_ElPedidoQuedaEnRevision()
    {
        Entorno e = new Entorno();
        e.Stock.RechazaReserva.Add("SEDE_LIB");
        e.Stock.RechazaRevertir.Add(Entorno.Sede);

        Pedido p = await e.CrearAsync(("CAF", 7));

        Assert.Equal(EstadoPedido.RequiereRevision, p.Estado);
        Assert.Equal(CodigosMotivo.LiberacionIncompleta, p.MotivoCodigo);
    }

    [Fact]
    public async Task SiFallaUnaConfirmacion_ElPedidoSeCancelaYSeRevierteTambienLoYaConfirmado()
    {
        Entorno e = new Entorno();
        e.Stock.RechazaConfirmar.Add("SEDE_LIB");

        Pedido p = await e.CrearAsync(("CAF", 7));

        Assert.Equal(EstadoPedido.Cancelado, p.Estado);
        Assert.Equal(CodigosMotivo.ConfirmacionFallida, p.MotivoCodigo);
        Assert.Contains("revertir:" + Entorno.Sede + ":" + p.PedidoId, e.Stock.Llamadas);
        Assert.Contains("revertir:SEDE_LIB:" + p.PedidoId, e.Stock.Llamadas);
        Assert.All(p.Progreso, g => Assert.Equal(FaseSede.Conciliada, g.Fase));
    }

    // ───────────── Consultas ─────────────

    [Fact]
    public async Task ElHistorialVieneDelMasRecienteAlMasAntiguo_YLosPendientesSoloIncluyenLosDespachables()
    {
        Entorno e = new Entorno();
        Pedido uno = await e.CrearAsync(("PAN", 1));
        e.Ahora = e.Ahora.AddMinutes(5);
        Pedido dos = await e.CrearAsync(("PAN", 1));
        e.Ahora = e.Ahora.AddMinutes(5);
        Pedido cancelado = await e.CrearAsync(("CAF", 99));

        Pedido[] historial = await e.Servicio.ObtenerHistorialAsync();
        Pedido[] pendientes = await e.Servicio.ObtenerPendientesAsync();

        Assert.Equal(new[] { cancelado.PedidoId, dos.PedidoId, uno.PedidoId }, new[] { historial[0].PedidoId, historial[1].PedidoId, historial[2].PedidoId });
        Assert.Equal(2, pendientes.Length);
        Assert.Equal(dos.PedidoId, pendientes[0].PedidoId);
    }

    [Fact]
    public async Task ConsultarUnPedidoAjeno_EsNoEncontrado()
    {
        Entorno e = new Entorno();

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() => e.Servicio.ObtenerAsync("no-existe"));

        Assert.Equal(TipoError.NoEncontrado, error.Tipo);
    }

    // ───────────── Rutas: tomar cargas ─────────────

    [Fact]
    public async Task TomarPendientes_RespetaElCorteYPasaLosPedidosAEnReparto()
    {
        Entorno e = new Entorno();
        Pedido antes = await e.CrearAsync(("PAN", 1));
        DateTimeOffset corte = e.Ahora.AddMinutes(1);
        e.Ahora = e.Ahora.AddMinutes(10);
        Pedido despues = await e.CrearAsync(("PAN", 1));
        string recorrido = Guid.NewGuid().ToString();

        CargaPedido[] cargas = await e.Servicio.TomarPendientesAsync(recorrido, corte);

        CargaPedido carga = Assert.Single(cargas);
        Assert.Equal(antes.PedidoId, carga.PedidoId);
        Assert.Equal(Entorno.Destino, carga.DestinoId);
        Assert.Equal(EstadoPedido.EnReparto, (await e.Servicio.ObtenerAsync(antes.PedidoId)).Estado);
        Assert.Equal(EstadoPedido.PendienteDespacho, (await e.Servicio.ObtenerAsync(despues.PedidoId)).Estado);
    }

    [Fact]
    public async Task TomarPendientes_ConElMismoRecorrido_DevuelveLasMismasCargas()
    {
        Entorno e = new Entorno();
        await e.CrearAsync(("PAN", 1));
        string recorrido = Guid.NewGuid().ToString();
        DateTimeOffset corte = e.Ahora.AddMinutes(1);

        CargaPedido[] primera = await e.Servicio.TomarPendientesAsync(recorrido, corte);
        CargaPedido[] repetida = await e.Servicio.TomarPendientesAsync(recorrido, corte);
        CargaPedido[] otroRecorrido = await e.Servicio.TomarPendientesAsync(Guid.NewGuid().ToString(), corte);

        Assert.Single(primera);
        Assert.Single(repetida);
        Assert.Equal(primera[0].PedidoId, repetida[0].PedidoId);
        Assert.Empty(otroRecorrido);
    }

    [Fact]
    public async Task TomarPendientes_NoIncluyeLosPedidosCancelados()
    {
        Entorno e = new Entorno();
        await e.CrearAsync(("CAF", 99));

        CargaPedido[] cargas = await e.Servicio.TomarPendientesAsync(Guid.NewGuid().ToString(), e.Ahora.AddHours(1));

        Assert.Empty(cargas);
    }

    // ───────────── Rutas: registrar la entrega y Ventas ─────────────

    private static async Task<(Entorno Entorno, Pedido Pedido, string Recorrido)> EnRepartoAsync()
    {
        Entorno e = new Entorno();
        Pedido p = await e.CrearAsync(("PAN", 4));
        string recorrido = Guid.NewGuid().ToString();
        await e.Servicio.TomarPendientesAsync(recorrido, e.Ahora.AddMinutes(1));
        return (e, p, recorrido);
    }

    private static EntregaRecibida Entrega(Entorno e, Pedido p, string recorrido, int minutos = 20) => new EntregaRecibida
    {
        PedidoId = p.PedidoId,
        RecorridoId = recorrido,
        DestinoId = Entorno.Destino,
        EntregadoEn = e.Ahora.AddMinutes(minutos),
        MinutosTraslado = minutos
    };

    [Fact]
    public async Task RegistrarEntrega_GuardaEntregadoYEnviaUnaSolaVentaConLosDatosDelPedido()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();

        Pedido entregado = await e.Servicio.RegistrarEntregaAsync(Entrega(e, p, recorrido));

        Assert.Equal(EstadoPedido.Entregado, entregado.Estado);
        Assert.True(entregado.VentaEnviada);
        Assert.Equal(20, entregado.MinutosTraslado);
        VentasFalso ventas = e.Ventas;
        Pedido venta = Assert.Single(ventas.Recibidos);
        Assert.Equal(p.PedidoId, venta.PedidoId);
        Assert.Equal(recorrido, venta.RecorridoId);
        Assert.Equal(4 * 50000, venta.CalcularTotalCentimos());
    }

    [Fact]
    public async Task RegistrarLaMismaEntregaDosVeces_NoDuplicaLaVenta()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();
        EntregaRecibida entrega = Entrega(e, p, recorrido);

        await e.Servicio.RegistrarEntregaAsync(entrega);
        Pedido repetida = await e.Servicio.RegistrarEntregaAsync(entrega);
        int reenviadas = await e.Servicio.ReintentarVentasPendientesAsync();

        Assert.Equal(EstadoPedido.Entregado, repetida.Estado);
        Assert.Single(e.Ventas.Recibidos);
        Assert.Equal(0, reenviadas);
    }

    [Fact]
    public async Task EntregarConOtrosDatos_EsUnConflicto_YNoCambiaLaEntregaOriginal()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();
        await e.Servicio.RegistrarEntregaAsync(Entrega(e, p, recorrido, 20));

        ErrorPedidos error = await Assert.ThrowsAsync<ErrorPedidos>(() =>
            e.Servicio.RegistrarEntregaAsync(Entrega(e, p, recorrido, 45)));

        Assert.Equal("CLAVE_REUTILIZADA", error.Codigo);
        Assert.Equal(20, (await e.Servicio.ObtenerAsync(p.PedidoId)).MinutosTraslado);
    }

    [Fact]
    public async Task EntregarUnPedidoQueNoEstaEnRepartoOEnOtroRecorrido_EsUnConflicto()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();
        Pedido sinDespachar = await e.CrearAsync(("PAN", 1));

        ErrorPedidos pendiente = await Assert.ThrowsAsync<ErrorPedidos>(() =>
            e.Servicio.RegistrarEntregaAsync(Entrega(e, sinDespachar, recorrido)));
        ErrorPedidos otroRecorrido = await Assert.ThrowsAsync<ErrorPedidos>(() =>
            e.Servicio.RegistrarEntregaAsync(Entrega(e, p, Guid.NewGuid().ToString())));

        Assert.Equal("ESTADO_INCOMPATIBLE", pendiente.Codigo);
        Assert.Equal("ESTADO_INCOMPATIBLE", otroRecorrido.Codigo);
        Assert.Empty(e.Ventas.Recibidos);
    }

    [Fact]
    public async Task EntregarUnPedidoDesconocido_EsNoEncontrado_YConDestinoDistinto_EsDatosInvalidos()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();
        EntregaRecibida desconocido = Entrega(e, p, recorrido);
        desconocido.PedidoId = Guid.NewGuid().ToString();
        EntregaRecibida otroDestino = Entrega(e, p, recorrido);
        otroDestino.DestinoId = "LIM";

        ErrorPedidos noExiste = await Assert.ThrowsAsync<ErrorPedidos>(() => e.Servicio.RegistrarEntregaAsync(desconocido));
        ErrorPedidos destino = await Assert.ThrowsAsync<ErrorPedidos>(() => e.Servicio.RegistrarEntregaAsync(otroDestino));

        Assert.Equal(TipoError.NoEncontrado, noExiste.Tipo);
        Assert.Equal(TipoError.DatosInvalidos, destino.Tipo);
    }

    [Fact]
    public async Task SiVentasNoResponde_LaEntregaQuedaRegistrada_YLaVentaSeEnviaDespuesUnaSolaVez()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();
        e.Ventas.Respuesta = ResultadoEnvioVenta.Reintentar;

        Pedido entregado = await e.Servicio.RegistrarEntregaAsync(Entrega(e, p, recorrido));

        Assert.Equal(EstadoPedido.Entregado, entregado.Estado);
        Assert.False(entregado.VentaEnviada);
        Assert.Empty(e.Ventas.Recibidos);

        e.Ventas.Respuesta = ResultadoEnvioVenta.Enviada;
        Assert.Equal(1, await e.Servicio.ReintentarVentasPendientesAsync());
        Assert.Equal(0, await e.Servicio.ReintentarVentasPendientesAsync());
        Assert.Single(e.Ventas.Recibidos);
        Assert.True((await e.Servicio.ObtenerAsync(p.PedidoId)).VentaEnviada);
    }

    [Fact]
    public async Task SiVentasRechazaDefinitivamente_SeGuardaElMotivoYNoSeReintenta()
    {
        (Entorno e, Pedido p, string recorrido) = await EnRepartoAsync();
        e.Ventas.Respuesta = ResultadoEnvioVenta.Rechazada;

        await e.Servicio.RegistrarEntregaAsync(Entrega(e, p, recorrido));
        int intentos = e.Ventas.Intentos;
        await e.Servicio.ReintentarVentasPendientesAsync();

        Pedido actual = await e.Servicio.ObtenerAsync(p.PedidoId);
        Assert.False(actual.VentaEnviada);
        Assert.NotEmpty(actual.VentaRechazo);
        Assert.Equal(intentos, e.Ventas.Intentos);
    }

    // ───────────── Persistencia y recuperación ─────────────

    [Fact]
    public async Task UnServicioNuevoSobreElMismoArchivo_ConservaLosPedidosYLaIdempotencia()
    {
        Entorno e = new Entorno();
        string solicitud = Entorno.NuevaSolicitud();
        LineaSolicitada[] lineas = Entorno.Lineas(("PAN", 2));
        (Pedido original, _) = await e.Servicio.CrearPedidoAsync(solicitud, Entorno.Destino, lineas);

        ServicioPedidos reiniciado = e.Crear();
        await reiniciado.InicializarAsync();
        (Pedido repetido, bool existente) = await reiniciado.CrearPedidoAsync(solicitud, Entorno.Destino, lineas);

        Assert.True(existente);
        Assert.Equal(original.PedidoId, repetido.PedidoId);
        Assert.Single(await reiniciado.ObtenerHistorialAsync());
    }

    [Fact]
    public async Task UnArchivoDeOtraSede_NoSeCarga()
    {
        Entorno e = new Entorno();
        await e.CrearAsync(("PAN", 1));
        ServicioPedidos otra = new ServicioPedidos("SEDE_LIB", e.Repo, e.Stock, e.Rutas, e.Catalogo, e.Ventas);

        await Assert.ThrowsAsync<InvalidOperationException>(() => otra.InicializarAsync());
    }

    private static Pedido Interrumpido(EstadoPedido estado, params (string Sede, int Cantidad)[] asignaciones)
    {
        AsignacionPedido[] lista = new AsignacionPedido[asignaciones.Length];
        for (int i = 0; i < lista.Length; i++) lista[i] = new AsignacionPedido { SedeId = asignaciones[i].Sede, ProductoId = "CAF", Cantidad = asignaciones[i].Cantidad };
        return new Pedido
        {
            PedidoId = Guid.NewGuid().ToString(),
            SolicitudId = Guid.NewGuid().ToString(),
            SedeOrigenId = Entorno.Sede,
            DestinoId = Entorno.Destino,
            FechaCreacion = DateTimeOffset.Now,
            Estado = estado,
            Lineas = new[] { new LineaPedido { ProductoId = "CAF", Nombre = "Café", Cantidad = 7, PrecioUnitarioCentimos = 300000 } },
            Asignaciones = lista
        };
    }

    [Theory]
    [InlineData(EstadoPedido.Reservando)]
    [InlineData(EstadoPedido.Cancelando)]
    public async Task AlReiniciar_UnPedidoQueQuedoReservandoOCancelando_SeCancelaRevirtiendoTodo(EstadoPedido estado)
    {
        Entorno e = new Entorno();
        Pedido interrumpido = Interrumpido(estado, (Entorno.Sede, 5), ("SEDE_LIB", 2));
        e.Repo.Guardado = new[] { interrumpido };
        ServicioPedidos servicio = e.Crear();
        await servicio.InicializarAsync();

        await servicio.RecuperarAsync();

        Pedido p = await servicio.ObtenerAsync(interrumpido.PedidoId);
        Assert.Equal(EstadoPedido.Cancelado, p.Estado);
        Assert.Equal(CodigosMotivo.InterrumpidoAlReiniciar, p.MotivoCodigo);
        Assert.Equal(2, e.Stock.Contar("revertir"));
    }

    [Fact]
    public async Task AlReiniciar_UnPedidoQueQuedoConfirmando_ReintentaLaConfirmacion()
    {
        Entorno e = new Entorno();
        Pedido interrumpido = Interrumpido(EstadoPedido.Confirmando, (Entorno.Sede, 5), ("SEDE_LIB", 2));
        e.Repo.Guardado = new[] { interrumpido };
        ServicioPedidos servicio = e.Crear();
        await servicio.InicializarAsync();

        await servicio.RecuperarAsync();

        Assert.Equal(EstadoPedido.PendienteDespacho, (await servicio.ObtenerAsync(interrumpido.PedidoId)).Estado);
        Assert.Equal(2, e.Stock.Contar("confirmar"));
    }

    [Fact]
    public async Task AlReiniciar_LosPedidosEnEstadoFinalNoSeTocan()
    {
        Entorno e = new Entorno();
        Pedido pendiente = Interrumpido(EstadoPedido.PendienteDespacho, (Entorno.Sede, 7));
        e.Repo.Guardado = new[] { pendiente };
        ServicioPedidos servicio = e.Crear();
        await servicio.InicializarAsync();

        await servicio.RecuperarAsync();

        Assert.Empty(e.Stock.Llamadas);
        Assert.Equal(EstadoPedido.PendienteDespacho, (await servicio.ObtenerAsync(pendiente.PedidoId)).Estado);
    }
}
