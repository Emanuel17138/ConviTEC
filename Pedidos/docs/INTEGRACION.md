# Integración del módulo Pedidos

## Lo que ya existe en el ZIP

- Inventario define `ClienteInventario`, `LineaReserva`, `ResultadoStock`, `Sobre`, `CodificadorSobre`, `TopologiaConvitec` y el adaptador `PublicadorRabbit`.
- El contrato de stock usa `stock.reservar`, `stock.confirmar`, `stock.liberar` y `stock.resultado`.
- Rutas expone actualmente `GET /api/v1/destinos`, `GET /api/v1/recorridos` y consultas de recorridos existentes. No se encontró un endpoint que reciba sede origen + destino y responda si hay camino.

## Endpoint que falta en Rutas

El cliente de Pedidos espera que Rutas agregue:

`GET /api/v1/rutas/validar?origen=SJ&destino=Heredia`

Respuesta JSON:

`{ "alcanzable": true }`

Debe ejecutar la búsqueda de camino en el grafo existente (no basta con comprobar que el destino aparece en `/api/v1/destinos`). Si no hay camino, devolver `{ "alcanzable": false }`.

## Configuración

- `HttpClient.BaseAddress` debe apuntar a la API de Rutas, por ejemplo `http://localhost:5003/`.
- La sede propia debe ser un ID del contrato de Inventario, por ejemplo `SJ`.
- Al iniciar, crear `ClienteStockPedidosRabbit` con la URI de RabbitMQ y las cuatro sedes, y llamar `ServicioPedidos.InicializarAsync()`.
- `LineaPedido.ProveedoraSedeId` debe venir de la consulta del catálogo global; este módulo no inventa qué sede tiene stock.

## Límite transaccional importante

La reserva de todas las sedes y la validación de ruta se pueden cancelar liberando reservas. Sin embargo, el contrato actual no permite deshacer una confirmación que ya descontó stock. Si una confirmación remota falla después de otra exitosa, el pedido queda `RequiereRevision`; no se declara cancelado falsamente. Para rollback completo ante fallos durante la confirmación, Inventario tendría que implementar una operación compensatoria de devolución o una confirmación coordinada de dos fases.
