using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos;

public interface IRepositorioPedidos
{
    Task<Pedido[]> CargarAsync(CancellationToken ct = default);
    Task GuardarAsync(Pedido[] pedidos, CancellationToken ct = default);
}

/// Persistencia local en JSON. Usa arreglos; no depende de listas ni de un gestor de BD.
public sealed class RepositorioPedidosJson : IRepositorioPedidos
{
    private readonly string _ruta;
    private readonly JsonSerializerOptions _opciones = new JsonSerializerOptions { WriteIndented = true };

    public RepositorioPedidosJson(string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta)) throw new ArgumentException("La ruta es obligatoria.", nameof(ruta));
        _ruta = ruta;
    }

    public async Task<Pedido[]> CargarAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_ruta)) return Array.Empty<Pedido>();
        string json = await File.ReadAllTextAsync(_ruta, ct);
        return JsonSerializer.Deserialize<Pedido[]>(json, _opciones) ?? Array.Empty<Pedido>();
    }

    public async Task GuardarAsync(Pedido[] pedidos, CancellationToken ct = default)
    {
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
        if (!string.IsNullOrEmpty(carpeta)) Directory.CreateDirectory(carpeta);
        string temporal = _ruta + ".tmp";
        string json = JsonSerializer.Serialize(pedidos, _opciones);
        await File.WriteAllTextAsync(temporal, json, ct);
        File.Move(temporal, _ruta, true);
    }
}
