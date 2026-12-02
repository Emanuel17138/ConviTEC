# Pedidos — ConviTEC

Módulo de pedidos de una sede (C#, .NET 10). Recibe el pedido del dependiente, elige qué sedes lo abastecen con el catálogo global, valida la ruta, reserva y confirma el stock, lo entrega a Rutas para el reparto y, al entregarlo, registra la venta. Integración completa: [docs/integracion.md](../docs/integracion.md).

## Estructura

| Proyecto | Contenido |
|---|---|
| `src/ConviTEC.Pedidos` | Dominio y puertos: `ServicioPedidos` (la saga), `ModelosPedido`, `RepositorioPedidosJson`, clientes de stock (`ClienteStockPedidosHttp`, `ClienteStockPedidosRabbit`), de catálogo, de Rutas y de Ventas |
| `src/ConviTEC.Pedidos.Api` | API HTTP (`ServidorPedidos`) y tareas de fondo |
| `tests/ConviTEC.Pedidos.Tests` | 54 pruebas: el servicio con dobles de los demás módulos y la API sobre Kestrel |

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

- Una reserva rechazada o sin respuesta cancela el pedido y libera las reservas hechas (también la de la sede que no respondió, por si quedó hecha).
- Si falla una liberación, o una confirmación después de otra exitosa, el pedido queda `REQUIERE_REVISION`: el contrato de stock no permite deshacer una confirmación. Ver [límite transaccional](docs/INTEGRACION.md).
- Al reiniciar, lo que quedó `RESERVANDO` o `CANCELANDO` se cancela liberando todo, y lo que quedó `CONFIRMANDO` repite la confirmación (es idempotente).
- Si Ventas no responde al entregar, la entrega queda registrada y la venta se reenvía cada 3 s hasta que se confirme.
