using System;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;
using ConviTEC.Inventario.Mensajeria;
using ConviTEC.Inventario.Rabbit;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ConviTEC.Pedidos;

public interface IClienteStockPedidos
{
    Task<ResultadoStock> ReservarAsync(string pedidoId, string proveedora, LineaReserva[] lineas, CancellationToken ct = default);
    Task<ResultadoStock> ConfirmarAsync(string pedidoId, string proveedora, CancellationToken ct = default);
    Task<ResultadoStock> LiberarAsync(string pedidoId, string proveedora, CancellationToken ct = default);
}

/// Publica comandos con el contrato de Inventario y consume stock.resultado en pedidos.<sede>.
/// Los IDs de comando se reutilizan durante los reintentos de publicación.
public sealed class ClienteStockPedidosRabbit : IClienteStockPedidos, IAsyncDisposable
{
    private sealed class Espera
    {
        public string CorrelacionId = string.Empty;
        public TaskCompletionSource<ResultadoStock> Tcs = new TaskCompletionSource<ResultadoStock>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly string _sede;
    private readonly ClienteInventario _cliente;
    private readonly PublicadorRabbit _publicador;
    private readonly ConexionRabbit _conexion;
    private readonly IConnection _conexionConsumo;
    private IChannel? _canal;
    private Espera[] _esperas = Array.Empty<Espera>();
    private readonly object _candado = new object();

    private ClienteStockPedidosRabbit(string sede, ConexionRabbit conexion, PublicadorRabbit publicador,
        IConnection conexionConsumo)
    {
        _sede = sede;
        _conexion = conexion;
        _publicador = publicador;
        _cliente = new ClienteInventario(sede, publicador);
        _conexionConsumo = conexionConsumo;
    }

    public static async Task<ClienteStockPedidosRabbit> CrearAsync(string sede, string rabbitUri,
        string[] sedes, CancellationToken ct = default)
    {
        ConexionRabbit conexion = await ConexionRabbit.ConectarAsync(rabbitUri, ct);
        await conexion.DeclararTopologiaAsync(sedes, ct);
        PublicadorRabbit publicador = new PublicadorRabbit(conexion);
        ConnectionFactory fabrica = new ConnectionFactory { Uri = new Uri(rabbitUri), AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true, ClientProvidedName = "convitec-pedidos-" + sede };
        IConnection conexionConsumo = await fabrica.CreateConnectionAsync(ct);
        ClienteStockPedidosRabbit cliente = new ClienteStockPedidosRabbit(sede, conexion, publicador, conexionConsumo);
        await cliente.IniciarConsumoAsync(ct);
        return cliente;
    }

    private async Task IniciarConsumoAsync(CancellationToken ct)
    {
        _canal = await _conexionConsumo.CreateChannelAsync(cancellationToken: ct);
        await _canal.BasicQosAsync(0, 1, false, ct);
        AsyncEventingBasicConsumer consumidor = new AsyncEventingBasicConsumer(_canal);
        consumidor.ReceivedAsync += async (_, entrega) =>
        {
            if (CodificadorSobre.TryDecodificar(entrega.Body.ToArray(), out Sobre? sobre, out _)
                && sobre != null && ClienteInventario.TryLeerResultado(sobre, out ResultadoStock? resultado, out _)
                && resultado != null)
            {
                Completar(sobre.CorrelacionId, resultado);
            }
            await _canal.BasicAckAsync(entrega.DeliveryTag, false, ct);
        };
        await _canal.BasicConsumeAsync(TopologiaConvitec.ColaPedidos(_sede), false, consumidor, ct);
    }

    public Task<ResultadoStock> ReservarAsync(string pedidoId, string proveedora, LineaReserva[] lineas, CancellationToken ct = default)
    {
        string id = ClienteInventario.NuevoMensajeId();
        return EjecutarAsync(_cliente.CrearReservar(id, proveedora, pedidoId, lineas), ct);
    }

    public Task<ResultadoStock> ConfirmarAsync(string pedidoId, string proveedora, CancellationToken ct = default)
    {
        string id = ClienteInventario.NuevoMensajeId();
        return EjecutarAsync(_cliente.CrearConfirmar(id, proveedora, pedidoId), ct);
    }

    public Task<ResultadoStock> LiberarAsync(string pedidoId, string proveedora, CancellationToken ct = default)
    {
        string id = ClienteInventario.NuevoMensajeId();
        return EjecutarAsync(_cliente.CrearLiberar(id, proveedora, pedidoId), ct);
    }

    private async Task<ResultadoStock> EjecutarAsync(Sobre comando, CancellationToken ct)
    {
        Espera espera = new Espera { CorrelacionId = comando.MensajeId };
        Agregar(espera);
        try
        {
            for (int intento = 0; intento < 3; intento++)
            {
                try { await _cliente.EnviarAsync(comando, ct); break; }
                catch (EnvioFallidoException) when (intento < 2) { await Task.Delay(300 * (intento + 1), ct); }
            }
            return await espera.Tcs.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        }
        finally { Quitar(espera.CorrelacionId); }
    }

    private void Agregar(Espera espera
    )
    {
        lock (_candado)
        {
            Espera[] nuevo = new Espera[_esperas.Length + 1];
            Array.Copy(_esperas, nuevo, _esperas.Length);
            nuevo[nuevo.Length - 1] = espera;
            _esperas = nuevo;
        }
    }

    private void Completar(string correlacion, ResultadoStock resultado)
    {
        lock (_candado)
            for (int i = 0; i < _esperas.Length; i++)
                if (_esperas[i].CorrelacionId == correlacion) { _esperas[i].Tcs.TrySetResult(resultado); return; }
    }

    private void Quitar(string correlacion)
    {
        lock (_candado)
        {
            int indice = -1;
            for (int i = 0; i < _esperas.Length; i++) if (_esperas[i].CorrelacionId == correlacion) { indice = i; break; }
            if (indice < 0) return;
            Espera[] nuevo = new Espera[_esperas.Length - 1];
            for (int i = 0, j = 0; i < _esperas.Length; i++) if (i != indice) nuevo[j++] = _esperas[i];
            _esperas = nuevo;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_canal != null) { await _canal.CloseAsync(); _canal.Dispose(); }
        await _conexionConsumo.CloseAsync();
        _conexionConsumo.Dispose();
        // PublicadorRabbit owns and closes ConexionRabbit. Dispose it once.
        await _publicador.DisposeAsync();
    }
}
