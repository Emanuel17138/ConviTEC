using System;
using System.IO;
using ConviTEC.Pedidos;
using ConviTEC.Pedidos.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

WebApplication app;
try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
    if (builder.Configuration["urls"] == null && Environment.GetEnvironmentVariable("ASPNETCORE_URLS") == null)
        builder.WebHost.UseUrls("http://127.0.0.1:5201");
    app = await ServidorPedidos.CrearAsync(builder);
}
catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException or InvalidOperationException)
{
    // Un arranque que falla debe decir qué pasó, no volcar la pila.
    Console.Error.WriteLine("No se pudo iniciar Pedidos: " + e.Message);
    if (e is IOException)
        Console.Error.WriteLine("Compruebe que ninguna otra instancia use el mismo directorio --datos para esta sede.");
    return 1;
}
await app.RunAsync();
return 0;

public partial class Program { }
