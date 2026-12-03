# ConviTEC

Aplicación de ventas distribuida por sedes, escrita en C# (.NET 10) para Windows.

- Cada **sede** ejecuta cuatro servicios: **Inventario**, **Rutas**, **Pedidos** y **Web** (la pantalla del dependiente).
- Las sedes se sincronizan entre sí por **RabbitMQ**: comparten el catálogo y pueden abastecerse unas a otras.
- No hay base de datos: los datos son archivos JSON.

| Código | Sede |
|---|---|
| `SEDE_SJ` | San José |
| `SEDE_LIB` | Liberia |
| `SEDE_ALA` | Alajuela |
| `SEDE_LIM` | Limón |

Esta guía lo lleva paso a paso: instalar lo necesario, descargar el proyecto, ejecutar **una sede** en su computadora y, después, ejecutar **las cuatro sedes repartidas en dos computadoras**.

## Contenido

1. [Requisitos](#1-requisitos)
2. [Descargar el proyecto](#2-descargar-el-proyecto)
3. [Preparar PowerShell](#3-preparar-powershell)
4. [Inicio rápido: una sede en una computadora](#4-inicio-rápido-una-sede-en-una-computadora)
5. [Las cuatro sedes en dos computadoras](#5-las-cuatro-sedes-en-dos-computadoras)
6. [Probar las cuatro sedes en una sola computadora](#6-probar-las-cuatro-sedes-en-una-sola-computadora)
7. [Compilar y ejecutar las pruebas automáticas](#7-compilar-y-ejecutar-las-pruebas-automáticas)
8. [Problemas frecuentes](#8-problemas-frecuentes)
9. [Referencia](#9-referencia)

---

## 1. Requisitos

Haga esto **una vez en cada computadora** que vaya a usar.

| Qué | Cómo comprobarlo | Dónde conseguirlo |
|---|---|---|
| Windows 10 u 11 | | |
| **SDK de .NET 10** | `dotnet --version` debe mostrar `10.x` | <https://dotnet.microsoft.com/download/dotnet/10.0> |
| **Git** (o descargue el proyecto en ZIP) | `git --version` | <https://git-scm.com/download/win> |
| Conexión a internet la primera vez | | RabbitMQ se descarga solo (unos 230 MB) |

Sirve Windows PowerShell 5.1 (viene con Windows) o PowerShell 7. **No necesita instalar RabbitMQ**: el proyecto trae un script que descarga una versión portátil y la ejecuta sin instalar nada.

## 2. Descargar el proyecto

Abra PowerShell y ejecute:

```powershell
git clone https://github.com/Emanuel17138/ConviTEC.git
cd ConviTEC
```

Si prefiere no usar Git, descargue el ZIP del repositorio desde GitHub (botón **Code → Download ZIP**), extráigalo y abra PowerShell dentro de la carpeta `ConviTEC`.

> Todos los comandos de esta guía se ejecutan **desde la carpeta `ConviTEC`** (la que contiene `scripts`, `Inventario` y `README.md`).

## 3. Preparar PowerShell

Windows suele bloquear los scripts descargados. Ejecute esto **en cada ventana de PowerShell nueva** antes de usar los scripts; solo vale para esa ventana y no cambia nada permanente:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
```

## 4. Inicio rápido: una sede en una computadora

Es la forma más sencilla de ver el sistema funcionando. Levanta los cuatro servicios de San José (`SEDE_SJ`) y no necesita RabbitMQ.

**Arrancar** (compila, prepara datos de demostración y arranca; la primera vez tarda un poco):

```powershell
./scripts/iniciar-sede.ps1 -Limpiar
```

Cuando termine verá `Sede SEDE_SJ en marcha`. Abra en el navegador: **<http://127.0.0.1:5301>**

**Probarlo en la web**, en este orden:

1. **Nuevo pedido**: elija un destino (por ejemplo Heredia, `HER`), agregue un producto (Pan, Café o Arroz) y envíe.
2. **Recorridos → Iniciar recorrido**: toma los pedidos pendientes.
3. **Calcular siguiente punto** y luego **Confirmar entrega** en cada pedido de la parada.
4. **Ventas**: la entrega aparece como venta, con ingresos y estadísticas.

**Prueba automática** (recorre todo el flujo contra los servicios reales y termina con `Resultado: todas las comprobaciones pasaron`):

```powershell
./scripts/prueba-integral.ps1
```

**Detener**:

```powershell
./scripts/iniciar-sede.ps1 -Detener
```

Los datos quedan en `datos-integracion/` y los registros en `datos-integracion/logs`.

## 5. Las cuatro sedes en dos computadoras

Aquí las cuatro sedes se reparten entre dos computadoras, a las que llamaremos **PC A** y **PC B**:

| | Sedes | Aloja RabbitMQ |
|---|---|---|
| **PC A** | San José (`SEDE_SJ`) y Liberia (`SEDE_LIB`) | Sí |
| **PC B** | Alajuela (`SEDE_ALA`) y Limón (`SEDE_LIM`) | No: se conecta a la PC A |

Las sedes de las dos PC se comunican **solo por RabbitMQ**. Dentro de cada sede los servicios se hablan por `127.0.0.1`.

**Antes de empezar**, compruebe que:

- Las dos PC están **en la misma red** (el mismo Wi-Fi o el mismo router).
- En **ambas** hizo los pasos 1, 2 y 3 de esta guía.
- Elegirá una **clave** para RabbitMQ. Use letras y números, **sin espacios ni símbolos** (por ejemplo `MiClave123`). La usará en las dos PC.

### Paso 1 · PC A: arrancar RabbitMQ y las dos primeras sedes

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Broker -Clave MiClave123 -Limpiar
```

Esto compila, inicia RabbitMQ escuchando en toda la red, crea el usuario `convitec` con su clave y arranca San José y Liberia.

Al principio de la salida aparece algo como esto. **Copie esa línea**, la necesita en el paso 3:

```
Desde los otros equipos use una de estas URI (-Rabbit):
  amqp://convitec:MiClave123@192.168.1.10:5672/
```

La parte `192.168.1.10` es la **IP de la PC A**. Si el equipo tiene varias, use la de la red que comparte con la PC B. También puede verla con `ipconfig` (línea *Dirección IPv4*).

### Paso 2 · PC A: permitir la conexión en el firewall

Para que la PC B alcance RabbitMQ, Windows debe dejar pasar el puerto **5672**. Pruebe primero el paso 3: es posible que Windows ya lo permita (por ejemplo si, al iniciar RabbitMQ, aceptó el aviso *"Permitir que Erlang (erl.exe) se comunique en redes privadas"*).

Si el paso 3 falla, cree la regla:

1. Abra PowerShell **como administrador**: clic derecho en el botón Inicio → **Terminal (administrador)** (o clic derecho en *Windows PowerShell* → *Ejecutar como administrador*). El título de la ventana debe decir *Administrador*.
2. Ejecute:

```powershell
New-NetFirewallRule -DisplayName "ConviTEC RabbitMQ 5672" -Direction Inbound -Protocol TCP -LocalPort 5672 -Action Allow -Profile Private,Domain
```

Si da *"Acceso denegado"*, la ventana no es de administrador: ciérrela y ábrala como se indica arriba. Y si la red de la PC A está marcada como **Pública**, cámbiela a **Privada** (Configuración → Red e internet → su red → *Tipo de perfil de red*).

### Paso 3 · PC B: comprobar que ve a la PC A

En PowerShell, dentro de la carpeta `ConviTEC` de la PC B (cambie la IP por la de la PC A):

```powershell
Test-NetConnection 192.168.1.10 -Port 5672
```

Debe aparecer `TcpTestSucceeded : True`. Si dice `False`, vaya a [Problemas frecuentes](#8-problemas-frecuentes).

### Paso 4 · PC B: arrancar las otras dos sedes

Use la línea que copió en el paso 1 (con su IP y su clave):

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_ALA,SEDE_LIM -Rabbit amqp://convitec:MiClave123@192.168.1.10:5672/ -Limpiar
```

Antes de arrancar, el script comprueba que RabbitMQ responda; si no, le dice qué revisar.

### Paso 5 · Comprobar que las cuatro sedes se ven entre sí

En **cualquiera** de las dos PC, con las cuatro sedes ya en marcha:

```powershell
./scripts/prueba-red.ps1 -Url http://127.0.0.1:5301
```

La prueba:

1. Espera a que el catálogo de la sede traiga las ofertas de las **cuatro** sedes (llegan por RabbitMQ).
2. Hace un pedido de más producto del que tiene la sede, para obligarla a pedir a otras sedes (también a las de la otra PC).
3. Comprueba que el pedido se reparte y que baja la existencia en las sedes que abastecen.

Si todo va bien verá líneas `OK` y al final:

```
Resultado: las sedes se sincronizan y se abastecen entre si por RabbitMQ.
```

La evidencia queda en `datos-sedes/evidencia-red.txt`. Úsela con datos limpios (por eso los comandos de arriba llevan `-Limpiar`): si la repite sin reiniciar, la sede ya tendrá menos stock, pero la prueba se ajusta sola.

### Paso 6 · Usar las pantallas

En cada PC, la primera sede usa el puerto **5301** y la segunda el **5311**:

| PC | Sede | Dirección |
|---|---|---|
| A | San José | <http://127.0.0.1:5301> |
| A | Liberia | <http://127.0.0.1:5311> |
| B | Alajuela | <http://127.0.0.1:5301> |
| B | Limón | <http://127.0.0.1:5311> |

Cada dirección solo funciona en la PC donde corre esa sede. En **Catálogo global** se ven las ofertas de las demás sedes; al hacer un pedido mayor que su existencia, la sede completa con las otras.

### Paso 7 · Detener

Primero la PC B y luego la PC A:

```powershell
# PC B
./scripts/sedes-equipo.ps1 -Sedes SEDE_ALA,SEDE_LIM -Detener

# PC A (con -DetenerBroker apaga también RabbitMQ)
./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Detener -DetenerBroker
```

### Reglas que hay que respetar

- **La PC A arranca primero**: Pedidos se conecta a RabbitMQ al iniciar, y el script no arranca las sedes si el broker no responde.
- Use **la misma clave** en las dos PC.
- Si la IP de la PC A cambia (por ejemplo, al reconectar el Wi-Fi), vuelva a leerla y use la nueva en el comando de la PC B.

## 6. Probar las cuatro sedes en una sola computadora

Si solo tiene una PC, puede simular las dos. Abra **dos ventanas** de PowerShell (cada una con el paso 3 hecho) en la carpeta `ConviTEC`.

**Ventana 1** (hace de PC A):

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Broker -Clave MiClave123 -Limpiar
```

**Ventana 2** (hace de PC B). Debe llevar `-SinCompilar` (la ventana 1 ya compiló y los programas en marcha bloquean los archivos) y `-DesplazamientoInicial 20` (para no repetir puertos):

```powershell
./scripts/sedes-equipo.ps1 -Sedes SEDE_ALA,SEDE_LIM -Rabbit amqp://convitec:MiClave123@127.0.0.1:5672/ -DesplazamientoInicial 20 -SinCompilar -Limpiar
```

Las cuatro webs quedan en:

| Sede | Dirección |
|---|---|
| San José | <http://127.0.0.1:5301> |
| Liberia | <http://127.0.0.1:5311> |
| Alajuela | <http://127.0.0.1:5321> |
| Limón | <http://127.0.0.1:5331> |

Compruebe con `./scripts/prueba-red.ps1 -Url http://127.0.0.1:5301`. Para detener, use los mismos comandos del paso 7 (en cualquier ventana).

## 7. Compilar y ejecutar las pruebas automáticas

Los scripts de las secciones anteriores ya compilan por usted. Si quiere compilar o probar el código aparte:

**Compilar** (desde la carpeta `ConviTEC`):

```powershell
dotnet build Inventario/ConviTEC.Inventario.slnx
dotnet build Pedidos/ConviTEC.Pedidos.slnx
dotnet build Rutas/ConviTEC.Rutas.slnx
dotnet build WebVentas/src/ConviTEC.Web
```

**Ejecutar las pruebas.** Algunas usan RabbitMQ real, así que inicie antes el broker local:

```powershell
./scripts/broker-local.ps1                       # inicia RabbitMQ (la primera vez lo descarga)
dotnet test Inventario/ConviTEC.Inventario.slnx
dotnet test Pedidos/ConviTEC.Pedidos.slnx
dotnet test Rutas/ConviTEC.Rutas.slnx
dotnet test WebVentas/tests/ConviTEC.Ventas.Tests
./scripts/broker-local.ps1 Detener               # lo detiene
```

Con RabbitMQ activo pasan las **694** pruebas (Inventario 526, Pedidos 63, Rutas 93 y Ventas 12). Si ejecuta las de Inventario o Pedidos sin el broker, fallan las que usan RabbitMQ real porque no pueden conectarse: no es un defecto del código.

Para correr solo las pruebas de cancelación de pedidos entre sedes: `dotnet test Pedidos/ConviTEC.Pedidos.slnx --filter "FullyQualifiedName~Cancelacion"` (una de ellas necesita el broker).

> No ejecute `dotnet build` ni `dotnet test` mientras haya sedes en marcha desde esta misma carpeta: los programas en ejecución bloquean sus archivos. Deténgalas primero.

## 8. Problemas frecuentes

| Qué ve | Qué hacer |
|---|---|
| *"La ejecución de scripts está deshabilitada en este sistema"* | Ejecute el comando del [paso 3](#3-preparar-powershell) en esa ventana. |
| `dotnet` no se reconoce, o `dotnet --version` no empieza con `10` | Instale el SDK de .NET **10** (enlace en [Requisitos](#1-requisitos)) y abra una ventana nueva de PowerShell. |
| *"No arranco inventario/rutas/pedidos/web"* | Casi siempre el puerto está ocupado por una ejecución anterior. Deténgala con `./scripts/iniciar-sede.ps1 -Detener` (o con `sedes-equipo.ps1 -Detener`) y reintente. El motivo está en los registros: `datos-integracion/logs` o `datos-sedes/<sede>/logs` (archivos `.err.log`). |
| *"No hay respuesta de RabbitMQ en …"* (PC B) | Revise, en orden: ① la PC A está encendida y su broker arrancó; ② la IP es la actual de la PC A; ③ las dos PC están en la misma red; ④ el firewall de la PC A permite el puerto 5672 (paso 2). |
| `Test-NetConnection` da `False` | Igual que el punto anterior. Si la PC A usa Wi-Fi de invitados o una red distinta a la de la PC B, el router puede aislar los equipos. |
| *"Acceso denegado"* al crear la regla del firewall | La ventana no es de administrador. Ábrala como se indica en el [paso 2](#paso-2--pc-a-permitir-la-conexión-en-el-firewall). |
| *"Ya hay un broker en 5672 pero solo escucha en este equipo"* | Hay un RabbitMQ anterior escuchando solo en local. Detenga ese broker (`./scripts/broker-local.ps1 Detener`, o el servicio RabbitMQ si lo instaló usted) y repita el paso 1. |
| `prueba-red.ps1` dice que faltan sedes en el catálogo | Compruebe que las **cuatro** sedes están en marcha, que usan la misma clave y el mismo broker, y espere unos segundos. |
| Datos raros o de pruebas anteriores | Arranque de nuevo con `-Limpiar`: borra los datos de esa sede y los vuelve a sembrar. |

## 9. Referencia

### Qué hace cada script

| Script | Para qué sirve |
|---|---|
| `scripts/iniciar-sede.ps1` | Arranca (o detiene) **una** sede: sus cuatro servicios. |
| `scripts/sedes-equipo.ps1` | Arranca las sedes que le tocan a **esta PC** y, si se pide, el broker. Es el que se usa en varias computadoras. |
| `scripts/broker-local.ps1` | Inicia o detiene el RabbitMQ portátil. |
| `scripts/prueba-integral.ps1` | Recorre el flujo completo de **una** sede. |
| `scripts/prueba-red.ps1` | Comprueba que las sedes se sincronizan y se abastecen entre sí. |
| `scripts/dos-sedes.ps1` | Demostración solo de Inventario: dos sedes sincronizadas por RabbitMQ (`Iniciar`, `Probar`, `Detener`). |

### Parámetros

**`sedes-equipo.ps1`**

| Parámetro | Significado |
|---|---|
| `-Sedes` | Sedes de esta PC, separadas por comas. Cada una usa 10 puertos más que la anterior. |
| `-Broker` | Esta PC aloja RabbitMQ (requiere `-Clave`). |
| `-Rabbit` | URI del RabbitMQ de otra PC: `amqp://usuario:clave@IP:5672/`. |
| `-Usuario`, `-Clave` | Usuario (por omisión `convitec`) y clave de RabbitMQ. |
| `-DesplazamientoInicial` | Suma este número a los puertos de todas las sedes (0 por omisión). |
| `-Limpiar` | Borra y vuelve a sembrar los datos de esas sedes. |
| `-SinCompilar` | No compila (úselo si ya compiló). |
| `-TiempoReal` | Rutas espera los minutos simulados de cada parada. |
| `-Detener`, `-DetenerBroker` | Detiene las sedes (y, con la segunda, el broker). |

**`iniciar-sede.ps1`**: `-Sede` (por omisión `SEDE_SJ`), `-Datos`, `-Desplazamiento`, `-Rabbit` (por omisión `ninguno`), `-Sedes`, `-Clave`, `-Limpiar`, `-SinCompilar`, `-TiempoReal` y `-Detener`. Sin `-Rabbit` ni `-Desplazamiento`, funciona como se describe en el [inicio rápido](#4-inicio-rápido-una-sede-en-una-computadora). Aquí `-Clave` es la clave interna entre los servicios de la sede; **no** es la clave de RabbitMQ y normalmente no hay que cambiarla.

**`broker-local.ps1`**: acción `Iniciar` (por omisión), `Detener` o `Estado`; con `-Red` escucha en toda la red y crea el usuario de red (`-Usuario`, `-Clave`).

**`prueba-red.ps1`**: `-Url` (la web de la sede, por omisión `http://127.0.0.1:5301`), `-Producto` (`PAN`), `-Destino` (`HER`), `-Extra` (`5`) y `-EsperaSegundos` (`60`).

### Puertos de cada sede

| Servicio | 1.ª sede de la PC | 2.ª sede de la PC |
|---|---|---|
| Inventario | 5101 | 5111 |
| Rutas | 5155 | 5165 |
| Pedidos | 5201 | 5211 |
| Web | 5301 | 5311 |

RabbitMQ usa el puerto **5672** en la PC que lo aloja.

### Dónde quedan los datos

| Qué | Dónde |
|---|---|
| Una sede con `iniciar-sede.ps1` | `datos-integracion/` |
| Sedes con `sedes-equipo.ps1` | `datos-sedes/<sede>/` (incluye `logs/`) |
| Demostración `dos-sedes.ps1` | `datos-dos-sedes/` |
| RabbitMQ portátil | `%LOCALAPPDATA%\ConviTEC\broker` |

Con todo detenido, estas carpetas se pueden borrar sin riesgo: los scripts las vuelven a crear (la del broker se descarga de nuevo).

### Estructura del proyecto

| Carpeta | Contenido |
|---|---|
| `Inventario/` | Existencias, catálogo y sincronización entre sedes. |
| `Pedidos/` | Pedidos: reparto entre sedes, reservas y cancelaciones. [Más información](Pedidos/README.md) |
| `Rutas/` | Grafo de destinos y recorridos de entrega. [Más información](Rutas/README.md) |
| `WebVentas/` | La web del dependiente, ventas y estadísticas. [Más información](WebVentas/README.md) |
| `scripts/` | Scripts de esta guía y datos de demostración. |

### Ejecutar Inventario por separado

```powershell
cd Inventario
dotnet run --project src/ConviTEC.Inventario.Api -- --sede SEDE_LIB --datos .\datos\lib --url http://localhost:5001 --remotas SEDE_SJ --rabbitmq amqp://guest:guest@localhost:5672/
```

Opciones: `--sede`, `--datos`, `--url`, `--remotas` (lista separada por comas) y `--rabbitmq` (con `ninguno` la sede no usa RabbitMQ). También se pueden dar con las variables `CONVITEC_SEDE`, `CONVITEC_DATOS`, `CONVITEC_URL`, `CONVITEC_REMOTAS` y `CONVITEC_RABBITMQ`.

### Cómo se conectan los servicios de una sede

```
navegador ──► Web (5301) ──► Inventario (5101)
                   │
                   ├──────► Pedidos (5201) ──► Inventario de cada sede (stock, por RabbitMQ entre sedes)
                   │              │
                   └──────► Rutas (5155) ◄───┘   (Rutas pide a Pedidos los pendientes y le avisa de las entregas;
                                                   Pedidos envía la venta a la Web)
```

El detalle de cada módulo está en su propio README (tabla de arriba).
