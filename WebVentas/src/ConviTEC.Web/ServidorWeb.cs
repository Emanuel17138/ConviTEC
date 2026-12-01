using ConviTEC.Ventas;
using Microsoft.Extensions.FileProviders;

namespace ConviTEC.Web;

public static class ServidorWeb
{
    public static WebApplication Crear(WebApplicationBuilder builder)
    {
        var sede = builder.Configuration["sede"] ?? Environment.GetEnvironmentVariable("CONVITEC_SEDE");
        if (string.IsNullOrWhiteSpace(sede) || sede.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || sede is "." or "..")
            throw new ArgumentException("Indique un código de sede válido mediante --sede.");
        var raiz = builder.Configuration["datos"] ?? Environment.GetEnvironmentVariable("CONVITEC_DATOS") ?? "datos";
        builder.Services.AddSingleton(_ => new RegistroVentas(sede, Path.Combine(raiz, sede, "ventas")));
        builder.Services.AddSingleton<IPuertoVentas>(sp => sp.GetRequiredService<RegistroVentas>());
        builder.Services.AddSingleton(new ModulosLocales(sede, builder.Configuration));
        builder.Services.AddHttpClient("local", c => c.Timeout = TimeSpan.FromSeconds(35))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

        // Si se ejecuta el ensamblado desde otro directorio de trabajo y allí no hay wwwroot, se sirve la copia
        // que el proyecto deja junto al ensamblado. Con `dotnet run` no hace falta: usa la carpeta del proyecto.
        string junto = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (!Directory.Exists(Path.Combine(builder.Environment.ContentRootPath, "wwwroot")) && Directory.Exists(junto))
        {
            builder.Environment.WebRootPath = junto;
            builder.Environment.WebRootFileProvider = new PhysicalFileProvider(junto);
        }

        var app = builder.Build();
        app.Services.GetRequiredService<RegistroVentas>();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        var api = app.MapGroup("/api/v1");
        api.MapGet("/sede", () => new { sedeId = sede });
        api.MapGet("/ventas", (RegistroVentas registro) => Estadisticas.Historial(registro.Instantanea()));
        api.MapGet("/estadisticas/ingresos", (RegistroVentas r) => new { totalCentimos = Estadisticas.Ingresos(r.Instantanea()) });
        api.MapGet("/estadisticas/productos", (RegistroVentas r) => Estadisticas.Productos(r.Instantanea()));
        api.MapGet("/estadisticas/producto-estrella", (RegistroVentas r) => new { producto = Estadisticas.Estrella(Estadisticas.Productos(r.Instantanea())) });
        api.MapGet("/estadisticas/peores-pedidos", (RegistroVentas r) => Estadisticas.PeoresPedidos(r.Instantanea()));
        ModulosLocales.Mapear(api);
        RecepcionEntregas.Mapear(app);
        return app;
    }
}
