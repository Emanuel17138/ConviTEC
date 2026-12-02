using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using ConviTEC.Inventario.Mensajeria;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ConviTEC.Inventario.Api.Http;

/// Transporte HTTP alternativo a RabbitMQ para los comandos de stock (reservar, confirmar, liberar).
/// Recibe el mismo sobre v1 que recibiría la cola <c>inventario.&lt;sede&gt;</c>, lo entrega al mismo
/// <see cref="DespachadorInventario"/> y responde con el sobre <c>stock.resultado</c> que se habría publicado en la
/// cola de pedidos. La idempotencia por <c>mensajeId</c> y el guardado durable son los del manejador: este adaptador
/// no tiene reglas de negocio. Solo atiende desde loopback y exige la clave de la instancia.
public static class RutasComandosStock
{
    public const string Ruta = "/interno/v1/comandos-stock";
    public const string Encabezado = "X-ConviTEC-Interno";

    public static IEndpointRouteBuilder MapearComandosStock(
        this IEndpointRouteBuilder rutas, DespachadorInventario despachador, string clave)
    {
        ArgumentNullException.ThrowIfNull(rutas, nameof(rutas));
        ArgumentNullException.ThrowIfNull(despachador, nameof(despachador));
        ArgumentException.ThrowIfNullOrWhiteSpace(clave, nameof(clave));
        byte[] esperada = SHA256.HashData(Encoding.UTF8.GetBytes(clave));

        rutas.MapPost(Ruta, async (HttpContext contexto) =>
        {
            IPAddress? ip = contexto.Connection.RemoteIpAddress;
            if (ip?.IsIPv4MappedToIPv6 == true)
            {
                ip = ip.MapToIPv4();
            }
            string entrada = contexto.Request.Headers[Encabezado].ToString();
            if (ip == null || !IPAddress.IsLoopback(ip)
                || !CryptographicOperations.FixedTimeEquals(esperada, SHA256.HashData(Encoding.UTF8.GetBytes(entrada))))
            {
                return Results.NotFound();
            }

            using MemoryStream cuerpo = new MemoryStream();
            await contexto.Request.Body.CopyToAsync(cuerpo, contexto.RequestAborted);
            ResultadoDespacho resultado = despachador.Despachar(cuerpo.ToArray());

            switch (resultado.Accion)
            {
                case AccionConsumo.Acusar:
                    if (resultado.Salidas.Length == 0)
                    {
                        return Results.NoContent();
                    }
                    return Results.Bytes(CodificadorSobre.Codificar(resultado.Salidas[0].Sobre), "application/json");
                case AccionConsumo.Reintentar:
                    return Results.Json(new ErrorRespuesta("REINTENTAR", resultado.Motivo),
                        statusCode: StatusCodes.Status503ServiceUnavailable);
                default:
                    return Results.Json(new ErrorRespuesta("SOBRE_DESCARTADO", resultado.Motivo),
                        statusCode: StatusCodes.Status400BadRequest);
            }
        });
        return rutas;
    }
}
