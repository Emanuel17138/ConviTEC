# Pedidos — ConviTEC

Base del módulo de pedidos en C# (.NET 10), compatible con el contrato RabbitMQ de la rama `Inventario`.

## Archivos

- `src/ConviTEC.Pedidos/ModelosPedido.cs`: pedido, líneas y estados.
- `src/ConviTEC.Pedidos/RepositorioPedidosJson.cs`: historial y persistencia local en JSON.
- `src/ConviTEC.Pedidos/ClienteStockPedidosRabbit.cs`: publica reserva/confirmación/liberación y escucha resultados.
- `src/ConviTEC.Pedidos/ClienteRutasPedido.cs`: cliente HTTP del módulo Rutas.
- `src/ConviTEC.Pedidos/ServicioPedidos.cs`: agrupa por sede proveedora, reserva, valida ruta, confirma o cancela y libera.

## Nota de integración

Este ZIP fue construido a partir del ZIP del repositorio revisado. La rama `development` que venía en ese ZIP solo tenía README, por lo que el proyecto hace referencias a los archivos de Inventario que se incorporarán al repositorio al integrar esa rama. Además, Rutas debe agregar el endpoint documentado en `docs/INTEGRACION.md`.

El código es una base de integración, no una garantía de atomicidad distribuida: la limitación del protocolo actual se documenta en `docs/INTEGRACION.md`.
