# Pedidos — ConviTEC

Módulo de pedidos de una sede (C#, .NET 10). Recibe el pedido del dependiente, elige qué sedes lo abastecen con el catálogo global, valida la ruta, reserva y confirma el stock, lo entrega a Rutas para el reparto y, al entregarlo, registra la venta. Cómo ejecutarlo junto con los demás módulos: [README principal](../README.md).

## Estructura

| Proyecto | Contenido |
|---|---|
| `src/ConviTEC.Pedidos` | Dominio y puertos: `ServicioPedidos` (la saga), `ModelosPedido`, `RepositorioPedidosJson`, clientes de stock (`ClienteStockPedidosHttp`, `ClienteStockPedidosRabbit`), de catálogo, de Rutas y de Ventas |
| `src/ConviTEC.Pedidos.Api` | API HTTP (`ServidorPedidos`) y tareas de fondo |
| `tests/ConviTEC.Pedidos.Tests` | 63 pruebas: el servicio con dobles, la API sobre Kestrel y las de cancelación contra Inventarios reales (archivos, HTTP y RabbitMQ) |

```powershell
dotnet build Pedidos/ConviTEC.Pedidos.slnx
dotnet test Pedidos/ConviTEC.Pedidos.slnx
```

## Ejecutar

```powershell
$env:CONVITEC_CLAVE_INTERNA = 'clave'; $env:CONVITEC_CLAVE_ENTREGAS = 'clave'
dotnet run --project Pedidos/src/ConviTEC.Pedidos.Api -- --sede SEDE_SJ --datos ./datos --urls http://127.0.0.1:5201 `
  --inventarios SEDE_SJ=http://127.0.0.1:5101 --rutas http://127.0.0.1:5155 --ventas http://127.0.0.1:5301
```

`--inventarios` lista `SEDE=url` de cada Inventario (la de la propia sede es obligatoria y de ella sale el catálogo). Con `--rabbitmq amqp://…` (y `--sedes`) el stock viaja por RabbitMQ en lugar de HTTP. Cada opción tiene su variable `CONVITEC_*` (`SEDE`, `DATOS`, `INVENTARIOS`, `RUTAS`, `VENTAS`, `RABBITMQ`, `SEDES`). Los pedidos quedan en `<datos>/<sede>/pedidos/pedidos.json`; un solo proceso puede escribir en ese directorio. Más sencillo: `./scripts/iniciar-sede.ps1` desde la raíz.

## API para la web (`/api/v1`)

| Operación | Respuesta |
|---|---|
| `POST /pedidos` con `{solicitudId, destinoId, lineas:[{productoId, cantidad}]}` | `201` con el pedido (`200` si la `solicitudId` ya existía, sin crear otro). `400` datos o producto inválido, `409 CLAVE_REUTILIZADA` si la solicitud ya se usó con otro contenido, `503 DEPENDENCIA_NO_DISPONIBLE` si Inventario o Rutas no responden (no se crea nada y se puede reintentar la misma solicitud) |
| `GET /pedidos`, `GET /pedidos/pendientes`, `GET /pedidos/{id}` | Historial (más reciente primero), pedidos por despachar o en reparto, detalle. `404 PEDIDO_DESCONOCIDO` |

El pedido trae `pedidoId`, `solicitudId`, `sedeId`, `estado`, `motivo{codigo,mensaje}` (si está cancelado o en revisión), `destinoId`, `creadoEn`, `totalCentimos`, `lineas[{productoId,nombre,cantidad,precioUnitarioCentimos}]`, `asignaciones[{sedeId,productoId,cantidad}]` y, ya entregado, `recorridoId`, `entregadoEn` y `minutosTraslado`.

Estados: `RESERVANDO`, `CONFIRMANDO`, `PENDIENTE_DESPACHO`, `EN_REPARTO`, `ENTREGADO`, `CANCELANDO`, `CANCELADO`, `REQUIERE_REVISION`.

## Canal interno con Rutas

Solo desde loopback y con el encabezado `X-ConviTEC-Interno` (`CONVITEC_CLAVE_INTERNA`); sin esa variable los endpoints no existen.

| Operación | Efecto |
|---|---|
| `POST /interno/v1/recorridos/{recorridoId}/cargas` `{corteEn}` | Devuelve `[{pedidoId, destinoId}]` de los pendientes creados hasta el corte y los pasa a `EN_REPARTO`. Repetirla con el mismo recorrido devuelve lo mismo |
| `POST /interno/v1/entregas` `{pedidoId, recorridoId, destinoId, entregadoEn, minutosTraslado}` | Guarda `ENTREGADO`, envía la venta a Ventas y responde `{pedidoId, estado}`. Repetirla es inocua; con otros datos, `409` |

## Qué hace ante los fallos

La cancelación es **completa y conciliada**: el pedido solo pasa a `CANCELADO` cuando cada sede proveedora acusó que el pedido ya no tiene efecto en su inventario.

- **Reserva rechazada o sin respuesta.** Se cancela y se revierte lo que haya hecho cada sede. Una sede que rechazó de verdad no retuvo nada; una que no respondió pudo haber reservado, así que también se le pide revertir.
- **Confirmación fallida en una sede.** Aunque otra sede ya haya descontado su parte, el pedido se cancela y se **devuelve** ese descuento con `stock.revertir` (ver [Inventario](../Inventario/docs/lotes-reserva.md#stockrevertir-compensación-para-cancelar-un-pedido)). Caso de aceptación: San José 5 cafés, Liberia 2, se piden 7; San José confirma y Liberia falla → `CANCELADO` (`CONFIRMACION_FALLIDA`), San José vuelve a 5, Liberia a 2, nada reservado y ninguna venta.
- **Rechazo real vs. respuesta perdida.** Si la sede responde que no confirmó, su stock no se tocó. Si no responde, pudo aplicar el descuento y perderse el acuse: la fase queda en `ConfirmacionEnviada` y la reversión la trata como posiblemente descontada. `stock.revertir` resuelve los dos casos porque actúa según el estado real del lote en la sede.
- **Progreso guardado.** Cada pedido guarda `progreso[{sedeId, fase}]` (`Pendiente → ReservaEnviada → Reservada → ConfirmacionEnviada → Confirmada → Conciliada`). La fase se guarda **antes** de llamar a la sede y al conocer su respuesta, y la API la expone como `conciliacion`.
- **Sede caída durante la cancelación.** El pedido sigue `CANCELANDO` (con el motivo original y «Conciliación pendiente con …») y la tarea de fondo lo reintenta cada 3 s solo con las sedes aún no conciliadas. No vuelve a pedir nada a las ya conciliadas.
- **Reinicio.** Al arrancar, `RecuperarAsync` retoma cada pedido por su progreso: lo que quedó `RESERVANDO` se cancela revirtiendo, lo que quedó `CANCELANDO` continúa la conciliación y lo que quedó `CONFIRMANDO` retoma la confirmación donde iba (y si falla, cancela y devuelve también lo ya confirmado). Repetir la recuperación no duplica devoluciones porque `stock.revertir` es idempotente en Inventario.
- **`REQUIERE_REVISION`** queda solo para un caso real de intervención: una sede **rechazó** revertir (responde un código de error, no solo silencio). Ver `LIBERACION_INCOMPLETA`.
- Si Ventas no responde al entregar, la entrega queda registrada y la venta se reenvía cada 3 s hasta que se confirme.

Los pedidos guardados antes de existir `progreso` se cargan igual: el progreso se deduce de su estado.
