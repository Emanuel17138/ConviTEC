using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;

namespace ConviTEC.Pedidos;

public sealed class ServicioPedidos
{
    private sealed class GrupoProveedor
    {
        public string SedeId = string.Empty;
        public LineaPedido[] Lineas = Array.Empty<LineaPedido>();
        public bool Reservada;
        public bool Confirmada;
    }

    private readonly string _sede;
    private readonly IRepositorioPedidos _repo;
    private readonly IClienteStockPedidos _stock;
    private readonly IClienteRutasPedido _rutas;
    private Pedido[] _pedidos = Array.Empty<Pedido>();
    private readonly SemaphoreSlim _serial = new SemaphoreSlim(1, 1);

    public ServicioPedidos(string sede, IRepositorioPedidos repo, IClienteStockPedidos stock, IClienteRutasPedido rutas)
    {
        _sede = sede;
        _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        _stock = stock ?? throw new ArgumentNullException(nameof(stock));
        _rutas = rutas ?? throw new ArgumentNullException(nameof(rutas));
    }

    public async Task InicializarAsync(CancellationToken ct = default) => _pedidos = await _repo.CargarAsync(ct);

    public async Task<Pedido> CrearPedidoAsync(string destino, LineaPedido[] lineas, CancellationToken ct = default)
    {
        Validar(destino, lineas);
        await _serial.WaitAsync(ct);
        try
        {
            Pedido pedido = new Pedido { PedidoId = Guid.NewGuid().ToString(), SedeOrigenId = _sede,
                DestinoId = destino, FechaCreacion = DateTime.Now, Estado = EstadoPedido.EnProceso,
                Lineas = CopiarLineas(lineas), MensajeEstado = "Pedido en proceso." };
            AgregarPedido(pedido);
            await GuardarAsync(ct);

            GrupoProveedor[] grupos = AgruparPorProveedor(pedido.Lineas);
            for (int i = 0; i < grupos.Length; i++)
            {
                ResultadoStock r = await _stock.ReservarAsync(pedido.PedidoId, grupos[i].SedeId,
                    ConvertirLineas(grupos[i].Lineas), ct);
                if (r.Codigo != CodigosResultado.Ok || r.EstadoReserva != EstadoReserva.Reservada)
                {
                    bool liberacionCompleta = await LiberarReservasAsync(pedido, grupos, ct);
                    pedido.Estado = liberacionCompleta ? EstadoPedido.Cancelado : EstadoPedido.RequiereRevision;
                    pedido.MensajeEstado = "No se pudo reservar en " + grupos[i].SedeId + ": " + r.Mensaje
                        + (liberacionCompleta ? " Se liberaron las reservas previas." : " Falló alguna liberación; requiere revisión.");
                    await GuardarAsync(ct);
                    return pedido;
                }
                grupos[i].Reservada = true;
            }

            if (!await _rutas.ExisteRutaAsync(_sede, destino, ct))
            {
                bool liberacionCompleta = await LiberarReservasAsync(pedido, grupos, ct);
                pedido.Estado = liberacionCompleta ? EstadoPedido.Cancelado : EstadoPedido.RequiereRevision;
                pedido.MensajeEstado = "Destino inalcanzable desde la sede de origen."
                    + (liberacionCompleta ? " Se liberaron las reservas." : " Falló alguna liberación; requiere revisión.");
                await GuardarAsync(ct);
                return pedido;
            }

            for (int i = 0; i < grupos.Length; i++)
            {
                ResultadoStock r = await _stock.ConfirmarAsync(pedido.PedidoId, grupos[i].SedeId, ct);
                if (r.Codigo != CodigosResultado.Ok || r.EstadoReserva != EstadoReserva.Confirmada)
                {
                    // No se puede revertir una confirmación ya aplicada con stock.liberar.
                    for (int j = i; j < grupos.Length; j++)
                        if (grupos[j].Reservada) await IntentarLiberarAsync(pedido.PedidoId, grupos[j].SedeId, ct);
                    pedido.Estado = EstadoPedido.RequiereRevision;
                    pedido.MensajeEstado = "Falló una confirmación. Se requiere conciliación; puede existir descuento parcial.";
                    await GuardarAsync(ct);
                    return pedido;
                }
                grupos[i].Confirmada = true;
            }

            pedido.Estado = EstadoPedido.PendienteEntrega;
            pedido.MensajeEstado = "Pedido confirmado y pendiente de entrega.";
            await GuardarAsync(ct);
            return pedido;
        }
        finally { _serial.Release(); }
    }

    public Pedido[] ObtenerHistorial() => CopiarPedidos(_pedidos);
    public Pedido[] ObtenerPendientes()
    {
        Pedido[] salida = Array.Empty<Pedido>();
        for (int i = 0; i < _pedidos.Length; i++)
            if (_pedidos[i].Estado == EstadoPedido.PendienteEntrega) Agregar(ref salida, _pedidos[i]);
        return salida;
    }

    private async Task<bool> LiberarReservasAsync(Pedido pedido, GrupoProveedor[] grupos, CancellationToken ct)
    {
        bool todasLiberadas = true;
        for (int i = 0; i < grupos.Length; i++)
            if (grupos[i].Reservada && !grupos[i].Confirmada)
                if (!await IntentarLiberarAsync(pedido.PedidoId, grupos[i].SedeId, ct)) todasLiberadas = false;
        return todasLiberadas;
    }

    private async Task<bool> IntentarLiberarAsync(string pedidoId, string sede, CancellationToken ct)
    {
        try
        {
            ResultadoStock r = await _stock.LiberarAsync(pedidoId, sede, ct);
            return r.Codigo == CodigosResultado.Ok && r.EstadoReserva == EstadoReserva.Liberada;
        }
        catch (Exception) { return false; /* La conciliación debe reintentar la liberación. */ }
    }

    private async Task GuardarAsync(CancellationToken ct) => await _repo.GuardarAsync(_pedidos, ct);

    private void AgregarPedido(Pedido p) => Agregar(ref _pedidos, p);
    private static void Agregar(ref Pedido[] arreglo, Pedido p)
    {
        Pedido[] nuevo = new Pedido[arreglo.Length + 1];
        Array.Copy(arreglo, nuevo, arreglo.Length);
        nuevo[nuevo.Length - 1] = p;
        arreglo = nuevo;
    }

    private static GrupoProveedor[] AgruparPorProveedor(LineaPedido[] lineas)
    {
        GrupoProveedor[] grupos = Array.Empty<GrupoProveedor>();
        for (int i = 0; i < lineas.Length; i++)
        {
            int indice = -1;
            for (int j = 0; j < grupos.Length; j++) if (grupos[j].SedeId == lineas[i].ProveedoraSedeId) { indice = j; break; }
            if (indice < 0)
            {
                GrupoProveedor g = new GrupoProveedor { SedeId = lineas[i].ProveedoraSedeId };
                GrupoProveedor[] nuevo = new GrupoProveedor[grupos.Length + 1];
                Array.Copy(grupos, nuevo, grupos.Length); nuevo[nuevo.Length - 1] = g; grupos = nuevo; indice = grupos.Length - 1;
            }
            LineaPedido[] ls = new LineaPedido[grupos[indice].Lineas.Length + 1];
            Array.Copy(grupos[indice].Lineas, ls, grupos[indice].Lineas.Length); ls[ls.Length - 1] = lineas[i];
            grupos[indice].Lineas = ls;
        }
        return grupos;
    }

    private static LineaReserva[] ConvertirLineas(LineaPedido[] lineas)
    {
        LineaReserva[] salida = new LineaReserva[lineas.Length];
        for (int i = 0; i < lineas.Length; i++) salida[i] = new LineaReserva(lineas[i].ProductoId, lineas[i].Cantidad, lineas[i].PrecioUnitarioCentimos);
        return salida;
    }

    private static LineaPedido[] CopiarLineas(LineaPedido[] origen)
    {
        LineaPedido[] copia = new LineaPedido[origen.Length];
        for (int i = 0; i < origen.Length; i++) copia[i] = new LineaPedido { ProductoId = origen[i].ProductoId,
            Cantidad = origen[i].Cantidad, PrecioUnitarioCentimos = origen[i].PrecioUnitarioCentimos,
            ProveedoraSedeId = origen[i].ProveedoraSedeId };
        return copia;
    }

    private static Pedido[] CopiarPedidos(Pedido[] origen)
    {
        Pedido[] copia = new Pedido[origen.Length];
        for (int i = 0; i < origen.Length; i++) copia[i] = new Pedido { PedidoId = origen[i].PedidoId,
            SedeOrigenId = origen[i].SedeOrigenId, DestinoId = origen[i].DestinoId, FechaCreacion = origen[i].FechaCreacion,
            Estado = origen[i].Estado, Lineas = CopiarLineas(origen[i].Lineas), MensajeEstado = origen[i].MensajeEstado };
        return copia;
    }

    private static void Validar(string destino, LineaPedido[] lineas)
    {
        if (string.IsNullOrWhiteSpace(destino)) throw new ArgumentException("Debe indicar el destino.", nameof(destino));
        if (lineas == null || lineas.Length == 0) throw new ArgumentException("El pedido debe tener al menos un producto.", nameof(lineas));
        for (int i = 0; i < lineas.Length; i++)
        {
            if (lineas[i] == null || string.IsNullOrWhiteSpace(lineas[i].ProductoId) || string.IsNullOrWhiteSpace(lineas[i].ProveedoraSedeId))
                throw new ArgumentException("Cada línea debe incluir producto y sede proveedora.", nameof(lineas));
            if (lineas[i].Cantidad <= 0 || lineas[i].PrecioUnitarioCentimos < 0)
                throw new ArgumentException("Cantidad debe ser positiva y precio no negativo.", nameof(lineas));
        }
    }
}
