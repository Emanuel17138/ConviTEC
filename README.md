# ConviTEC

Aplicación de ventas distribuida por sedes, en C# (.NET 10) para Windows. Cada sede ejecuta cuatro servicios: Inventario (puerto 5101), Rutas (5155), Pedidos (5201) y Web (5301).

## Configuración

- Windows 10/11 con PowerShell 7 o Windows PowerShell 5.1.
- SDK de .NET 10 (`dotnet --version` debe mostrar `10.x`): <https://dotnet.microsoft.com/download/dotnet/10.0>.
- RabbitMQ solo para la sincronización entre sedes y para las pruebas que lo usan. No hace falta instalarlo: `scripts/broker-local.ps1` descarga una vez un RabbitMQ portátil (unos 230 MB) en `%LOCALAPPDATA%\ConviTEC\broker` y lo ejecuta solo en `127.0.0.1:5672`. Si ya hay un RabbitMQ en `localhost:5672`, se usa ese.
- Si PowerShell bloquea los scripts: `powershell -ExecutionPolicy Bypass -File .\scripts\<script>.ps1`.

No hay base de datos: los datos son archivos JSON en el directorio de datos de cada servicio.

```powershell
git clone https://github.com/Emanuel17138/ConviTEC.git
cd ConviTEC
git checkout integracion
```

## Compilación

Desde la raíz del repositorio:

```powershell
dotnet build Inventario/ConviTEC.Inventario.slnx
dotnet build Pedidos/ConviTEC.Pedidos.slnx
dotnet build Rutas/ConviTEC.Rutas.slnx
dotnet build WebVentas/src/ConviTEC.Web
```

## Pruebas

```powershell
./scripts/broker-local.ps1                 # opcional: necesario solo para las pruebas con RabbitMQ real
dotnet test Inventario/ConviTEC.Inventario.slnx
dotnet test Pedidos/ConviTEC.Pedidos.slnx
dotnet test Rutas/ConviTEC.Rutas.slnx
dotnet test WebVentas/tests/ConviTEC.Ventas.Tests
./scripts/broker-local.ps1 Detener
```

Con el broker activo pasan las 694 pruebas (Inventario 526, Pedidos 63, Rutas 93, Ventas 12). Sin broker fallan 20 (19 de Inventario y 1 de Pedidos) por no poder conectar con RabbitMQ.

Solo las pruebas de cancelación de pedidos entre sedes: `dotnet test Pedidos/ConviTEC.Pedidos.slnx --filter "FullyQualifiedName~Cancelacion"` (la de RabbitMQ necesita el broker).

## Ejecución: una sede completa

```powershell
./scripts/iniciar-sede.ps1 -Limpiar      # compila, siembra datos y arranca los cuatro servicios
# Abra http://127.0.0.1:5301
./scripts/prueba-integral.ps1            # recorre el flujo completo contra los servicios reales
./scripts/iniciar-sede.ps1 -Detener      # detiene los servicios
```

Los datos quedan en `datos-integracion/` y los registros en `datos-integracion/logs`. Los cuatro servicios usan el código de sede `SEDE_SJ`.

## Ejecución: cuatro sedes en dos (o más) computadoras

Las cuatro sedes (`SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA` y `SEDE_LIM`) se reparten entre equipos. Cada sede ejecuta sus cuatro servicios y se sincroniza con las demás por RabbitMQ. Un solo equipo aloja el broker.

| Sede | Puertos (Inventario / Rutas / Pedidos / Web) |
|---|---|
| 1.ª de cada equipo | 5101 / 5155 / 5201 / 5301 |
| 2.ª de cada equipo | 5111 / 5165 / 5211 / 5311 |

Requisitos en **cada** equipo: SDK de .NET 10 y una copia del repositorio. Los equipos deben verse en la misma red. En el equipo que aloja el broker hay que abrir el puerto 5672 (TCP) en el firewall.

**Equipo A** (aloja el broker, sedes San José y Liberia):

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Broker -Clave MiClave123 -Limpiar
```

Inicia RabbitMQ escuchando en toda la red, crea el usuario `convitec` (guest solo funciona dentro del mismo equipo) y, si la terminal es de administrador, abre el firewall; si no, imprime el comando para hacerlo. Al final muestra la URI que usa el otro equipo, por ejemplo `amqp://convitec:MiClave123@192.168.1.10:5672/`.

**Equipo B** (Alajuela y Limón), con la URI que imprimió el equipo A:

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_ALA,SEDE_LIM -Rabbit amqp://convitec:MiClave123@192.168.1.10:5672/ -Limpiar
```

Antes de arrancar comprueba que el broker responda; si no, explica qué revisar (equipo apagado, IP, firewall). Las webs quedan en `http://127.0.0.1:5301` y `http://127.0.0.1:5311` de cada equipo, y los datos en `datos-sedes/<sede>`.

**Comprobar la integración** (desde una sede cualquiera, con las cuatro en marcha):

```powershell
./scripts/prueba-red.ps1 -Url http://127.0.0.1:5301
```

Verifica que el catálogo trae la oferta de las cuatro sedes y que un pedido mayor que la existencia propia se reparte con sedes remotas (también las del otro equipo), con la reserva y la confirmación por RabbitMQ. Guarda la evidencia en `datos-sedes/evidencia-red.txt`.

**Detener** (en cada equipo; en el que aloja el broker, con `-DetenerBroker` también lo apaga):

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Detener -DetenerBroker
```

Notas:
- Dentro de una sede todo sigue yendo por `127.0.0.1`: los endpoints `/interno/...` solo atienden desde loopback. Entre sedes solo viaja RabbitMQ.
- El equipo que aloja el broker debe arrancar primero: Pedidos se conecta a RabbitMQ al iniciar, y `sedes-equipo.ps1` no arranca las sedes si el broker no responde.
- Para probar todo en un solo equipo, ejecute las dos órdenes en dos terminales; la del segundo grupo debe llevar `-DesplazamientoInicial 20` para no repetir puertos.
- `scripts/iniciar-sede.ps1` acepta `-Desplazamiento`, `-Rabbit` y `-Sedes` si prefiere lanzar cada sede por separado. Su uso de una sola sede no cambia.

## Ejecución: dos sedes sincronizadas por RabbitMQ

Dos instancias de Inventario (San José en 5111, Liberia en 5112) con datos separados en `datos-dos-sedes/`:

```powershell
./scripts/dos-sedes.ps1 Iniciar     # inicia el broker (si no hay uno) y las dos sedes
./scripts/dos-sedes.ps1 Probar      # repone en San José y consulta desde Liberia; guarda los valores antes y después en datos-dos-sedes/evidencia.txt
./scripts/dos-sedes.ps1 Detener     # detiene las dos sedes (con -DetenerBroker también el broker local)
```

`./scripts/dos-sedes.ps1` sin argumentos hace Iniciar, Probar y Detener con datos limpios.

## Ejecución: Inventario por separado

```powershell
cd Inventario
dotnet run --project src/ConviTEC.Inventario.Api -- --sede LIB --datos .\datos\lib --url http://localhost:5001 --remotas SJ --rabbitmq amqp://guest:guest@localhost:5672/
```

Parámetros: `--sede`, `--datos`, `--url`, `--remotas` (lista separada por comas) y `--rabbitmq`; o las variables `CONVITEC_SEDE`, `CONVITEC_DATOS`, `CONVITEC_URL`, `CONVITEC_REMOTAS` y `CONVITEC_RABBITMQ`. Con `--rabbitmq ninguno` la sede no usa el broker.

## Diseño

UML de clases: [docs/uml.md](docs/uml.md). Atributo de diseño DI1–DI4: [docs/diseno-di.md](docs/diseno-di.md).
