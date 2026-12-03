using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;
using ConviTEC.Inventario.Mensajeria;
using ConviTEC.Inventario.Negocio;
using ConviTEC.Inventario.Persistencia;

namespace ConviTEC.Pedidos.Tests;

/// Cancelación de un pedido repartido entre varias sedes, contra el Inventario REAL de cada sede (archivos en disco,
/// ProveedorStock, el mismo despachador que atiende HTTP y RabbitMQ). Lo único simulado es el transporte, para inyectar
/// respuestas perdidas y sedes caídas. Se comprueban las cantidades finales del inventario, no solo el estado del pedido.
public class CancelacionMultisedeTests : IDisposable
{
    private const string SJ = "SEDE_SJ";
    private const string LIB = "SEDE_LIB";
    internal const long PrecioCafe = 300000;

    // ───────────── Una sede de Inventario real ─────────────

    internal sealed class SedeReal
    {
        private readonly string _carpeta;
        private readonly string _remota;
        public string SedeId { get; }
        public InventarioLocal Inventario { get; private set; }
        public DespachadorInventario Despachador { get; private set; }

        public SedeReal(string raiz, string sedeId, int existenciaCafe, string? remota = null)
        {
            SedeId = sedeId;
            _remota = remota ?? (sedeId == SJ ? LIB : SJ);
            _carpeta = Path.Combine(raiz, sedeId);
            Directory.CreateDirectory(_carpeta);
            RutasArchivosInventario rutas = RutasArchivosInventario.EnDirectorio(_carpeta, sedeId);
            File.WriteAllText(rutas.MaestroProductos,
                "{\"productos\":[{\"productoId\":\"CAF\",\"nombre\":\"Café\",\"descripcion\":\"Café molido\",\"categoria\":\"Bebidas\",\"precioUnitarioCentimos\":" + PrecioCafe + "}]}",
                new UTF8Encoding(false));
            File.WriteAllText(rutas.ExistenciasIniciales,
                "{\"sedeId\":\"" + sedeId + "\",\"existencias\":[{\"productoId\":\"CAF\",\"existencia\":" + existenciaCafe + "}]}",
                new UTF8Encoding(false));
            (Inventario, Despachador) = Arrancar();
        }

        /// Reinicio de la sede: se descarta la memoria y se reconstruye solo desde sus archivos.
        public void Reiniciar() => (Inventario, Despachador) = Arrancar();

        private (InventarioLocal, DespachadorInventario) Arrancar()
        {
            RutasArchivosInventario rutas = RutasArchivosInventario.EnDirectorio(_carpeta, SedeId);
            InventarioLocal inventario = new CargadorInventario().Cargar(rutas, new[] { _remota }).Inventario;
            DespachadorInventario despachador = new DespachadorInventario(SedeId);
            despachador.Registrar(new ManejadorComandosStock(SedeId, new ProveedorStock(inventario)));
            return (inventario, despachador);
        }

        public (int Existencia, int Reservada) Cantidades()
        {
            Assert.True(Inventario.BuscarStock("CAF", out StockLocal? stock));
            return (stock.Existencia, stock.Reservada);
        }

        public EstadoReserva? EstadoLote(string pedidoId) =>
            Inventario.BuscarLote(pedidoId, out LoteReserva? lote) ? lote.Estado : null;
    }

    private sealed class SinPublicador : IPublicadorMensajes
    {
        public Task PublicarAsync(string claveRuta, Sobre sobre, CancellationToken cancelacion = default) =>
            throw new InvalidOperationException("No se publica en RabbitMQ.");
    }

    // ───────────── Transporte con fallas ─────────────

    /// Entrega cada comando al despachador de la sede, como haría el HTTP o el consumidor RabbitMQ.
    /// Permite perder la respuesta DESPUÉS de aplicar el comando, o no entregarlo en absoluto (sede caída).
    private sealed class TransporteStock : IClienteStockPedidos
    {
        private readonly SedeReal[] _sedes;
        private readonly ClienteInventario _cliente = new ClienteInventario(SJ, new SinPublicador());
        private (string Sede, string Tipo, int Veces)[] _perderRespuesta = Array.Empty<(string, string, int)>();
        private (string Sede, string Tipo, int Veces)[] _sedeCaida = Array.Empty<(string, string, int)>();
        private (string Sede, string Tipo, Action Accion)[] _antes = Array.Empty<(string, string, Action)>();
        private string[] _llamadas = Array.Empty<string>();

        public TransporteStock(params SedeReal[] sedes) { _sedes = sedes; }

        /// El comando se aplica en la sede pero la respuesta nunca llega a Pedidos.
        public void PerderRespuesta(string sede, string tipo, int veces = 1) =>
            _perderRespuesta = Anadir(_perderRespuesta, (sede, tipo, veces));

        /// El comando no llega a la sede (no cambia nada allí) y Pedidos no recibe respuesta.
        public void SedeCaida(string sede, string tipo, int veces = int.MaxValue) =>
            _sedeCaida = Anadir(_sedeCaida, (sede, tipo, veces));

        public void LevantarSede(string sede)
        {
            for (int i = 0; i < _sedeCaida.Length; i++) if (_sedeCaida[i].Sede == sede) _sedeCaida[i].Veces = 0;
        }

        /// Ejecuta algo justo antes de que la sede aplique un comando (por ejemplo, un cambio concurrente en esa sede).
        public void Antes(string sede, string tipo, Action accion) => _antes = Anadir(_antes, (sede, tipo, accion));

        public string[] Llamadas => _llamadas;

        public int Contar(string sede, string tipo)
        {
            int n = 0;
            foreach (string l in _llamadas) if (l.StartsWith(tipo + ":" + sede + ":")) n++;
            return n;
        }

        public Task<ResultadoStock> ReservarAsync(string pedidoId, string proveedora, LineaReserva[] lineas, CancellationToken ct = default) =>
            Enviar(proveedora, TiposComandoStock.Reservar, pedidoId, _cliente.CrearReservar(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId, lineas));

        public Task<ResultadoStock> ConfirmarAsync(string pedidoId, string proveedora, CancellationToken ct = default) =>
            Enviar(proveedora, TiposComandoStock.Confirmar, pedidoId, _cliente.CrearConfirmar(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId));

        public Task<ResultadoStock> LiberarAsync(string pedidoId, string proveedora, CancellationToken ct = default) =>
            Enviar(proveedora, TiposComandoStock.Liberar, pedidoId, _cliente.CrearLiberar(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId));

        public Task<ResultadoStock> RevertirAsync(string pedidoId, string proveedora, CancellationToken ct = default) =>
            Enviar(proveedora, TiposComandoStock.Revertir, pedidoId, _cliente.CrearRevertir(ClienteInventario.NuevoMensajeId(), proveedora, pedidoId));

        private Task<ResultadoStock> Enviar(string sede, string tipo, string pedidoId, Sobre comando)
        {
            _llamadas = Anadir(_llamadas, tipo + ":" + sede + ":" + pedidoId);

            for (int i = 0; i < _sedeCaida.Length; i++)
            {
                if (_sedeCaida[i].Sede == sede && _sedeCaida[i].Tipo == tipo && _sedeCaida[i].Veces > 0)
                {
                    _sedeCaida[i].Veces--;
                    throw new InvalidOperationException("Sede " + sede + " caída (simulado).");
                }
            }
            for (int i = 0; i < _antes.Length; i++)
            {
                if (_antes[i].Sede == sede && _antes[i].Tipo == tipo) _antes[i].Accion();
            }

            SedeReal real = Buscar(sede);
            ResultadoDespacho despacho = real.Despachador.Despachar(comando);
            Assert.Equal(AccionConsumo.Acusar, despacho.Accion);
            Assert.True(ClienteInventario.TryLeerResultado(despacho.Salidas[0].Sobre, out ResultadoStock? resultado, out string motivo), motivo);

            for (int i = 0; i < _perderRespuesta.Length; i++)
            {
                if (_perderRespuesta[i].Sede == sede && _perderRespuesta[i].Tipo == tipo && _perderRespuesta[i].Veces > 0)
                {
                    _perderRespuesta[i].Veces--;
                    throw new InvalidOperationException("Se perdió la respuesta de " + sede + " (simulado).");
                }
            }
            return Task.FromResult(resultado!);
        }

        private SedeReal Buscar(string sede)
        {
            foreach (SedeReal s in _sedes) if (s.SedeId == sede) return s;
            throw new InvalidOperationException("Sede desconocida " + sede);
        }

        private static T[] Anadir<T>(T[] origen, T nuevo)
        {
            T[] mayor = new T[origen.Length + 1];
            Array.Copy(origen, mayor, origen.Length);
            mayor[origen.Length] = nuevo;
            return mayor;
        }
    }

    /// Repositorio real (archivo JSON) que puede «matar el proceso» en el guardado número N.
    private sealed class RepositorioQueCae : IRepositorioPedidos
    {
        private readonly RepositorioPedidosJson _real;
        public int CaerEnGuardado = int.MaxValue;
        public int Guardados;

        public RepositorioQueCae(string ruta) { _real = new RepositorioPedidosJson(ruta); }

        public Task<Pedido[]> CargarAsync(CancellationToken ct = default) => _real.CargarAsync(ct);

        public Task GuardarAsync(Pedido[] pedidos, CancellationToken ct = default)
        {
            Guardados++;
            if (Guardados >= CaerEnGuardado) throw new IOException("El proceso se detuvo (simulado).");
            return _real.GuardarAsync(pedidos, ct);
        }
    }

    // ───────────── Entorno ─────────────

    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "convitec-cancelacion-" + Guid.NewGuid().ToString("N"));
    private readonly SedeReal _sj;
    private readonly SedeReal _lib;
    private readonly string _archivoPedidos;
    private readonly VentasFalso _ventas = new VentasFalso();

    public CancelacionMultisedeTests()
    {
        Directory.CreateDirectory(_raiz);
        _sj = new SedeReal(_raiz, SJ, 5);
        _lib = new SedeReal(_raiz, LIB, 2);
        _archivoPedidos = Path.Combine(_raiz, "pedidos.json");
    }

    public void Dispose()
    {
        try { Directory.Delete(_raiz, true); } catch (IOException) { }
    }

    private ServicioPedidos NuevoServicio(IClienteStockPedidos stock, IRepositorioPedidos? repo = null)
    {
        CatalogoFalso catalogo = new CatalogoFalso
        {
            Productos = new[] { CatalogoFalso.Producto("CAF", "Café", PrecioCafe, (SJ, 5), (LIB, 2)) }
        };
        return new ServicioPedidos(SJ, repo ?? new RepositorioPedidosJson(_archivoPedidos), stock, new RutasFalso(), catalogo,
            _ventas, () => new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-6)));
    }

    private static LineaSolicitada[] SieteCafes() =>
        new[] { new LineaSolicitada { ProductoId = "CAF", Cantidad = 7 } };

    private void AfirmarInventariosOriginales(string pedidoId)
    {
        Assert.Equal((5, 0), _sj.Cantidades());
        Assert.Equal((2, 0), _lib.Cantidades());
        Assert.NotEqual(EstadoReserva.Reservada, _sj.EstadoLote(pedidoId));
        Assert.NotEqual(EstadoReserva.Confirmada, _sj.EstadoLote(pedidoId));
        Assert.NotEqual(EstadoReserva.Reservada, _lib.EstadoLote(pedidoId));
        Assert.NotEqual(EstadoReserva.Confirmada, _lib.EstadoLote(pedidoId));
    }

    // ───────────── Pruebas de aceptación ─────────────

    [Fact]
    public async Task PedidoExitosoRepartidoEntreDosSedes_DescuentaExactamenteUnaVez()
    {
        TransporteStock transporte = new TransporteStock(_sj, _lib);
        ServicioPedidos servicio = NuevoServicio(transporte);
        string solicitud = Guid.NewGuid().ToString();

        (Pedido pedido, _) = await servicio.CrearPedidoAsync(solicitud, "HER", SieteCafes());
        (Pedido repetido, bool existente) = await servicio.CrearPedidoAsync(solicitud, "HER", SieteCafes());
        await servicio.RecuperarAsync();
        await servicio.ReintentarCancelacionesAsync();

        Assert.Equal(EstadoPedido.PendienteDespacho, pedido.Estado);
        Assert.True(existente);
        Assert.Equal(pedido.PedidoId, repetido.PedidoId);
        Assert.Equal((0, 0), _sj.Cantidades());
        Assert.Equal((0, 0), _lib.Cantidades());
        Assert.Equal(EstadoReserva.Confirmada, _sj.EstadoLote(pedido.PedidoId));
        Assert.Equal(EstadoReserva.Confirmada, _lib.EstadoLote(pedido.PedidoId));
        Assert.Equal(1, transporte.Contar(SJ, "stock.confirmar"));
        Assert.Equal(1, transporte.Contar(LIB, "stock.confirmar"));
        Assert.Equal(0, transporte.Contar(SJ, "stock.revertir") + transporte.Contar(LIB, "stock.revertir"));
    }

    [Fact]
    public async Task SanJoseConfirmaCinco_LiberiaRechazaLaConfirmacion_ElPedidoSeCancelaYLosInventariosVuelven()
    {
        TransporteStock transporte = new TransporteStock(_sj, _lib);
        // Un rechazo real: justo antes de confirmar, Liberia pierde su reserva (queda liberada), así que su
        // Inventario responde ESTADO_INCOMPATIBLE a la confirmación.
        transporte.Antes(LIB, "stock.confirmar", () => new ProveedorStock(_lib.Inventario).Liberar(
            new SolicitudDecision(Guid.NewGuid().ToString(), SJ, ObtenerPedidoId())));
        ServicioPedidos servicio = NuevoServicio(transporte);

        (Pedido pedido, _) = await servicio.CrearPedidoAsync(Guid.NewGuid().ToString(), "HER", SieteCafes());

        Assert.Equal(EstadoPedido.Cancelado, pedido.Estado);
        Assert.Equal(CodigosMotivo.ConfirmacionFallida, pedido.MotivoCodigo);
        Assert.Equal(1, transporte.Contar(SJ, "stock.confirmar"));
        AfirmarInventariosOriginales(pedido.PedidoId);
        Assert.Equal(EstadoReserva.Devuelta, _sj.EstadoLote(pedido.PedidoId));
        Assert.Equal(EstadoReserva.Liberada, _lib.EstadoLote(pedido.PedidoId));
        Assert.All(pedido.Progreso, g => Assert.Equal(FaseSede.Conciliada, g.Fase));
        Assert.Empty(_ventas.Recibidos);
        Assert.Equal(0, _ventas.Intentos);
    }

    // El primer pedido que se crea en esta prueba es el único: su id se lee del archivo de pedidos ya guardado.
    private string ObtenerPedidoId()
    {
        Pedido[] guardados = new RepositorioPedidosJson(_archivoPedidos).CargarAsync().GetAwaiter().GetResult();
        return guardados[0].PedidoId;
    }

    [Fact]
    public async Task LiberiaAplicaLaConfirmacionPeroSePierdeLaRespuesta_SeRevierteLoQueSiDescontoYSeCancela()
    {
        TransporteStock transporte = new TransporteStock(_sj, _lib);
        transporte.PerderRespuesta(LIB, "stock.confirmar");
        ServicioPedidos servicio = NuevoServicio(transporte);

        (Pedido pedido, _) = await servicio.CrearPedidoAsync(Guid.NewGuid().ToString(), "HER", SieteCafes());

        Assert.Equal(EstadoPedido.Cancelado, pedido.Estado);
        Assert.Equal(CodigosMotivo.ConfirmacionFallida, pedido.MotivoCodigo);
        AfirmarInventariosOriginales(pedido.PedidoId);
        // Liberia SÍ había descontado: su lote quedó DEVUELTO, no solo liberado.
        Assert.Equal(EstadoReserva.Devuelta, _lib.EstadoLote(pedido.PedidoId));
        Assert.Equal(EstadoReserva.Devuelta, _sj.EstadoLote(pedido.PedidoId));
        Assert.Equal(1, transporte.Contar(LIB, "stock.confirmar"));
        Assert.Equal(1, transporte.Contar(SJ, "stock.revertir"));
        Assert.Equal(1, transporte.Contar(LIB, "stock.revertir"));
        Assert.Empty(_ventas.Recibidos);
    }

    [Fact]
    public async Task SiLiberiaNoRespondeLaReversion_ElPedidoNoSeDaPorCanceladoHastaConciliar()
    {
        TransporteStock transporte = new TransporteStock(_sj, _lib);
        transporte.PerderRespuesta(LIB, "stock.confirmar");
        transporte.SedeCaida(LIB, "stock.revertir");
        ServicioPedidos servicio = NuevoServicio(transporte);

        (Pedido pedido, _) = await servicio.CrearPedidoAsync(Guid.NewGuid().ToString(), "HER", SieteCafes());

        // San José ya quedó conciliada; Liberia sigue con el descuento aplicado y el pedido lo refleja.
        Assert.Equal(EstadoPedido.Cancelando, pedido.Estado);
        Assert.Equal((5, 0), _sj.Cantidades());
        Assert.Equal((0, 0), _lib.Cantidades());
        Assert.Equal(FaseSede.Conciliada, FaseDe(pedido, SJ));
        Assert.Equal(FaseSede.ConfirmacionEnviada, FaseDe(pedido, LIB));

        // La tarea de fondo reintenta y la sede sigue caída: no cambia nada y no se repite la devolución de San José.
        await servicio.ReintentarCancelacionesAsync();
        Assert.Equal(EstadoPedido.Cancelando, (await servicio.ObtenerAsync(pedido.PedidoId)).Estado);

        transporte.LevantarSede(LIB);
        await servicio.ReintentarCancelacionesAsync();

        Pedido final = await servicio.ObtenerAsync(pedido.PedidoId);
        Assert.Equal(EstadoPedido.Cancelado, final.Estado);
        AfirmarInventariosOriginales(pedido.PedidoId);
        Assert.Equal(1, transporte.Contar(SJ, "stock.revertir"));
        Assert.Equal(EstadoReserva.Devuelta, _lib.EstadoLote(pedido.PedidoId));
    }

    [Fact]
    public async Task ReinicioDuranteLaRecuperacion_ContinuaSinDevolverDosVecesYConciliaLosInventarios()
    {
        TransporteStock antes = new TransporteStock(_sj, _lib);
        antes.PerderRespuesta(LIB, "stock.confirmar");
        antes.SedeCaida(LIB, "stock.revertir");
        ServicioPedidos primero = NuevoServicio(antes);
        (Pedido pedido, _) = await primero.CrearPedidoAsync(Guid.NewGuid().ToString(), "HER", SieteCafes());
        Assert.Equal(EstadoPedido.Cancelando, pedido.Estado);
        Assert.Equal((5, 0), _sj.Cantidades());
        Assert.Equal((0, 0), _lib.Cantidades());

        // Se reinicia todo: Pedidos (solo conserva su archivo) y los dos Inventarios (solo conservan sus archivos).
        _sj.Reiniciar();
        _lib.Reiniciar();
        TransporteStock despues = new TransporteStock(_sj, _lib);
        ServicioPedidos reiniciado = NuevoServicio(despues);
        await reiniciado.InicializarAsync();
        Pedido cargado = await reiniciado.ObtenerAsync(pedido.PedidoId);
        Assert.Equal(EstadoPedido.Cancelando, cargado.Estado);
        Assert.Equal(FaseSede.Conciliada, FaseDe(cargado, SJ));

        await reiniciado.RecuperarAsync();
        await reiniciado.RecuperarAsync();            // repetirla no cambia nada
        await reiniciado.ReintentarCancelacionesAsync();

        Pedido final = await reiniciado.ObtenerAsync(pedido.PedidoId);
        Assert.Equal(EstadoPedido.Cancelado, final.Estado);
        Assert.Equal(CodigosMotivo.ConfirmacionFallida, final.MotivoCodigo);
        AfirmarInventariosOriginales(pedido.PedidoId);
        Assert.Equal(0, despues.Contar(SJ, "stock.revertir"));   // San José ya estaba conciliada: no se le pide otra vez
        Assert.Equal(1, despues.Contar(LIB, "stock.revertir"));
        Assert.Equal(EstadoReserva.Devuelta, _lib.EstadoLote(pedido.PedidoId));
        Assert.Empty(_ventas.Recibidos);
    }

    [Fact]
    public async Task ElProcesoPuedeCaerEnCualquierGuardado_ElResultadoFinalSiempreEsConsistente()
    {
        // Barrido: se mata el proceso de Pedidos en cada guardado posible de un pedido cuya confirmación en Liberia se
        // aplica pero pierde su respuesta. Tras reiniciar y recuperar, el pedido debe quedar CANCELADO con los dos
        // inventarios intactos, o confirmado con cada sede descontada exactamente una vez. Nunca algo intermedio.
        int caidas = 0;
        for (int corte = 1; corte < 60; corte++)
        {
            using EscenarioBarrido entorno = new EscenarioBarrido(this, corte);
            bool cayo = await entorno.CorrerHastaCaerAsync();
            if (!cayo) break;
            caidas++;
            await entorno.ReiniciarYRecuperarAsync();
            entorno.AfirmarConsistente(corte);
        }
        // 13 guardados en total: alta del pedido, 2 por sede al reservar, CONFIRMANDO, 2 en San José y 1 en Liberia al confirmar
        // (la respuesta de Liberia se pierde), CANCELANDO, 2 conciliaciones y CANCELADO.
        Assert.Equal(13, caidas);
    }

    private sealed class EscenarioBarrido : IDisposable
    {
        private readonly CancelacionMultisedeTests _prueba;
        private readonly int _corte;
        private readonly string _raiz;
        private readonly SedeReal _sj;
        private readonly SedeReal _lib;
        private readonly TransporteStock _transporte;
        private readonly string _archivo;
        private string _pedidoId = string.Empty;

        public EscenarioBarrido(CancelacionMultisedeTests prueba, int corte)
        {
            _prueba = prueba;
            _corte = corte;
            _raiz = Path.Combine(prueba._raiz, "barrido-" + corte);
            Directory.CreateDirectory(_raiz);
            _sj = new SedeReal(_raiz, SJ, 5);
            _lib = new SedeReal(_raiz, LIB, 2);
            _archivo = Path.Combine(_raiz, "pedidos.json");
            _transporte = new TransporteStock(_sj, _lib);
            _transporte.PerderRespuesta(LIB, "stock.confirmar");
        }

        public async Task<bool> CorrerHastaCaerAsync()
        {
            RepositorioQueCae repo = new RepositorioQueCae(_archivo) { CaerEnGuardado = _corte };
            ServicioPedidos servicio = Crear(repo);
            try
            {
                (Pedido p, _) = await servicio.CrearPedidoAsync(Guid.NewGuid().ToString(), "HER", SieteCafes());
                _pedidoId = p.PedidoId;
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        public async Task ReiniciarYRecuperarAsync()
        {
            _sj.Reiniciar();
            _lib.Reiniciar();
            ServicioPedidos servicio = Crear(new RepositorioPedidosJson(_archivo));
            await servicio.InicializarAsync();
            await servicio.RecuperarAsync();
            await servicio.ReintentarCancelacionesAsync();
            Pedido[] todos = await servicio.ObtenerHistorialAsync();
            _pedidoId = todos.Length == 0 ? string.Empty : todos[0].PedidoId;
            _estado = todos.Length == 0 ? (EstadoPedido?)null : todos[0].Estado;
        }

        private EstadoPedido? _estado;

        private ServicioPedidos Crear(IRepositorioPedidos repo)
        {
            CatalogoFalso catalogo = new CatalogoFalso
            {
                Productos = new[] { CatalogoFalso.Producto("CAF", "Café", PrecioCafe, (SJ, 5), (LIB, 2)) }
            };
            return new ServicioPedidos(SJ, repo, _transporte, new RutasFalso(), catalogo, _prueba._ventas,
                () => new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-6)));
        }

        public void AfirmarConsistente(int corte)
        {
            string donde = " (caída en el guardado " + corte + ")";
            if (_estado == null)
            {
                // El proceso cayó antes de guardar el pedido: no se le pidió nada a ninguna sede.
                Assert.True((5, 0) == _sj.Cantidades() && (2, 0) == _lib.Cantidades(), "Sin pedido, el stock debía estar intacto" + donde);
                return;
            }
            if (_estado == EstadoPedido.Cancelado)
            {
                Assert.True((5, 0) == _sj.Cantidades(), "San José no volvió a 5" + donde + ": " + _sj.Cantidades());
                Assert.True((2, 0) == _lib.Cantidades(), "Liberia no volvió a 2" + donde + ": " + _lib.Cantidades());
            }
            else
            {
                Assert.True(_estado == EstadoPedido.PendienteDespacho, "Estado intermedio " + _estado + donde);
                Assert.True((0, 0) == _sj.Cantidades(), "San José debía quedar en 0" + donde + ": " + _sj.Cantidades());
                Assert.True((0, 0) == _lib.Cantidades(), "Liberia debía quedar en 0" + donde + ": " + _lib.Cantidades());
            }
        }

        public void Dispose() { }
    }

    private static FaseSede FaseDe(Pedido pedido, string sede)
    {
        foreach (ProgresoSede g in pedido.Progreso) if (g.SedeId == sede) return g.Fase;
        throw new InvalidOperationException("Sin progreso para " + sede);
    }
}
