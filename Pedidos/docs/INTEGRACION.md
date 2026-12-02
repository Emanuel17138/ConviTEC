# Integración del módulo Pedidos

## Contexto original (rama `feature/pedidos`)

- Inventario define `ClienteInventario`, `LineaReserva`, `ResultadoStock`, `Sobre`, `CodificadorSobre`, `TopologiaConvitec` y el adaptador `PublicadorRabbit`.
- El contrato de stock usa `stock.reservar`, `stock.confirmar`, `stock.liberar` y `stock.resultado`.
- Rutas expone actualmente `GET /api/v1/destinos`, `GET /api/v1/recorridos` y consultas de recorridos existentes. No se encontró un endpoint que reciba sede origen + destino y responda si hay camino.

## Endpoint de validación en Rutas

Ya existe: `GET /api/v1/rutas/validar?origen=SEDE_SJ&destino=HER` responde `{ "alcanzable": true }` y ejecuta la búsqueda de camino del grafo (no basta con que el destino aparezca en `/api/v1/destinos`). El origen puede ser una sede o un nodo. Un fallo de comunicación con Rutas no se interpreta como «sin ruta»: Pedidos responde 503 sin crear el pedido.

## Configuración

Ver el [README de Pedidos](../README.md) y la [guía de integración](../../docs/integracion.md). La sede propia debe ser el código común de las sedes (en la demostración, `SEDE_SJ`), y la sede proveedora de cada línea sale del catálogo global de Inventario: este módulo no inventa qué sede tiene stock.

## Límite transaccional importante

La reserva de todas las sedes y la validación de ruta se pueden cancelar liberando reservas. Sin embargo, el contrato actual no permite deshacer una confirmación que ya descontó stock. Si una confirmación remota falla después de otra exitosa, el pedido queda `RequiereRevision`; no se declara cancelado falsamente. Para rollback completo ante fallos durante la confirmación, Inventario tendría que implementar una operación compensatoria de devolución o una confirmación coordinada de dos fases.
