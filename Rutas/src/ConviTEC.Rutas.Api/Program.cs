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
builder.Services.AddSingleton<ServicioRecorridosApi>();

string rutaRecorridos = Path.Combine(
    builder.Environment.ContentRootPath,
    "Datos",
    "recorridos.json"
);

AlmacenRecorridos almacen = new AlmacenRecorridos(rutaRecorridos);

builder.Services.AddSingleton<IPuertoPedidos, PuertoPedidosNoDisponible>();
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

app.Run();

public partial class Program { }