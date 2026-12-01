using System.Text.Json;
using ConviTEC.Ventas;
using ConviTEC.Web;

WebApplication app;
try
{
    app = ServidorWeb.Crear(WebApplication.CreateBuilder(args));
}
catch (Exception e) when (e is ArgumentException or IOException or InvalidDataException or JsonException or ErrorVenta)
{
    // Un arranque que falla por configuración o por los archivos de ventas debe decir qué pasó, no volcar la pila.
    Console.Error.WriteLine("No se pudo iniciar la sede: " + e.Message);
    if (e is IOException)
        Console.Error.WriteLine("Compruebe que ninguna otra instancia use el mismo directorio --datos para esta sede.");
    return 1;
}
app.Run();
return 0;
