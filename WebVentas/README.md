# Web, ventas y estadísticas de ConviTEC

La pantalla del dependiente usa el backend de su sede. El historial empieza vacío. Cada entrega que Pedidos confirma incorpora sus precios históricos y el tiempo acumulado desde la salida. El catálogo global muestra las ofertas que Inventario ya recibió de otras sedes.

## Ejecutar desde la raíz del repositorio

Requiere el SDK de .NET 10. La interfaz usa HTML, CSS y módulos JavaScript incluidos en el proyecto.

```powershell
dotnet build WebVentas/src/ConviTEC.Web
dotnet test WebVentas/tests/ConviTEC.Ventas.Tests
dotnet run --project WebVentas/src/ConviTEC.Web -- --sede SJ --datos ./datos --urls http://127.0.0.1:5301
```

Abra [la web de San José](http://127.0.0.1:5301). En otra instancia use su código y un puerto propio. El proceso resuelve la raíz relativa desde su directorio de trabajo. Para conservar los datos entre distintos lanzadores, pase una ruta absoluta en `--datos`. Cada registro queda bajo `<datos>/<sede>/ventas`. Un bloqueo de archivo impide arrancar dos escritores sobre el mismo directorio de ventas.

### Conectar las pantallas a los compañeros

Configure en el proceso web los puertos reales de los tres servicios **de la misma sede**. Por ejemplo, si escuchan en 5101, 5155 y 5201 respectivamente, defina estas variables en PowerShell antes de ejecutar la web.

```powershell
$env:Modulos__Inventario = 'http://localhost:5101'
$env:Modulos__Rutas = 'http://localhost:5155'
$env:Modulos__Pedidos = 'http://localhost:5201'
```

La web expone al navegador un solo origen bajo `/api/v1`. Los adaptadores aceptan direcciones de loopback, conservan los códigos de error de los servicios y muestran 503 si una dependencia está ausente. El puerto de Rutas debe usar el perfil HTTP o la URL HTTPS que atiende realmente. Cada instancia de Inventario y Pedidos debe estar configurada con la misma sede que su web. Para pedidos y recorridos, la web también comprueba el campo `sedeId` antes de devolver registros.

| Vista | Operación del dependiente |
|---|---|
| Inventario local | Consultar existencias, reservadas y disponibles. Reponer una cantidad entera positiva y verificar el saldo confirmado. |
| Catálogo global | Consultar precio, categoría y oferta por sede. Una oferta de cero indica agotado. Una sede ausente carece de oferta conocida. |
| Nuevo pedido | Elegir destino, agregar líneas y enviar. Ante una respuesta perdida, reintentar desde la misma pestaña conserva el UUID incluso tras recargar. |
| Historial de pedidos | Abrir un pedido para consultar sede, estado, motivo, precios y proveedoras. La consulta se repite durante la reserva, confirmación o cancelación. |
| Entregas pendientes | Consultar los pedidos pendientes de despacho o en reparto y sus productos. |
| Recorridos | Abrir una salida y consultar paradas, caminos y tiempos. «Calcular siguiente punto» hace una lectura. |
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

## Comprobación para la defensa

1. Ejecutar las pruebas. El escenario de pan y café registra 4 panes a ₡500 en 20 minutos y un café a ₡3 000 en 60 minutos. Verificar ₡5 000 de ingresos, pan primero por unidades y café como estrella.
2. En el ranking ascendente verificar café a ₡50/min y pan a ₡100/min. La prueba de precisión añade dos pedidos que muestran ₡333,33/min con rendimientos exactos distintos.
3. Repetir la entrega tras reiniciar. El importe, las unidades y la cantidad de ventas conservan sus valores.
4. Con los servicios de los tres compañeros en marcha, crear un pedido y seguirlo hasta la entrega. Abrir una segunda sede para comprobar el aislamiento del historial. Esta última demostración requiere el emisor real de Pedidos, los cortes de Rutas y RabbitMQ para el inventario distribuido.

Las pruebas de dominio usan archivos temporales reales. Las de HTTP ejecutan el pipeline de ASP.NET Core y sustituyen el transporte de red para controlar los casos de error y la respuesta de otra sede. [Diseño y UML del módulo](diseno.md)
