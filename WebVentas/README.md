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

Configure en el proceso web los puertos reales de los tres servicios **de la misma sede**. Por ejemplo, si escuchan en 5101, 5155 y 5201 respectivamente, defina estas variables en PowerShell antes de ejecutar la web.

```powershell
$env:Modulos__Inventario = 'http://localhost:5101'
$env:Modulos__Rutas = 'http://localhost:5155'
$env:Modulos__Pedidos = 'http://localhost:5201'
```

La web expone al navegador un solo origen bajo `/api/v1`. Los adaptadores aceptan direcciones de loopback, conservan los códigos de error de los servicios y muestran 503 si una dependencia está ausente. El puerto de Rutas debe usar el perfil HTTP o la URL HTTPS que atiende realmente. Cada instancia de Inventario y Pedidos debe estar configurada con la misma sede que su web. Rutas no permite elegir su sede: `rutas.json` fija `SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA` y `SEDE_LIM`. La combinación verificada para San José es usar `SEDE_SJ` en la web y en Inventario:

```powershell
# Inventario (el directorio de datos debe tener "sedeId": "SEDE_SJ" en existencias-iniciales.json)
dotnet run --project Inventario/src/ConviTEC.Inventario.Api -- --sede SEDE_SJ --datos <datos-inventario> --url http://localhost:5101
# Rutas
dotnet run --project Rutas/src/ConviTEC.Rutas.Api --launch-profile http
# Esta web
$env:Modulos__Inventario = 'http://localhost:5101'
$env:Modulos__Rutas = 'http://localhost:5155'
dotnet run --project WebVentas/src/ConviTEC.Web -- --sede SEDE_SJ --datos <datos-web> --urls http://127.0.0.1:5303
```

Con `--sede SJ` la web sigue funcionando, pero descarta los recorridos de Rutas (el filtro por `sedeId` los considera de otra sede) y responde 404 al abrirlos. Inventario no incluye `sedeId` en sus respuestas, así que la web no puede filtrarlo: la coincidencia de sede en Inventario depende de la configuración. Para pedidos y recorridos, la web también comprueba el campo `sedeId` antes de devolver registros.

| Vista | Operación del dependiente |
|---|---|
| Inventario local | Consultar existencias, reservadas y disponibles. Reponer una cantidad entera positiva y verificar el saldo confirmado. |
| Catálogo global | Consultar precio, categoría y oferta por sede. Una oferta de cero indica agotado. Una sede ausente carece de oferta conocida. |
| Nuevo pedido | Elegir destino, agregar líneas y enviar. Ante una respuesta perdida, reintentar desde la misma pestaña conserva el UUID incluso tras recargar. |
| Historial de pedidos | Abrir un pedido para consultar sede, estado, motivo, precios y proveedoras. La consulta se repite durante la reserva, confirmación o cancelación. |
| Entregas pendientes | Consultar los pedidos pendientes de despacho o en reparto y sus productos. |
| Recorridos | Abrir una salida y consultar paradas, caminos y tiempos. «Calcular siguiente punto» no confirma nada, pero Rutas fija y guarda esa parada como la que está en proceso. Repetir la consulta devuelve la misma parada. |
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

## Estado de la integración (revisado el 2026-12-01)

Se comparó este módulo con lo que existía en GitHub ese día: `main` y `development` solo contienen el commit inicial, `Pedidos` no tiene código, `Inventario` llega a RF03 y `Rutas` implementa grafo, recorridos y API de consulta.

| Pieza | Situación en GitHub | Efecto en esta web |
|---|---|---|
| Inventario | `GET /api/v1/inventario`, `POST …/reposiciones` y `GET /api/v1/catalogo` coinciden con los campos que usa la web. | Existencias, reservadas, disponibles, reposición y catálogo funcionan. Con `--remotas`, el catálogo responde 503 `CATALOGO_INICIALIZANDO` hasta recibir la instantánea de cada sede (RabbitMQ) o hasta que exista un `catalogo-replicado.json` válido. |
| Pedidos | No hay código ni endpoints (`POST/GET /api/v1/pedidos`). | Nuevo pedido, historial y pendientes devuelven 503 «Sin respuesta válida del módulo Pedidos». |
| Rutas | Solo consulta: `GET destinos`, `recorridos`, `recorridos/{id}` y `…/siguiente`. Ningún endpoint inicia un recorrido ni confirma una entrega, y su puerto hacia Pedidos es `PuertoPedidosNoDisponible`, que siempre falla. | Se listan destinos. La lista de recorridos queda vacía y no hay forma de confirmar una entrega desde la web. |
| Ventas | Ninguna rama llama a `RegistrarVenta` ni a `POST /interno/v1/entregas`. | El historial permanece vacío hasta que Pedidos emita la entrega. Se puede probar enviando el evento a mano. |
| Identificadores de sede | Rutas usa `SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA` y `SEDE_LIM` (`rutas.json`). Inventario y esta web usan `SJ`, `LIB` y `ALA`. | La web compara `sedeId` con `--sede`, así que con `SJ` descarta todos los recorridos de Rutas y responde 404 al abrirlos. Verificado: arrancar la web y Inventario con `SEDE_SJ` funciona sin cambiar código ajeno. El cambio de fondo (un código único en todos los módulos) lo deben decidir los cuatro integrantes. |
| Identificadores de pedido y recorrido | Rutas acepta texto libre (`PED-001`). Ventas exige UUID. | Pedidos debe generar UUID para ambos y pasarlos a Rutas. |

Cambios que hay que coordinar:

- **Rutas.** Unificar `sedeId` con el resto. Exponer algo equivalente a `POST /api/v1/recorridos` (`ServicioRecorridos.IniciarRecorrido`) y a una confirmación por pedido (`RegistrarEntrega`). Sustituir `PuertoPedidosNoDisponible` por un adaptador HTTP hacia Pedidos. Esos endpoints y la ruta son una propuesta de este módulo, porque en la rama no hay contrato escrito para ellos.
- **Pedidos.** Implementar las rutas de la tabla y `IPuertoPedidos` (`TomarPendientes`, `RegistrarEntrega`). Al recibir `RegistrarEntrega` debe persistir ENTREGADO y la intención de venta, completar sede, líneas con precios históricos y total, y enviar `POST /interno/v1/entregas` con la clave del encabezado, tal como se describe arriba. `minutosTraslado` es `Entrega.MinutosTraslado` y `entregadoEn` es `Entrega.EntregadoEn`.
- **Pedidos, forma de la respuesta.** La web lee `pedidoId`, `sedeId`, `estado`, `motivo{codigo,mensaje}`, `destinoId`, `creadoEn`, `totalCentimos`, `lineas[{productoId,nombre,cantidad,precioUnitarioCentimos}]` y `asignaciones[{sedeId,productoId,cantidad}]`. `POST /api/v1/pedidos` recibe `{solicitudId,destinoId,lineas[{productoId,cantidad}]}`. Un reintento con el mismo `solicitudId` debe devolver el pedido original sin crear otro. Si `sedeId` falta, la web oculta el registro.

### Arranque de Inventario y Rutas

El `--datos` de Inventario es el directorio de la propia sede. El de esta web es la raíz y agrega `<sede>/ventas`, por lo que ambos pueden compartir `datos/SJ`. Los archivos de `Inventario/datos/ejemplo` no sirven sin editar para una sola sede: `existencias-iniciales.json` pertenece a `LIB` y `catalogo-replicado.json` a `SJ`. Hay que copiarlos y cambiar su `sedeId` por el de la instancia. Rutas debe iniciarse con `--launch-profile http`. El perfil `https` redirige y la web no sigue redirecciones.

### Si Windows bloquea el ensamblado

El mensaje «Una directiva de Control de aplicaciones bloqueó este archivo (0x800711C7)» aparece cuando Smart App Control está activo. Bloquea los DLL sin firma que compila `dotnet`, incluidos los de las pruebas. El detalle está en el registro `Microsoft-Windows-CodeIntegrity/Operational`. La web no puede arrancar en ese equipo. Hay que ejecutarla en otro equipo o en un entorno Linux. Smart App Control se puede revisar en Seguridad de Windows → Control de aplicaciones y navegador. No se desactiva desde el código.

## Comprobación para la defensa

### Sin Pedidos: emisor simulado

Mientras Pedidos no llame a Ventas, `scripts/demo-entregas.ps1` hace su papel contra el endpoint real. Envía el caso del pan y el café, reenvía cada entrega y verifica los totales. Salir con código 0 significa que todo coincidió. Acepta `-Url` y `-Sede` (por defecto `http://127.0.0.1:5301` y `SJ`) y funciona en Windows PowerShell 5.1 y en PowerShell 7. Es una herramienta de prueba, no sustituye la demostración con el módulo real.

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
4. Con los servicios de los tres compañeros en marcha, crear un pedido y seguirlo hasta la entrega. Abrir una segunda sede para comprobar el aislamiento del historial. Esta última demostración requiere el emisor real de Pedidos, los cortes de Rutas y RabbitMQ para el inventario distribuido.

Las pruebas de dominio usan archivos temporales reales. Las de HTTP ejecutan el pipeline de ASP.NET Core y sustituyen el transporte de red para controlar los casos de error y la respuesta de otra sede. [Diseño y UML del módulo](diseno.md)
