# Web, ventas y estadísticas de ConviTEC

La pantalla del dependiente usa el backend de su sede. El historial empieza vacío. Cada entrega que Pedidos confirma incorpora sus precios históricos y el tiempo acumulado desde la salida. El catálogo global muestra las ofertas que Inventario ya recibió de otras sedes.

## Ejecutar desde la raíz del repositorio

Requiere el SDK de .NET 10. La interfaz usa HTML, CSS y módulos JavaScript incluidos en el proyecto.

```powershell
dotnet build WebVentas/src/ConviTEC.Web
dotnet test WebVentas/tests/ConviTEC.Ventas.Tests
dotnet run --project WebVentas/src/ConviTEC.Web -- --sede SJ --datos ./datos --urls http://127.0.0.1:5301
```

Abra [la web de San José](http://127.0.0.1:5301). En otra instancia use su código y un puerto propio. Con `dotnet run` el directorio de trabajo es la carpeta del proyecto, así que `./datos` queda en `WebVentas/src/ConviTEC.Web/datos`, que Git ignora. Para conservar los datos entre distintos lanzadores, pase una ruta absoluta en `--datos`. Cada registro queda bajo `<datos>/<sede>/ventas`. Un bloqueo de archivo impide arrancar dos escritores sobre el mismo directorio de ventas. Si el arranque falla (sede inválida, directorio ocupado o archivo de ventas dañado), la web imprime el motivo y termina con código 1.

### Conectar las pantallas a los compañeros

Lo más sencillo es `./scripts/iniciar-sede.ps1 -Limpiar` desde la raíz: arranca Inventario, Rutas, Pedidos y esta web ya configurados (ver [la guía de integración](../docs/integracion.md)). Para conectarlos a mano, defina en el proceso web las direcciones de los tres servicios **de la misma sede**:

```powershell
$env:Modulos__Inventario = 'http://127.0.0.1:5101'
$env:Modulos__Rutas = 'http://127.0.0.1:5155'
$env:Modulos__Pedidos = 'http://127.0.0.1:5201'
$env:CONVITEC_CLAVE_ENTREGAS = 'clave'   # la misma que usa Pedidos para enviar las entregas
dotnet run --project WebVentas/src/ConviTEC.Web -- --sede SEDE_SJ --datos <datos-web> --urls http://127.0.0.1:5301
```

La web expone al navegador un solo origen bajo `/api/v1`. Los adaptadores aceptan direcciones de loopback, conservan los códigos de error de los servicios y muestran 503 si una dependencia está ausente. Para pedidos y recorridos, la web comprueba además el campo `sedeId` antes de devolver registros, y al iniciar un recorrido la sede la fija la instancia, no el navegador. Todas las piezas de una sede deben usar el mismo código. Rutas fija `SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA` y `SEDE_LIM` en `rutas.json`, así que la configuración integrada usa `SEDE_SJ`. Con `--sede SJ` la web sigue funcionando, pero descarta los recorridos de Rutas (los considera de otra sede) y responde 404 al abrirlos. Inventario no incluye `sedeId` en sus respuestas, así que la web no puede filtrarlo: la coincidencia de sede en Inventario depende de la configuración.

| Vista | Operación del dependiente |
|---|---|
| Inventario local | Consultar existencias, reservadas y disponibles. Reponer una cantidad entera positiva y verificar el saldo confirmado. |
| Catálogo global | Consultar precio, categoría y oferta por sede. Una oferta de cero indica agotado. Una sede ausente carece de oferta conocida. |
| Nuevo pedido | Elegir destino, agregar líneas y enviar. Ante una respuesta perdida, reintentar desde la misma pestaña conserva el UUID incluso tras recargar. |
| Historial de pedidos | Abrir un pedido para consultar sede, estado, motivo, precios y proveedoras. La consulta se repite durante la reserva, confirmación o cancelación. |
| Entregas pendientes | Consultar los pedidos pendientes de despacho o en reparto y sus productos. |
| Recorridos | «Iniciar recorrido» toma los pedidos pendientes de despacho hasta ahora (reintentar tras un fallo repite el mismo recorrido). Abrir una salida y consultar paradas, caminos y tiempos. «Calcular siguiente punto» no confirma nada, pero Rutas fija y guarda esa parada como la que está en proceso; repetir la consulta devuelve la misma. Un botón «Confirmar entrega» por pedido avisa a Rutas, que lo comunica a Pedidos, y la venta aparece en Ventas. |
| Ventas | Consultar ventas entregadas, ingresos, unidades vendidas, estrella por ingresos y rendimiento ascendente. Un pedido de cero minutos figura como «Sin traslado». |

### Entrega desde Pedidos

Dentro de un host común, inyecte `IPuertoVentas` e invoque `RegistrarVenta(VentaEntregada)`. El host web registra el puerto en inyección de dependencias. En procesos separados de la misma sede, está disponible el adaptador opcional `POST /interno/v1/entregas`. Se habilita definiendo `CONVITEC_CLAVE_ENTREGAS` en el entorno del servidor. Pedidos envía el mismo valor en el encabezado `X-ConviTEC-Entregas` desde loopback. La clave corresponde a la instancia y permanece en los procesos del backend.

```json
{
  "pedidoId": "10000000-0000-4000-8000-000000000001",
  "sedeId": "SJ",
  "recorridoId": "30000000-0000-4000-8000-000000000001",
  "destinoId": "HER",
  "entregadoEn": "2026-11-25T11:20:00-06:00",
  "minutosTraslado": 20,
  "lineas": [{"productoId":"CAF","nombre":"Café","cantidad":2,"precioUnitarioCentimos":150000}],
  "totalCentimos": 300000
}
```

Pedidos debe persistir primero el estado ENTREGADO y la intención de venta. El acuse 200 devuelve `{"pedidoId":"…"}`. Ante una interrupción de escritura o comunicación, Pedidos reenvía el evento original. Una clave reutilizada con contenido distinto devuelve 409. Una sede, importe o línea inválida devuelve 400. Las consultas del navegador nunca invocan este puerto.

## Estado de la integración

Los cuatro módulos están integrados en la rama `integracion` y se ejecutan juntos con `./scripts/iniciar-sede.ps1`. El detalle de cada contrato y de lo que se cambió en cada módulo está en [docs/integracion.md](../docs/integracion.md). Para esta web:

| Pieza | Situación |
|---|---|
| Inventario | Existencias, reposición y catálogo funcionan. Los comandos de stock de Pedidos llegan por HTTP (`POST /interno/v1/comandos-stock`) o por RabbitMQ. Con `--remotas` y sin broker, el catálogo responde 503 `CATALOGO_INICIALIZANDO` hasta tener la primera instantánea de cada sede o un `catalogo-replicado.json` válido. |
| Pedidos | `POST/GET /api/v1/pedidos`, `/pendientes` y `/{id}` con la forma que lee la web. Al confirmarse la entrega envía `POST /interno/v1/entregas` a esta web (con reintentos). |
| Rutas | Destinos, recorridos, siguiente parada, iniciar recorrido y confirmar entrega. |
| Ventas | La entrega la emite Pedidos. El script `scripts/demo-entregas.ps1` sigue sirviendo para probar este módulo sin los demás. |

### Datos de Inventario

El `--datos` de Inventario es el directorio de la propia sede. El de esta web es la raíz y agrega `<sede>/ventas`. Los archivos de `Inventario/datos/ejemplo` no sirven sin editar para una sola sede: `existencias-iniciales.json` pertenece a `LIB` y `catalogo-replicado.json` a `SJ`. El script de arranque siembra datos de demostración en `scripts/datos-demo` con el código de sede elegido.

### Si Windows bloquea el ensamblado

El mensaje «Una directiva de Control de aplicaciones bloqueó este archivo (0x800711C7)» aparece cuando Smart App Control está activo: bloquea, de forma intermitente, archivos recién compilados y sin firma (el `.exe` auxiliar que usa `dotnet run` y los DLL de pruebas). El detalle está en el registro `Microsoft-Windows-CodeIntegrity/Operational`. `scripts/iniciar-sede.ps1` evita el `.exe` y lanza cada servicio con `dotnet <archivo>.dll`, que no se bloquea. Si un DLL de pruebas se bloquea, vuelva a compilar y repita o ejecute las pruebas en otro equipo o en Linux. Smart App Control se puede revisar en Seguridad de Windows → Control de aplicaciones y navegador. No se desactiva desde el código.

## Comprobación para la defensa

### Este módulo solo: emisor simulado

Para probar Ventas sin los demás módulos, `scripts/demo-entregas.ps1` hace el papel de Pedidos contra el endpoint real. Envía el caso del pan y el café, reenvía cada entrega y verifica los totales. Salir con código 0 significa que todo coincidió. Acepta `-Url` y `-Sede` (por defecto `http://127.0.0.1:5301` y `SJ`) y funciona en Windows PowerShell 5.1 y en PowerShell 7. Es una herramienta de prueba, no sustituye la demostración con el módulo real.

```powershell
$env:CONVITEC_CLAVE_ENTREGAS = 'clave-de-prueba'
dotnet run --project WebVentas/src/ConviTEC.Web -- --sede SJ --datos C:\convitec-datos --urls http://127.0.0.1:5301
# En otra terminal:
./WebVentas/scripts/demo-entregas.ps1 -Clave 'clave-de-prueba'
```

Detenga la web, arránquela de nuevo con los mismos argumentos y ejecute el script otra vez. Los totales no deben cambiar. Después abra `http://127.0.0.1:5301` para ver el panel de ventas.

1. Ejecutar las pruebas. El escenario de pan y café registra 4 panes a ₡500 en 20 minutos y un café a ₡3 000 en 60 minutos. Verificar ₡5 000 de ingresos, pan primero por unidades y café como estrella.
2. En el ranking ascendente verificar café a ₡50/min y pan a ₡100/min. La prueba de precisión añade dos pedidos que muestran ₡333,33/min con rendimientos exactos distintos.
3. Repetir la entrega tras reiniciar. El importe, las unidades y la cantidad de ventas conservan sus valores.
4. Con los cuatro servicios en marcha (`./scripts/iniciar-sede.ps1 -Limpiar`), `./scripts/prueba-integral.ps1` crea los dos pedidos, los despacha en dos recorridos reales (pan a Heredia = 20 min, café a Paraíso = 60 min), confirma las entregas y comprueba stock, estados y estadísticas. La misma secuencia se puede hacer a mano en las pantallas. Para el aislamiento entre sedes, abrir otra instancia de esta web con otro `--sede` y otro `--datos`: no ve las ventas de la primera.

Las pruebas de dominio usan archivos temporales reales. Las de HTTP ejecutan el pipeline de ASP.NET Core y sustituyen el transporte de red para controlar los casos de error y la respuesta de otra sede. [Diseño y UML del módulo](diseno.md)
