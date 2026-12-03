using System;
using System.IO;
using ConviTEC.Rutas.Api.Servicios;
using ConviTEC.Rutas.Datos;
using ConviTEC.Rutas.Grafo;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;
using ConviTEC.Rutas.Modelos;
using ConviTEC.Rutas.Recorridos;
using ConviTEC.Rutas.Integracion;
using System.Collections.Generic;
using System.Net.Http;
using Microsoft.Extensions.Configuration;

var builder = WebApplication.CreateBuilder(args);

string rutaArchivo = Path.Combine(
    builder.Environment.ContentRootPath,
    "..",
    "ConviTEC.Rutas",
    "Datos",
    "rutas.json"
);

DatosRutas datos = CargadorRutas.Cargar(rutaArchivo);

GrafoRutas grafo = new GrafoRutas(datos);

Nodo[] nodos = grafo.ObtenerNodos();
Destino[] destinos = new Destino[nodos.Length];

for (int i = 0; i < nodos.Length; i++)
{
    destinos[i] = new Destino(
        nodos[i].NodoId,
        nodos[i].NodoId
    );
}

builder.Services.AddSingleton(grafo);
builder.Services.AddSingleton<ConstructorRecorridos>(
    new ConstructorRecorridos(grafo, destinos)
);
builder.Services.AddSingleton<ServicioDestinosApi>();
builder.Services.AddSingleton(servicios => new ServicioRecorridosApi(
    servicios.GetRequiredService<ServicioRecorridos>(),
    builder.Configuration.GetValue<bool>("Rutas:ModoDemostracion")));
builder.Services.AddSingleton(new ServicioValidacionRutasApi(grafo, datos.Sedes));

// Rutas:Recorridos (variable Rutas__Recorridos) fija el archivo de recorridos de esta instancia, de modo que varias
// sedes en el mismo equipo no compartan estado. Sin esa configuración se conserva la ubicación de siempre.
string? recorridosConfigurado = builder.Configuration["Rutas:Recorridos"];
string rutaRecorridos = string.IsNullOrWhiteSpace(recorridosConfigurado)
    ? Path.Combine(builder.Environment.ContentRootPath, "Datos", "recorridos.json")
    : Path.GetFullPath(recorridosConfigurado);

AlmacenRecorridos almacen = new AlmacenRecorridos(rutaRecorridos);

// Con Pedidos:Url (variable Pedidos__Url) las cargas y las entregas viajan por HTTP al módulo Pedidos de la sede.
// Sin esa configuración se conserva el puerto que siempre falla con PEDIDOS_NO_DISPONIBLE.
string? urlPedidos = builder.Configuration["Pedidos:Url"];

if (Uri.TryCreate(urlPedidos, UriKind.Absolute, out Uri? origenPedidos) &&
    (origenPedidos.Scheme == Uri.UriSchemeHttp || origenPedidos.Scheme == Uri.UriSchemeHttps))
{
    string claveInterna = builder.Configuration["CONVITEC_CLAVE_INTERNA"] ?? string.Empty;
    HttpClient clientePedidos = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri(urlPedidos!.TrimEnd('/') + "/"),
        Timeout = TimeSpan.FromSeconds(30)
    };

    builder.Services.AddSingleton<IPuertoPedidos>(new PuertoPedidosHttp(clientePedidos, claveInterna));
}
else
{
    builder.Services.AddSingleton<IPuertoPedidos, PuertoPedidosNoDisponible>();
}
builder.Services.AddSingleton(almacen);

builder.Services.AddSingleton<ServicioRecorridos>(servicios =>
    new ServicioRecorridos(
        datos.Sedes,
        servicios.GetRequiredService<ConstructorRecorridos>(),
        servicios.GetRequiredService<IPuertoPedidos>(),
        servicios.GetRequiredService<AlmacenRecorridos>()
    )
);

builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapGet(
    "/api/v1/destinos",
    (ServicioDestinosApi servicio) =>
    {
        return Results.Ok(servicio.ObtenerDestinos());
    }
);

app.MapGet(
    "/api/v1/recorridos",
    (ServicioRecorridosApi servicio) =>
    {
        return Results.Ok(servicio.ObtenerRecorridos());
    }
);

app.MapGet(
    "/api/v1/recorridos/{recorridoId}",
    (string recorridoId, ServicioRecorridosApi servicio) =>
    {
        try
        {
            return Results.Ok(
                servicio.ObtenerRecorrido(recorridoId)
            );
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound(new
            {
                codigo = "RECORRIDO_DESCONOCIDO",
                mensaje = "No existe un recorrido con ese identificador."
            });
        }
    }
);

app.MapGet(
    "/api/v1/recorridos/{recorridoId}/siguiente",
    (string recorridoId, ServicioRecorridosApi servicio) =>
    {
        try
        {
            Parada? parada = servicio.ObtenerSiguienteParada(recorridoId);

            return Results.Ok(new
            {
                parada = parada
            });
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound(new
            {
                codigo = "RECORRIDO_DESCONOCIDO",
                mensaje = "No existe un recorrido con ese identificador."
            });
        }
        catch (InvalidOperationException excepcion)
        {
            Recorrido recorrido = servicio.ObtenerRecorrido(recorridoId);

            if (recorrido.Estado == EstadoRecorrido.BLOQUEADO)
            {
                MotivoRecorrido? motivo = recorrido.Motivo;

                return Results.Conflict(new
                {
                    codigo = motivo?.Codigo ?? "RECORRIDO_BLOQUEADO",
                    mensaje = motivo?.Mensaje ?? "El recorrido está bloqueado."
                });
            }

            return Results.Json(
                new
                {
                    codigo = "CARGAS_NO_DISPONIBLES",
                    mensaje = excepcion.Message
                },
                statusCode: StatusCodes.Status503ServiceUnavailable
            );
        }
    }
);

app.MapGet(
    "/api/v1/rutas/validar",
    (string? origen, string? destino, ServicioValidacionRutasApi servicio) =>
    {
        if (string.IsNullOrWhiteSpace(origen) || string.IsNullOrWhiteSpace(destino))
        {
            return Results.BadRequest(new
            {
                codigo = "DATOS_INVALIDOS",
                mensaje = "Indique origen y destino."
            });
        }

        return Results.Ok(new { alcanzable = servicio.EsAlcanzable(origen, destino) });
    }
);

// Inicia un recorrido: Rutas toma de Pedidos los pedidos pendientes hasta la hora de corte. Repetir la solicitud con
// el mismo recorridoId devuelve el mismo recorrido (y reintenta obtener las cargas si Pedidos falló antes).
app.MapPost(
    "/api/v1/recorridos",
    (SolicitudIniciarRecorrido? solicitud, ServicioRecorridosApi servicio) =>
    {
        if (solicitud == null || string.IsNullOrWhiteSpace(solicitud.SedeId))
        {
            return Results.BadRequest(new
            {
                codigo = "DATOS_INVALIDOS",
                mensaje = "Indique la sede del recorrido."
            });
        }

        string recorridoId = string.IsNullOrWhiteSpace(solicitud.RecorridoId)
            ? Guid.NewGuid().ToString()
            : solicitud.RecorridoId;

        // Ventas identifica cada recorrido con un UUID.
        if (!Guid.TryParseExact(recorridoId, "D", out Guid _))
        {
            return Results.BadRequest(new
            {
                codigo = "DATOS_INVALIDOS",
                mensaje = "El recorridoId debe ser un UUID."
            });
        }

        try
        {
            Recorrido recorrido = servicio.IniciarRecorrido(
                recorridoId,
                solicitud.SedeId,
                solicitud.CorteEn);

            return Results.Json(recorrido);
        }
        catch (ArgumentException excepcion)
        {
            return Results.BadRequest(new
            {
                codigo = "DATOS_INVALIDOS",
                mensaje = excepcion.Message
            });
        }
        catch (ExcepcionPedidos excepcion)
        {
            return ErrorDePedidos(excepcion);
        }
    }
);

// Confirma la entrega de un pedido de la parada en proceso. Rutas avisa a Pedidos y solo después la da por hecha.
app.MapPost(
    "/api/v1/recorridos/{recorridoId}/entregas",
    (string recorridoId, SolicitudEntrega? solicitud, ServicioRecorridosApi servicio) =>
    {
        if (solicitud == null || string.IsNullOrWhiteSpace(solicitud.PedidoId))
        {
            return Results.BadRequest(new
            {
                codigo = "DATOS_INVALIDOS",
                mensaje = "Indique el pedido entregado."
            });
        }

        try
        {
            return Results.Ok(servicio.RegistrarEntrega(recorridoId, solicitud.PedidoId));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound(new
            {
                codigo = "RECORRIDO_DESCONOCIDO",
                mensaje = "No existe un recorrido con ese identificador."
            });
        }
        catch (ArgumentException excepcion)
        {
            return Results.BadRequest(new
            {
                codigo = "PEDIDO_FUERA_DE_PARADA",
                mensaje = excepcion.Message
            });
        }
        catch (ExcepcionPedidos excepcion)
        {
            return ErrorDePedidos(excepcion);
        }
        catch (InvalidOperationException excepcion)
        {
            string codigo = excepcion.Message.StartsWith("Todavía no se ha alcanzado")
                ? "ENTREGA_ANTICIPADA"
                : excepcion.Message.StartsWith("No existe una parada en proceso")
                    ? "SIN_PARADA_EN_PROCESO"
                    : "ENTREGA_NO_PERMITIDA";

            return Results.Json(
                new { codigo, mensaje = excepcion.Message },
                statusCode: StatusCodes.Status409Conflict);
        }
    }
);

static IResult ErrorDePedidos(ExcepcionPedidos excepcion)
{
    int estado = excepcion.Codigo == "CLAVE_REUTILIZADA"
        ? StatusCodes.Status409Conflict
        : StatusCodes.Status503ServiceUnavailable;

    return Results.Json(
        new { codigo = excepcion.Codigo, mensaje = excepcion.Message },
        statusCode: estado);
}

app.Run();

public record SolicitudIniciarRecorrido(string? SedeId, string? RecorridoId, DateTimeOffset? CorteEn);

public record SolicitudEntrega(string? PedidoId);

public partial class Program { }