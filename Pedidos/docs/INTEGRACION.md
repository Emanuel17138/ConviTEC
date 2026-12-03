# Integración del módulo Pedidos

## Contexto original (rama `feature/pedidos`)

- Inventario define `ClienteInventario`, `LineaReserva`, `ResultadoStock`, `Sobre`, `CodificadorSobre`, `TopologiaConvitec` y el adaptador `PublicadorRabbit`.
- El contrato de stock usa `stock.reservar`, `stock.confirmar`, `stock.liberar` y `stock.resultado`.
- Rutas expone actualmente `GET /api/v1/destinos`, `GET /api/v1/recorridos` y consultas de recorridos existentes. No se encontró un endpoint que reciba sede origen + destino y responda si hay camino.

## Endpoint de validación en Rutas

Ya existe: `GET /api/v1/rutas/validar?origen=SEDE_SJ&destino=HER` responde `{ "alcanzable": true }` y ejecuta la búsqueda de camino del grafo (no basta con que el destino aparezca en `/api/v1/destinos`). El origen puede ser una sede o un nodo. Un fallo de comunicación con Rutas no se interpreta como «sin ruta»: Pedidos responde 503 sin crear el pedido.

## Configuración

Ver el [README de Pedidos](../README.md) y la [guía de integración](../../docs/integracion.md). La sede propia debe ser el código común de las sedes (en la demostración, `SEDE_SJ`), y la sede proveedora de cada línea sale del catálogo global de Inventario: este módulo no inventa qué sede tiene stock.

## Cancelación completa (antes «límite transaccional»)

Antes, el contrato de stock no permitía deshacer una confirmación ya aplicada y un pedido repartido entre sedes quedaba `REQUIERE_REVISION` con descuento parcial. Se resolvió con una operación compensatoria en Inventario, `stock.revertir`, y una cancelación conciliada en Pedidos: ver el [README de Pedidos](../README.md#qué-hace-ante-los-fallos), [`Inventario/docs/lotes-reserva.md`](../../Inventario/docs/lotes-reserva.md) y las pruebas `CancelacionMultisedeTests` y `CancelacionTransportesTests`.
