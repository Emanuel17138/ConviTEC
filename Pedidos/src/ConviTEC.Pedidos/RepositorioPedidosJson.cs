using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC.Pedidos;

public interface IRepositorioPedidos
{
    Task<Pedido[]> CargarAsync(CancellationToken ct = default);
    Task GuardarAsync(Pedido[] pedidos, CancellationToken ct = default);
}

/// Persistencia local en JSON. Usa arreglos; no depende de listas ni de un gestor de BD. Cada guardado escribe el
/// archivo completo en un temporal, fuerza el contenido a disco y lo renombra sobre el definitivo: un corte a
/// mitad de escritura deja intacto el estado anterior. Los estados se guardan como texto.
public sealed class RepositorioPedidosJson : IRepositorioPedidos
{
    private readonly string _ruta;
    private readonly JsonSerializerOptions _opciones = new JsonSerializerOptions
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public RepositorioPedidosJson(string ruta)
    {
        if (string.IsNullOrWhiteSpace(ruta)) throw new ArgumentException("La ruta es obligatoria.", nameof(ruta));
        _ruta = ruta;
    }

    public async Task<Pedido[]> CargarAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_ruta)) return Array.Empty<Pedido>();
        string json = await File.ReadAllTextAsync(_ruta, ct);
        try
        {
            return JsonSerializer.Deserialize<Pedido[]>(json, _opciones)
                ?? throw new InvalidDataException("El archivo de pedidos no contiene un arreglo.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("El archivo de pedidos '" + _ruta + "' está dañado: " + e.Message, e);
        }
    }

    public async Task GuardarAsync(Pedido[] pedidos, CancellationToken ct = default)
    {
        string? carpeta = Path.GetDirectoryName(Path.GetFullPath(_ruta));
        if (!string.IsNullOrEmpty(carpeta)) Directory.CreateDirectory(carpeta);
        string temporal = _ruta + ".tmp";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(pedidos, _opciones);
        await using (FileStream archivo = new FileStream(temporal, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await archivo.WriteAsync(bytes, ct);
            archivo.Flush(true);
        }
        File.Move(temporal, _ruta, true);
    }
}
