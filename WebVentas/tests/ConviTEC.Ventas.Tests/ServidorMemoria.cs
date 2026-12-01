using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace ConviTEC.Ventas.Tests;

// Transporta solicitudes al pipeline real de ASP.NET Core sin abrir un puerto TCP.
internal sealed class ServidorMemoria : IServer
{
    public IFeatureCollection Features { get; } = new FeatureCollection();
    private Func<IFeatureCollection,Task> ejecutar = null!;
    public Task StartAsync<T>(IHttpApplication<T> app, CancellationToken token) where T : notnull
    {
        ejecutar = async features =>
        {
            var ctx = app.CreateContext(features);
            try { await app.ProcessRequestAsync(ctx); }
            finally { app.DisposeContext(ctx, null); }
        };
        return Task.CompletedTask;
    }
    public async Task<(int Estado, string Cuerpo)> Solicitar(string ruta, string? json = null, string? clave = null)
    {
        var entrada = Encoding.UTF8.GetBytes(json ?? "");
        using var cuerpo = new MemoryStream(entrada);
        var req = new HttpRequestFeature {
            Method = json is null ? "GET" : "POST", Path = ruta, RawTarget = ruta,
            Scheme = "http", Protocol = "HTTP/1.1", Body = cuerpo
        };
        req.Headers.Host = "localhost";
        if (json != null) { req.Headers.ContentType = "application/json"; req.Headers.ContentLength = entrada.Length; }
        if (clave != null) req.Headers["X-ConviTEC-Entregas"] = clave;
        using var salida = new MemoryStream();
        var features = new FeatureCollection();
        var respuesta = new HttpResponseFeature();
        features.Set<IHttpRequestFeature>(req);
        features.Set<IHttpResponseFeature>(respuesta);
        features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(salida));
        features.Set<IHttpConnectionFeature>(new HttpConnectionFeature { RemoteIpAddress = IPAddress.Loopback });
        await ejecutar(features);
        return (respuesta.StatusCode, Encoding.UTF8.GetString(salida.ToArray()));
    }
    public Task StopAsync(CancellationToken token) => Task.CompletedTask;
    public void Dispose() { }
}
