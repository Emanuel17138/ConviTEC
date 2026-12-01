using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ConviTEC.Web;

// Los adaptadores de los compañeros arrancan como procesos HTTP de la misma sede.
public sealed class ModulosLocales(string sede, IConfiguration configuracion)
{
    public static void Mapear(RouteGroupBuilder api)
    {
        Registrar("GET", "/inventario", "Inventario");
        Registrar("POST", "/inventario/{id}/reposiciones", "Inventario");
        Registrar("GET", "/catalogo", "Inventario");
        Registrar("GET", "/destinos", "Rutas");
        Registrar("GET", "/recorridos", "Rutas");
        Registrar("GET", "/recorridos/{id}", "Rutas");
        Registrar("GET", "/recorridos/{id}/siguiente", "Rutas");
        Registrar("POST", "/pedidos", "Pedidos");
        Registrar("GET", "/pedidos", "Pedidos");
        Registrar("GET", "/pedidos/pendientes", "Pedidos");
        Registrar("GET", "/pedidos/{id}", "Pedidos");

        void Registrar(string metodo, string ruta, string modulo)
        {
            api.MapMethods(ruta, [metodo], (HttpContext contexto, ModulosLocales modulos, IHttpClientFactory fabrica) =>
                modulos.Enviar(contexto, fabrica.CreateClient("local"), modulo, ruta));
        }
    }

    private static IResult Error(int estado, string codigo, string mensaje) =>
        Results.Json(new { codigo, mensaje }, statusCode: estado);

    private static IResult Ajeno(string modulo) => modulo == "Rutas"
        ? Error(404, "RECORRIDO_DESCONOCIDO", "El recorrido no existe en esta sede.")
        : Error(404, "PEDIDO_DESCONOCIDO", "El pedido no existe en esta sede.");

    private bool EsLocal(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty("sedeId", out var id) &&
        id.ValueKind == JsonValueKind.String && id.GetString() == sede;

    private async Task<IResult> Enviar(HttpContext contexto, HttpClient cliente, string modulo, string plantilla)
    {
        var baseUrl = configuracion[$"Modulos:{modulo}"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var origen) || !origen.IsLoopback ||
            (origen.Scheme != "http" && origen.Scheme != "https"))
            return Error(503, "DEPENDENCIA_NO_DISPONIBLE", $"Configure el servicio local de {modulo} para {sede}.");

        string id = contexto.Request.RouteValues["id"]?.ToString() ?? "";
        if (id is "." or ".." || id.Contains('/') || id.Contains('\\') || id.Contains('%'))
            return Error(400, "DATOS_INVALIDOS", "Identificador inválido.");
        var camino = "/api/v1" + plantilla.Replace("{id}", Uri.EscapeDataString(id));
        var cancelar = contexto.RequestAborted;
        try
        {
            if (plantilla.EndsWith("/siguiente", StringComparison.Ordinal))
            {
                using var previa = await cliente.GetAsync(new Uri(origen, camino[..camino.LastIndexOf('/')]), cancelar);
                if (!previa.IsSuccessStatusCode) return await Respuesta(previa, cancelar);
                using var detalle = JsonDocument.Parse(await previa.Content.ReadAsByteArrayAsync(cancelar));
                if (!EsLocal(detalle.RootElement)) return Ajeno(modulo);
            }
            using var solicitud = new HttpRequestMessage(new HttpMethod(contexto.Request.Method), new Uri(origen, camino));
            if (HttpMethods.IsPost(contexto.Request.Method))
            {
                if (!contexto.Request.HasJsonContentType()) return Error(400, "DATOS_INVALIDOS", "Se requiere un cuerpo JSON.");
                solicitud.Content = new StreamContent(contexto.Request.Body);
                solicitud.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            }
            using var respuesta = await cliente.SendAsync(solicitud, cancelar);
            if (respuesta.IsSuccessStatusCode && (plantilla.StartsWith("/pedidos") ||
                (plantilla.StartsWith("/recorridos") && !plantilla.EndsWith("/siguiente"))))
            {
                using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsByteArrayAsync(cancelar));
                var raiz = doc.RootElement;
                if (raiz.ValueKind != JsonValueKind.Array)
                    return EsLocal(raiz) ? Results.Json(raiz.Clone(), statusCode: (int)respuesta.StatusCode) : Ajeno(modulo);
                var locales = new JsonElement[raiz.GetArrayLength()];
                int n = 0;
                foreach (var item in raiz.EnumerateArray())
                    if (EsLocal(item)) locales[n++] = item.Clone();
                Array.Resize(ref locales, n);
                return Results.Json(locales);
            }
            return await Respuesta(respuesta, cancelar);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException ||
                                   (e is OperationCanceledException && !cancelar.IsCancellationRequested))
        {
            return Error(503, "DEPENDENCIA_NO_DISPONIBLE", $"Sin respuesta válida del módulo {modulo} de esta sede.");
        }
    }

    private static async Task<IResult> Respuesta(HttpResponseMessage respuesta, CancellationToken cancelar)
    {
        if (respuesta.Content.Headers.ContentType?.MediaType != "application/json" &&
            respuesta.Content.Headers.ContentType?.MediaType != "application/problem+json")
            return Error(503, "DEPENDENCIA_NO_DISPONIBLE", "El servicio local no devolvió JSON.");
        return Results.Text(await respuesta.Content.ReadAsStringAsync(cancelar), "application/json",
            statusCode: (int)respuesta.StatusCode);
    }
}
