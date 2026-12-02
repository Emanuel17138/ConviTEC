# ConviTEC

## Interfaz de sede, ventas y estadísticas

El módulo del integrante 4 se encuentra en [WebVentas](WebVentas/README.md). La guía incluye los comandos de compilación y ejecución, la configuración por sede y el contrato de entrega para Pedidos. El [documento de diseño](WebVentas/diseno.md) contiene el UML, las alternativas de persistencia y las pruebas para la defensa.

## Inventario (Integrante 1)

Backend de productos e inventario de una sede, en C# (.NET 10). Documentación de diseño en `Inventario/docs/`.

**Requisitos:** SDK de .NET 10 y un RabbitMQ en `localhost:5672` (Erlang/OTP + RabbitMQ Server; ver `Inventario/docs/mensajeria-rabbitmq.md`).

```powershell
cd Inventario
dotnet build ConviTEC.Inventario.slnx
dotnet test ConviTEC.Inventario.slnx            # las pruebas de RabbitMQ necesitan el broker activo
dotnet run --project src/ConviTEC.Inventario.Api -- --sede LIB --datos .\datos\lib --url http://localhost:5001 --remotas SJ --rabbitmq amqp://guest:guest@localhost:5672/
```

Parámetros de la sede: `--sede`, `--datos`, `--url`, `--remotas` (lista separada por comas) y `--rabbitmq`; o las variables `CONVITEC_SEDE`, `CONVITEC_DATOS`, `CONVITEC_URL`, `CONVITEC_REMOTAS` y `CONVITEC_RABBITMQ`.
