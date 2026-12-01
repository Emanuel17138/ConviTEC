using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ConviTEC.Ventas;

namespace ConviTEC.Web;

// Adaptador opcional para ejecutar Pedidos en otro proceso de la misma computadora.
public static class RecepcionEntregas
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true
    };

    public static void Mapear(WebApplication app)
    {
        string? clave = app.Configuration["CONVITEC_CLAVE_ENTREGAS"];
        if (string.IsNullOrWhiteSpace(clave)) return;
        byte[] esperada = SHA256.HashData(Encoding.UTF8.GetBytes(clave));
        app.MapPost("/interno/v1/entregas", async (HttpContext ctx, IPuertoVentas ventas) =>
        {
            var ip = ctx.Connection.RemoteIpAddress;
            if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
            string entrada = ctx.Request.Headers["X-ConviTEC-Entregas"].ToString();
            if (ip is null || !IPAddress.IsLoopback(ip) ||
                !CryptographicOperations.FixedTimeEquals(esperada, SHA256.HashData(Encoding.UTF8.GetBytes(entrada))))
                return Results.NotFound();

            try
            {
                var evento = await ctx.Request.ReadFromJsonAsync<VentaEntregada>(Json, ctx.RequestAborted);
                if (evento is null) throw new JsonException();
                return Results.Ok(ventas.RegistrarVenta(evento));
            }
            catch (ErrorVenta e)
            {
                return Results.Json(new { codigo = e.Codigo, mensaje = e.Message },
                    statusCode: e.Codigo == "CLAVE_REUTILIZADA" ? 409 : 400);
            }
            catch (Exception e) when (e is JsonException || (e is InvalidOperationException && !ctx.Request.HasJsonContentType()))
            {
                return Results.BadRequest(new { codigo = "DATOS_INVALIDOS", mensaje = "Se requiere una entrega JSON completa." });
            }
        });
    }
}
