using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ConviTEC.Pedidos.Api;

/// Arma el backend de Pedidos de una sede. Los puertos hacia los demás módulos se registran con TryAdd: una prueba
/// puede registrar los suyos antes de llamar a <see cref="CrearAsync"/>.
///
/// Configuración (argumentos --clave valor o variables de entorno):
///   --sede / CONVITEC_SEDE            código de la sede (obligatorio).
///   --datos / CONVITEC_DATOS          raíz de datos; los pedidos quedan en &lt;datos&gt;/&lt;sede&gt;/pedidos.
///   --inventarios / CONVITEC_INVENTARIOS   SEDE=url,SEDE=url: Inventario de cada sede (la propia es obligatoria).
///   --rutas / CONVITEC_RUTAS          url de Rutas de la sede.
///   --ventas / CONVITEC_VENTAS        url de la web/Ventas de la sede.
///   --rabbitmq / CONVITEC_RABBITMQ    si se indica, el stock viaja por RabbitMQ en vez de HTTP.
///   --sedes / CONVITEC_SEDES          lista de sedes para declarar la topología en RabbitMQ.
///   CONVITEC_CLAVE_INTERNA            clave para Inventario (HTTP) y para aceptar a Rutas.
///   CONVITEC_CLAVE_ENTREGAS           clave con la que Ventas acepta las entregas.
public static class ServidorPedidos
{
    public const string EncabezadoInterno = "X-ConviTEC-Interno";

    private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    private static string? Valor(IConfiguration c, string clave, string entorno) =>
        c[clave] ?? Environment.GetEnvironmentVariable(entorno);

    public static async Task<WebApplication> CrearAsync(WebApplicationBuilder builder)
    {
        IConfiguration config = builder.Configuration;
        string? sede = Valor(config, "sede", "CONVITEC_SEDE");
        if (string.IsNullOrWhiteSpace(sede) || sede.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || sede is "." or "..")
            throw new ArgumentException("Indique un código de sede válido mediante --sede.");
        string raiz = Valor(config, "datos", "CONVITEC_DATOS") ?? "datos";
        string directorio = Path.Combine(raiz, sede, "pedidos");
        Directory.CreateDirectory(directorio);
        string? claveInterna = Valor(config, "CONVITEC_CLAVE_INTERNA", "CONVITEC_CLAVE_INTERNA");
        string claveEntregas = Valor(config, "CONVITEC_CLAVE_ENTREGAS", "CONVITEC_CLAVE_ENTREGAS") ?? string.Empty;

        // Un solo escritor por directorio de pedidos.
        FileStream bloqueo = new FileStream(Path.Combine(directorio, "escritor.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            DestinoInventario[] inventarios = LeerInventarios(Valor(config, "inventarios", "CONVITEC_INVENTARIOS"));
            Uri? propia = null;
            for (int i = 0; i < inventarios.Length; i++)
            {
                if (inventarios[i].SedeId == sede) propia = inventarios[i].Url;
            }
            if (propia == null)
                throw new ArgumentException("--inventarios debe incluir la Inventario de la propia sede (" + sede + "=url).");

            IServiceCollection servicios = builder.Services;
            servicios.TryAddSingleton<IRepositorioPedidos>(new RepositorioPedidosJson(Path.Combine(directorio, "pedidos.json")));
            servicios.TryAddSingleton<IConsultaCatalogoPedidos>(
                new ConsultaCatalogoHttp(NuevoHttp(propia, 10)));

            string? rutas = Valor(config, "rutas", "CONVITEC_RUTAS");
            if (!string.IsNullOrWhiteSpace(rutas))
                servicios.TryAddSingleton<IClienteRutasPedido>(new ClienteRutasPedido(NuevoHttp(new Uri(rutas), 10)));
            string? ventas = Valor(config, "ventas", "CONVITEC_VENTAS");
            if (!string.IsNullOrWhiteSpace(ventas))
                servicios.TryAddSingleton<IPuertoVentasPedidos>(new PuertoVentasHttp(NuevoHttp(new Uri(ventas), 10), claveEntregas));

            string? rabbit = Valor(config, "rabbitmq", "CONVITEC_RABBITMQ");
            if (!string.IsNullOrWhiteSpace(rabbit))
            {
                string[] sedes = (Valor(config, "sedes", "CONVITEC_SEDES") ?? sede)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                ClienteStockPedidosRabbit cliente = await ClienteStockPedidosRabbit.CrearAsync(sede, rabbit, sedes);
                servicios.TryAddSingleton<IClienteStockPedidos>(cliente);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(claveInterna))
                    throw new ArgumentException("Con transporte HTTP defina CONVITEC_CLAVE_INTERNA (la misma que usa Inventario).");
                servicios.TryAddSingleton<IClienteStockPedidos>(
                    new ClienteStockPedidosHttp(sede, inventarios, NuevoHttp(null, 20), claveInterna));
            }

            servicios.AddSingleton(sp => new ServicioPedidos(
                sede, sp.GetRequiredService<IRepositorioPedidos>(), sp.GetRequiredService<IClienteStockPedidos>(),
                sp.GetRequiredService<IClienteRutasPedido>(), sp.GetRequiredService<IConsultaCatalogoPedidos>(),
                sp.GetRequiredService<IPuertoVentasPedidos>()));
            servicios.AddHostedService<TareasPedidos>();

            WebApplication app = builder.Build();
            // El bloqueo del directorio se libera al detener el servidor, no solo al terminar el proceso.
            app.Lifetime.ApplicationStopped.Register(bloqueo.Dispose);
            // Falla antes de abrir el puerto si el archivo de pedidos está dañado o es de otra sede.
            await app.Services.GetRequiredService<ServicioPedidos>().InicializarAsync();

            Mapear(app, claveInterna);
            return app;
        }
        catch
        {
            bloqueo.Dispose();
            throw;
        }
    }

    private static HttpClient NuevoHttp(Uri? baseUrl, int segundos)
    {
        HttpClient http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(segundos)
        };
        if (baseUrl != null)
        {
            string texto = baseUrl.ToString();
            http.BaseAddress = new Uri(texto.EndsWith('/') ? texto : texto + "/");
        }
        return http;
    }

    private static DestinoInventario[] LeerInventarios(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return Array.Empty<DestinoInventario>();
        string[] pares = texto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        DestinoInventario[] destinos = new DestinoInventario[pares.Length];
        for (int i = 0; i < pares.Length; i++)
        {
            int igual = pares[i].IndexOf('=');
            if (igual <= 0 || !Uri.TryCreate(pares[i][(igual + 1)..], UriKind.Absolute, out Uri? url))
                throw new ArgumentException("--inventarios espera SEDE=url separados por comas; no se entiende '" + pares[i] + "'.");
            destinos[i] = new DestinoInventario(pares[i][..igual], url);
        }
        return destinos;
    }

    private static IResult Error(ErrorPedidos e)
    {
        int estado = e.Tipo switch
        {
            TipoError.DatosInvalidos => StatusCodes.Status400BadRequest,
            TipoError.Conflicto => StatusCodes.Status409Conflict,
            TipoError.NoEncontrado => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status503ServiceUnavailable
        };
        string codigo = e.Tipo == TipoError.DependenciaNoDisponible ? "DEPENDENCIA_NO_DISPONIBLE" : e.Codigo;
        return Results.Json(new ErrorRespuesta(codigo, e.Message), Json, statusCode: estado);
    }

    private static IResult DatosInvalidos(string mensaje) =>
        Results.Json(new ErrorRespuesta("DATOS_INVALIDOS", mensaje), Json, statusCode: StatusCodes.Status400BadRequest);

    private static async Task<T?> LeerAsync<T>(HttpContext contexto) where T : class
    {
        if (!contexto.Request.HasJsonContentType()) return null;
        try { return await contexto.Request.ReadFromJsonAsync<T>(Json, contexto.RequestAborted); }
        catch (JsonException) { return null; }
    }

    private static void Mapear(WebApplication app, string? claveInterna)
    {
        app.UseExceptionHandler(m => m.Run(async contexto =>
        {
            app.Logger.LogError(contexto.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error,
                "Error no controlado en {Metodo} {Ruta}", contexto.Request.Method, contexto.Request.Path);
            contexto.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await contexto.Response.WriteAsJsonAsync(new ErrorRespuesta("ERROR_INTERNO", "Error interno al procesar la solicitud."), Json);
        }));

        RouteGroupBuilder api = app.MapGroup("/api/v1");

        api.MapPost("/pedidos", async (HttpContext contexto, ServicioPedidos servicio) =>
        {
            SolicitudPedidoDto? dto = await LeerAsync<SolicitudPedidoDto>(contexto);
            if (dto == null || dto.Lineas == null) return DatosInvalidos("Se requiere una solicitud JSON con solicitudId, destinoId y lineas.");
            LineaSolicitada[] lineas = new LineaSolicitada[dto.Lineas.Length];
            for (int i = 0; i < lineas.Length; i++)
            {
                LineaSolicitudDto? l = dto.Lineas[i];
                if (l == null) return DatosInvalidos("Una línea del pedido es nula.");
                lineas[i] = new LineaSolicitada { ProductoId = l.ProductoId ?? string.Empty, Cantidad = l.Cantidad };
            }
            try
            {
                (Pedido pedido, bool existente) = await servicio.CrearPedidoAsync(
                    dto.SolicitudId ?? string.Empty, dto.DestinoId ?? string.Empty, lineas, contexto.RequestAborted);
                return Results.Json(PedidoRespuesta.Desde(pedido), Json,
                    statusCode: existente ? StatusCodes.Status200OK : StatusCodes.Status201Created);
            }
            catch (ErrorPedidos e) { return Error(e); }
        });

        api.MapGet("/pedidos", async (ServicioPedidos servicio, HttpContext c) =>
            Results.Json(Convertir(await servicio.ObtenerHistorialAsync(c.RequestAborted)), Json));

        // Debe declararse antes de /pedidos/{id} para que "pendientes" no se tome como un identificador.
        api.MapGet("/pedidos/pendientes", async (ServicioPedidos servicio, HttpContext c) =>
            Results.Json(Convertir(await servicio.ObtenerPendientesAsync(c.RequestAborted)), Json));

        api.MapGet("/pedidos/{id}", async (string id, ServicioPedidos servicio, HttpContext c) =>
        {
            try { return Results.Json(PedidoRespuesta.Desde(await servicio.ObtenerAsync(id, c.RequestAborted)), Json); }
            catch (ErrorPedidos e) { return Error(e); }
        });

        // Canal interno con Rutas: solo desde loopback y con la clave de la instancia. Sin clave no existe.
        if (string.IsNullOrWhiteSpace(claveInterna)) return;
        byte[] esperada = SHA256.HashData(Encoding.UTF8.GetBytes(claveInterna));
        bool Autorizado(HttpContext c)
        {
            IPAddress? ip = c.Connection.RemoteIpAddress;
            if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
            string entrada = c.Request.Headers[EncabezadoInterno].ToString();
            return ip != null && IPAddress.IsLoopback(ip)
                && CryptographicOperations.FixedTimeEquals(esperada, SHA256.HashData(Encoding.UTF8.GetBytes(entrada)));
        }

        app.MapPost("/interno/v1/recorridos/{recorridoId}/cargas", async (string recorridoId, HttpContext contexto, ServicioPedidos servicio) =>
        {
            if (!Autorizado(contexto)) return Results.NotFound();
            SolicitudCargasDto? dto = await LeerAsync<SolicitudCargasDto>(contexto);
            if (dto?.CorteEn == null) return DatosInvalidos("Se requiere corteEn.");
            try
            {
                CargaPedido[] cargas = await servicio.TomarPendientesAsync(recorridoId, dto.CorteEn.Value, contexto.RequestAborted);
                return Results.Json(cargas, Json);
            }
            catch (ErrorPedidos e) { return Error(e); }
        });

        app.MapPost("/interno/v1/entregas", async (HttpContext contexto, ServicioPedidos servicio) =>
        {
            if (!Autorizado(contexto)) return Results.NotFound();
            EntregaDto? dto = await LeerAsync<EntregaDto>(contexto);
            if (dto == null || dto.EntregadoEn == null || dto.MinutosTraslado == null)
                return DatosInvalidos("Se requiere pedidoId, recorridoId, destinoId, entregadoEn y minutosTraslado.");
            try
            {
                Pedido p = await servicio.RegistrarEntregaAsync(new EntregaRecibida
                {
                    PedidoId = dto.PedidoId ?? string.Empty,
                    RecorridoId = dto.RecorridoId ?? string.Empty,
                    DestinoId = dto.DestinoId ?? string.Empty,
                    EntregadoEn = dto.EntregadoEn.Value,
                    MinutosTraslado = dto.MinutosTraslado.Value
                }, contexto.RequestAborted);
                return Results.Json(new { pedidoId = p.PedidoId, estado = TextoEstado.De(p.Estado) }, Json);
            }
            catch (ErrorPedidos e) { return Error(e); }
        });
    }

    private static PedidoRespuesta[] Convertir(Pedido[] pedidos)
    {
        PedidoRespuesta[] respuesta = new PedidoRespuesta[pedidos.Length];
        for (int i = 0; i < respuesta.Length; i++) respuesta[i] = PedidoRespuesta.Desde(pedidos[i]);
        return respuesta;
    }
}

/// Tareas de fondo: recupera lo que quedó a medias al reiniciar, reintenta las cancelaciones que esperan a una sede y
/// reenvía a Ventas las entregas sin confirmar.
public sealed class TareasPedidos : BackgroundService
{
    private readonly ServicioPedidos _servicio;
    private readonly ILogger<TareasPedidos> _log;

    public TareasPedidos(ServicioPedidos servicio, ILogger<TareasPedidos> log)
    {
        _servicio = servicio;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken detencion)
    {
        try
        {
            await _servicio.RecuperarAsync(detencion);
            while (!detencion.IsCancellationRequested)
            {
                try { await _servicio.ReintentarVentasPendientesAsync(detencion); }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _log.LogWarning("No se pudo reenviar ventas pendientes: {Motivo}", e.Message);
                }
                try { await _servicio.ReintentarCancelacionesAsync(detencion); }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    _log.LogWarning("No se pudo conciliar cancelaciones pendientes: {Motivo}", e.Message);
                }
                await Task.Delay(TimeSpan.FromSeconds(3), detencion);
            }
        }
        catch (OperationCanceledException)
        {
            // Cierre ordenado.
        }
    }
}
