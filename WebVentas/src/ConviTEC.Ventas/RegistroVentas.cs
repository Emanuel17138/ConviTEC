using System;
using System.IO;
using System.Text.Json;

namespace ConviTEC.Ventas;

// Un archivo por pedido. El nombre definitivo actúa como clave durable de repetición.
public sealed class RegistroVentas : IPuertoVentas, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true
    };
    private readonly string sede;
    private readonly string directorio;
    private readonly object candado = new();
    private readonly Vector<VentaEntregada> ventas = new();
    private readonly FileStream escritor;

    public RegistroVentas(string sede, string directorio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sede);
        this.sede = sede;
        this.directorio = directorio;
        Directory.CreateDirectory(directorio);
        escritor = new FileStream(Path.Combine(directorio, "escritor.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            foreach (string archivo in Directory.EnumerateFiles(directorio, "*.json"))
            {
                using var entrada = File.OpenRead(archivo);
                var venta = JsonSerializer.Deserialize<VentaEntregada>(entrada, Json)
                    ?? throw new InvalidDataException("Archivo de venta vacío.");
                Validacion.Comprobar(venta, sede);
                if (Path.GetFileName(archivo) != Nombre(venta.PedidoId))
                    throw new InvalidDataException("El identificador de la venta difiere del archivo.");
                ventas.Agregar(venta);
            }
        }
        catch { escritor.Dispose(); throw; }
    }

    private static string Nombre(Guid id) => $"{id:D}.json";

    public AcuseVenta RegistrarVenta(VentaEntregada venta)
    {
        lock (candado)
        {
            ObjectDisposedException.ThrowIf(escritor.SafeFileHandle.IsClosed, this);
            Validacion.Comprobar(venta, sede);
            var nueva = Validacion.Copiar(venta);
            for (int i = 0; i < ventas.Cantidad; i++)
            {
                if (ventas[i].PedidoId != nueva.PedidoId) continue;
                if (!Validacion.Iguales(ventas[i], nueva))
                    throw new ErrorVenta("CLAVE_REUTILIZADA", "El pedido ya tiene una venta con datos diferentes.");
                return new(nueva.PedidoId);
            }
            string destino = Path.Combine(directorio, Nombre(nueva.PedidoId));
            string temporal = destino + ".tmp";
            using (var salida = new FileStream(temporal, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(salida, nueva, Json);
                salida.Flush(flushToDisk: true);
            }
            File.Move(temporal, destino);
            ventas.Agregar(nueva);
            return new(nueva.PedidoId);
        }
    }

    public VentaEntregada[] Instantanea()
    {
        lock (candado)
        {
            var copia = ventas.Copia();
            for (int i = 0; i < copia.Length; i++) copia[i] = Validacion.Copiar(copia[i]);
            return copia;
        }
    }

    public void Dispose() { lock (candado) escritor.Dispose(); }
}
