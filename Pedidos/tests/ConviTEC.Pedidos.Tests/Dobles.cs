using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ConviTEC.Inventario.Dominio;

namespace ConviTEC.Pedidos.Tests;

/// Repositorio en memoria; puede simular un guardado fallido.
internal sealed class RepositorioMemoria : IRepositorioPedidos
{
    public Pedido[] Guardado = Array.Empty<Pedido>();
    public int Guardados;

    public Task<Pedido[]> CargarAsync(CancellationToken ct = default) => Task.FromResult(Guardado);

    public Task GuardarAsync(Pedido[] pedidos, CancellationToken ct = default)
    {
        Guardado = pedidos;
        Guardados++;
        return Task.CompletedTask;
    }
}

/// Catálogo fijo: nombre, precio y disponible por sede. Puede simular que Inventario no responde.
internal sealed class CatalogoFalso : IConsultaCatalogoPedidos
{
    public bool Caido;
    public ProductoCatalogo[] Productos = Array.Empty<ProductoCatalogo>();

    public static ProductoCatalogo Producto(string id, string nombre, long precio, params (string Sede, int Disponible)[] ofertas)
    {
        OfertaCatalogo[] lista = new OfertaCatalogo[ofertas.Length];
        for (int i = 0; i < lista.Length; i++) lista[i] = new OfertaCatalogo { SedeId = ofertas[i].Sede, Disponible = ofertas[i].Disponible };
        return new ProductoCatalogo { ProductoId = id, Nombre = nombre, PrecioUnitarioCentimos = precio, Ofertas = lista };
    }

    public Task<ProductoCatalogo[]> ConsultarAsync(CancellationToken ct = default)
    {
        if (Caido) throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.InventarioNoDisponible, "Inventario caído.");
        return Task.FromResult(Productos);
    }
}

internal sealed class RutasFalso : IClienteRutasPedido
{
    public bool Alcanzable = true;
    public bool Caido;
    public int Consultas;

    public Task<bool> ExisteRutaAsync(string origenSedeId, string destinoId, CancellationToken ct = default)
    {
        Consultas++;
        if (Caido) throw new ErrorPedidos(TipoError.DependenciaNoDisponible, CodigosMotivo.RutasNoDisponible, "Rutas caído.");
        return Task.FromResult(Alcanzable);
    }
}

/// Ventas: guarda cada pedidoId recibido y permite simular caída o rechazo definitivo.
internal sealed class VentasFalso : IPuertoVentasPedidos
{
    public ResultadoEnvioVenta Respuesta = ResultadoEnvioVenta.Enviada;
    public readonly List<Pedido> Recibidos = new List<Pedido>();
    public int Intentos;

    public Task<(ResultadoEnvioVenta Resultado, string Mensaje)> EnviarAsync(Pedido pedido, CancellationToken ct = default)
    {
        Intentos++;
        if (Respuesta == ResultadoEnvioVenta.Enviada) Recibidos.Add(pedido);
        return Task.FromResult((Respuesta, Respuesta == ResultadoEnvioVenta.Enviada ? string.Empty : "simulado"));
    }
}

/// Stock de las sedes con las reglas del contrato: reservar, confirmar y liberar con resultado por comando.
internal sealed class StockFalso : IClienteStockPedidos
{
    public readonly List<string> Llamadas = new List<string>();
    public readonly HashSet<string> RechazaReserva = new HashSet<string>();
    public readonly HashSet<string> SinRespuestaAlReservar = new HashSet<string>();
    public readonly HashSet<string> RechazaConfirmar = new HashSet<string>();
    public readonly HashSet<string> FallaLiberar = new HashSet<string>();
    public readonly HashSet<string> FallaRevertir = new HashSet<string>();
    public readonly HashSet<string> RechazaRevertir = new HashSet<string>();

    private static ResultadoStock Resultado(string pedido, string operacion, EstadoReserva estado, string codigo = "OK", string mensaje = "ok") =>
        new ResultadoStock(pedido, operacion, estado, codigo, mensaje);

    public Task<ResultadoStock> ReservarAsync(string pedidoId, string proveedora, LineaReserva[] lineas, CancellationToken ct = default)
    {
        Llamadas.Add("reservar:" + proveedora + ":" + pedidoId);
        if (SinRespuestaAlReservar.Contains(proveedora)) throw new InvalidOperationException("Sin respuesta (simulado).");
        if (RechazaReserva.Contains(proveedora))
            return Task.FromResult(Resultado(pedidoId, "reservar", EstadoReserva.Rechazada, CodigosResultado.StockInsuficiente, "Stock insuficiente."));
        return Task.FromResult(Resultado(pedidoId, "reservar", EstadoReserva.Reservada));
    }

    public Task<ResultadoStock> ConfirmarAsync(string pedidoId, string proveedora, CancellationToken ct = default)
    {
        Llamadas.Add("confirmar:" + proveedora + ":" + pedidoId);
        if (RechazaConfirmar.Contains(proveedora))
            return Task.FromResult(Resultado(pedidoId, "confirmar", EstadoReserva.Rechazada, CodigosResultado.EstadoIncompatible, "No se puede confirmar."));
        return Task.FromResult(Resultado(pedidoId, "confirmar", EstadoReserva.Confirmada));
    }

    public Task<ResultadoStock> LiberarAsync(string pedidoId, string proveedora, CancellationToken ct = default)
    {
        Llamadas.Add("liberar:" + proveedora + ":" + pedidoId);
        if (FallaLiberar.Contains(proveedora)) throw new InvalidOperationException("Sin respuesta (simulado).");
        return Task.FromResult(Resultado(pedidoId, "liberar", EstadoReserva.Liberada));
    }

    public Task<ResultadoStock> RevertirAsync(string pedidoId, string proveedora, CancellationToken ct = default)
    {
        Llamadas.Add("revertir:" + proveedora + ":" + pedidoId);
        if (FallaRevertir.Contains(proveedora)) throw new InvalidOperationException("Sin respuesta (simulado).");
        if (RechazaRevertir.Contains(proveedora))
            return Task.FromResult(Resultado(pedidoId, "revertir", EstadoReserva.Confirmada, CodigosResultado.EstadoIncompatible, "No se puede revertir."));
        return Task.FromResult(Resultado(pedidoId, "revertir", EstadoReserva.Liberada));
    }

    public int Contar(string operacion)
    {
        int n = 0;
        foreach (string llamada in Llamadas) if (llamada.StartsWith(operacion + ":")) n++;
        return n;
    }
}

/// Todo el entorno de un servicio de pedidos de la sede SEDE_SJ con dobles de los demás módulos.
internal sealed class Entorno
{
    public const string Sede = "SEDE_SJ";
    public const string Destino = "HER";

    public RepositorioMemoria Repo = new RepositorioMemoria();
    public CatalogoFalso Catalogo = new CatalogoFalso();
    public RutasFalso Rutas = new RutasFalso();
    public VentasFalso Ventas = new VentasFalso();
    public StockFalso Stock = new StockFalso();
    public DateTimeOffset Ahora = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.FromHours(-6));
    public ServicioPedidos Servicio;

    public Entorno()
    {
        Catalogo.Productos = new[]
        {
            CatalogoFalso.Producto("CAF", "Café", 300000, (Sede, 5), ("SEDE_LIB", 4)),
            CatalogoFalso.Producto("PAN", "Pan", 50000, (Sede, 10)),
        };
        Servicio = Crear();
    }

    public ServicioPedidos Crear() => new ServicioPedidos(Sede, Repo, Stock, Rutas, Catalogo, Ventas, () => Ahora);

    public static LineaSolicitada[] Lineas(params (string Producto, int Cantidad)[] datos)
    {
        LineaSolicitada[] lineas = new LineaSolicitada[datos.Length];
        for (int i = 0; i < lineas.Length; i++) lineas[i] = new LineaSolicitada { ProductoId = datos[i].Producto, Cantidad = datos[i].Cantidad };
        return lineas;
    }

    public static string NuevaSolicitud() => Guid.NewGuid().ToString();

    public async Task<Pedido> CrearAsync(params (string Producto, int Cantidad)[] datos)
    {
        (Pedido pedido, _) = await Servicio.CrearPedidoAsync(NuevaSolicitud(), Destino, Lineas(datos));
        return pedido;
    }
}
