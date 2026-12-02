# ConviTEC

Aplicación de ventas distribuida por sedes, en C# (.NET 10). Cada sede ejecuta cuatro servicios que trabajan juntos:

| Módulo | Qué hace | Puerto de la demostración |
|---|---|---|
| [Inventario](Inventario/docs) (integrante 1) | Existencias, reposición, catálogo global y comandos de stock | 5101 |
| [Pedidos](Pedidos/README.md) (integrante 2) | Crea pedidos, reparte el abastecimiento entre sedes, reserva y confirma stock, y registra la venta al entregar | 5201 |
| [Rutas](Rutas/README.md) (integrante 3) | Grafo de destinos, recorridos, paradas y confirmación de entregas | 5155 |
| [Web, ventas y estadísticas](WebVentas/README.md) (integrante 4) | Interfaz del dependiente, venta local durable y estadísticas | 5301 |

## Ejecutar la aplicación completa

Requiere el SDK de .NET 10 y Windows PowerShell 5.1 o PowerShell 7. No hace falta RabbitMQ: los comandos de stock viajan por HTTP (ver [la guía de integración](docs/integracion.md)).

```powershell
./scripts/iniciar-sede.ps1 -Limpiar      # compila, siembra datos de demostración y arranca los cuatro servicios
# Abra http://127.0.0.1:5301
./scripts/prueba-integral.ps1            # recorre el flujo completo contra los servicios reales
./scripts/iniciar-sede.ps1 -Detener      # detiene los servicios
```

El flujo que muestra la demostración: el dependiente crea un pedido en **Nuevo pedido**; Pedidos elige las sedes proveedoras con el catálogo global, valida la ruta y reserva y confirma el stock; en **Recorridos** se inicia una salida, se calcula la parada y se confirma cada entrega; Pedidos registra la venta en **Ventas**, con los minutos de traslado de la parada. Los cuatro servicios usan el código de sede `SEDE_SJ`, que es el que fija `rutas.json`.

Las pruebas automáticas de cada módulo se ejecutan con `dotnet test`:

```powershell
dotnet test Inventario/ConviTEC.Inventario.slnx   # las pruebas de RabbitMQ necesitan el broker activo
dotnet test Rutas/ConviTEC.Rutas.slnx
dotnet test Pedidos/ConviTEC.Pedidos.slnx
dotnet test WebVentas/tests/ConviTEC.Ventas.Tests
```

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

Sin RabbitMQ: `--rabbitmq ninguno` evita el servicio de mensajería, y con `CONVITEC_CLAVE_INTERNA` definida la sede atiende los comandos de stock por `POST /interno/v1/comandos-stock` (mismo sobre y mismo manejador que la cola). Ver [la guía de integración](docs/integracion.md).
