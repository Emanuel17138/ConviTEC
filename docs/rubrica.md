# Verificación de la rúbrica (24 requisitos)

Cada requisito se revisó individualmente. La columna **Comprobado** distingue lo que se **ejecutó** (prueba automática o script contra servicios reales) de lo que solo se **revisó en el código**. Las cifras son de la ejecución de esta entrega en Windows 11 con .NET SDK 10.0.400 y RabbitMQ 4.4.1 local; cómo repetirlas está en el [README](../README.md).

Resumen de ejecución: **694 pruebas automáticas correctas** (Inventario 526, Pedidos 63, Rutas 93, Ventas 12), `prueba-integral.ps1` con **47 comprobaciones correctas** y `dos-sedes.ps1` con **todas las comprobaciones correctas**.

Abreviaturas de evidencia: **PI** = `scripts/prueba-integral.ps1` (los cuatro servicios reales de una sede); **2S** = `scripts/dos-sedes.ps1` (dos Inventarios reales + RabbitMQ); **CM** = `CancelacionMultisedeTests`; **CT** = `CancelacionTransportesTests`.

## Inventario (4)

| # | Requisito | Dónde está | Evidencia | Comprobado |
|---|---|---|---|---|
| 1 | Consultar catálogo global | `ConsultaCatalogo`, `GET /api/v1/catalogo` (`RutasCatalogo`) | `ConsultaCatalogoTests`, `CatalogoHttpTests`; **2S** consulta el catálogo de Liberia y ve la oferta de San José (CAF 10 → 17) | Ejecución |
| 2 | Incorporar unidades al inventario local | `ServicioReposiciones`, `POST /api/v1/inventario/{id}/reposiciones` | `ServicioReposicionesTests`, `ReposicionesHttpTests`; **2S** repone +7 en San José (existencia 10 → 17) con la API normal | Ejecución |
| 3 | Descontar existencias por ventas y pedidos | `ProveedorStock.Reservar/Confirmar`; `stock.revertir` lo deshace al cancelar | `ProveedorStockTests`; **PI**: PAN 20 → 16 y CAF 10 → 9, repetir la solicitud o la entrega no descuenta otra vez; **CM** (descuenta exactamente una vez entre dos sedes) | Ejecución |
| 4 | Sincronizar inventarios entre sedes mediante mensajes | `SincronizadorCatalogo`, `ManejadorMensajesCatalogo`, `PublicadorRabbit`, `ConsumidorInventario` | **2S**: reposición en San José visible en Liberia (10 → 17, revisión 0 → 1), sentido inverso y control con Liberia apagada; `RabbitCatalogoTests` | Ejecución |

> **Sobre «por ventas».** El sistema no tiene una venta directa de mostrador: una **venta nace de un pedido entregado**. El descuento ocurre **una sola vez, al confirmar el pedido**; registrar la venta al entregar no vuelve a descontar (**PI**: «existencias finales» iguales tras repetir la entrega). Si la rúbrica entiende «ventas» como un flujo de venta sin pedido, no existe en este diseño.

## Pedidos (8)

| # | Requisito | Dónde está | Evidencia | Comprobado |
|---|---|---|---|---|
| 5 | Registrar uno o varios productos | `ServicioPedidos.CrearPedidoAsync` (`Validar`, `ConstruirLineas`) | `ServicioPedidosTests.PedidoConStockLocal_…` (dos líneas: PAN y CAF); validación de duplicados y líneas vacías | Ejecución |
| 6 | Elegir cantidades y punto de entrega | Cuerpo `{destinoId, lineas[{productoId, cantidad}]}` | **PI**: 4 panes a Heredia y 1 café a Paraíso, totales 200 000 y 300 000 céntimos; pruebas de datos inválidos (cantidad ≤ 0, destino vacío) | Ejecución |
| 7 | Validar disponibilidad entre sedes | `ServicioPedidos.Asignar` sobre el catálogo global | `UnaLineaSeReparteEntreLaSedePropiaYLasDemas` (5 en SJ + 2 en LIB); **PI**: 999 cafés → `CANCELADO` `STOCK_INSUFICIENTE`; **CM** con dos Inventarios reales | Ejecución |
| 8 | Validar ruta | `ClienteRutasPedido` → `GET /api/v1/rutas/validar` (`ServicioValidacionRutasApi`, Dijkstra) | `IntegracionHttpTests.ValidarRuta_…`, pruebas de Pedidos `DestinoInalcanzable`; **PI**: destino `XXX` → `CANCELADO` `DESTINO_INALCANZABLE`; Rutas caído → 503 sin crear pedido | Ejecución |
| 9 | Cancelar completamente y liberar reservas cuando el pedido falla | `ServicioPedidos` (`CancelarInternoAsync`, `ConciliarAsync`), `stock.revertir` | **CM**: caso 5 + 2 = 7 (`CANCELADO`, SJ 5, LIB 2, reservadas 0, sin venta), respuesta perdida, sede caída, reinicio, 13 caídas del proceso; **CT** por HTTP y RabbitMQ; **PI**: cancelaciones sin unidades reservadas | Ejecución |
| 10 | Actualizar los inventarios al confirmar | `ConfirmarInternoAsync` → `stock.confirmar` | **PI** (PAN 16, CAF 9) y **CM** (SJ y LIB en 0 tras el pedido de 7 cafés) | Ejecución |
| 11 | Consultar historial | `GET /api/v1/pedidos`, `ObtenerHistorialAsync` | `ElHistorialVieneDelMasRecienteAlMasAntiguo_…`, `ApiPedidosTests`; **PI**: el historial conserva los 2 cancelados | Ejecución |
| 12 | Consultar pendientes de entrega | `GET /api/v1/pedidos/pendientes`, `ObtenerPendientesAsync` | misma prueba del historial (solo los despachables); **PI**: «solo el café queda pendiente» y «los cancelados no quedan pendientes» | Ejecución |

## Distribución y rutas (5)

| # | Requisito | Dónde está | Evidencia | Comprobado |
|---|---|---|---|---|
| 13 | Cargar el grafo desde JSON | `CargadorRutas.Cargar`, `ValidadorRutas`, `Datos/rutas.json` (13 nodos, 15 conexiones, 4 sedes) | `CargadorRutasTests`, `ValidadorRutasTests`, `GrafoRutasTests.CrearGrafo_DebeContenerTreceNodos` | Ejecución |
| 14 | Calcular el camino más corto con Dijkstra | `GrafoRutas.BuscarCamino` (matriz de adyacencia y arreglos) | `GrafoRutasTests.BuscarCamino_*` (ruta más corta, mismo origen, inalcanzable, nodo inexistente, empates); **PI**: HER a 20 min y PAR a 60 min | Ejecución |
| 15 | Registrar ventas y pedidos entregados | `ServicioRecorridos.RegistrarEntrega` → Pedidos `ENTREGADO` → Ventas | **PI**: pedido `ENTREGADO`, 2 ventas registradas, reenviar la entrega no duplica; `ServicioRecorridosTests.RegistrarEntrega_*`; `ServicioPedidosTests` de entrega y venta | Ejecución |
| 16 | Seleccionar el destino pendiente con menor tiempo de traslado | `ConstructorRecorridos.SeleccionarSiguienteDestino` | `ConstructorRecorridosTests.ConstruirParadas_DebeOrdenarDestinosPorMenorTiempo` y `…ResolverEmpatesPorNodoId`; **PI**: la parada calculada es HER (20 min) antes que PAR | Ejecución |
| 17 | Calcular el tiempo total del recorrido | `Recorrido.MinutosTotales`, `Parada.MinutosAcumulados` | **PI**: `minutosTotales` = 20 (recorrido del pan) y 60 (del café); pruebas de `ServicioRecorridos` al finalizar | Ejecución |

## Ventas y estadísticas (4)

| # | Requisito | Dónde está | Evidencia | Comprobado |
|---|---|---|---|---|
| 18 | Consultar historial por sede | `RegistroVentas(sede, directorio)`, `GET /api/v1/ventas` (el registro es de la sede de la instancia y rechaza ventas de otra sede) | `VentasTests` (rechazo de sede ajena, recuperación), `HttpTests`; **PI**: 2 ventas de `SEDE_SJ` | Ejecución (la sede la fija cada instancia; no hay un selector de sede en la interfaz) |
| 19 | Identificar el producto estrella por ingresos | `Estadisticas.Estrella`, `GET /api/v1/estadisticas/producto-estrella` | `VentasTests.EjemploPanCafeYVentasSoloAlEntregar`; **PI**: estrella `CAF` (300 000 céntimos) aunque `PAN` tenga más unidades | Ejecución |
| 20 | Identificar los pedidos entregados de menor rendimiento | `Estadisticas.PeoresPedidos`, `GET /api/v1/estadisticas/peores-pedidos` | `RendimientosCasiIgualesConOrdenOpuestoAlId`, `VacioYTrasladoCero`; **PI**: café 50 y pan 100 colones por minuto, el café primero | Ejecución |
| 21 | Mostrar cantidades, fechas, precios y montos | API: `entregadoEn`, `lineas[cantidad, precioUnitarioCentimos]`, `totalCentimos`; pantalla `ventas.js` (tablas «Historial de ventas», «Productos más vendidos», «Pedidos de menor rendimiento» y detalle por línea con cantidad, precio unitario e importe) | **PI** y consulta directa a la API (campos presentes y correctos); la pantalla se revisó en el código, **no** se recorrió con un navegador | API en ejecución; **pantalla solo revisada en código** |

## Documentación (3)

| # | Requisito | Dónde está | Evidencia | Comprobado |
|---|---|---|---|---|
| 22 | README de configuración, compilación y ejecución | [`README.md`](../README.md) (requisitos, configuración, compilación, pruebas, sede completa, dos sedes) | Los comandos del README se ejecutaron tal cual (compilación de los cuatro módulos, pruebas, `iniciar-sede`, `prueba-integral`, `dos-sedes`) | Ejecución |
| 23 | UML de clases | [`docs/uml.md`](uml.md): vista general, Inventario, Pedidos, Rutas, Ventas y Web, secuencia y estados (Mermaid) | Nombres y firmas tomados del código; **no se pudo dibujar en el entorno** (sin Node ni navegador para Mermaid): conviene abrirlo en GitHub antes de entregar | Revisado en código; render no verificado |
| 24 | Atributo de diseño DI1–DI4 | [`docs/diseno-di.md`](diseno-di.md) (todo el proyecto) y [`WebVentas/diseno.md`](../WebVentas/diseno.md) (módulo de Web y Ventas) | Resultados reales de pruebas y scripts en DI4 | Revisado en el repositorio; el enunciado del curso no está en el repositorio, así que no se pudo cotejar la numeración exacta |

## Hallazgos adicionales corregidos durante la verificación

| Hallazgo | Corrección |
|---|---|
| La cancelación de un pedido repartido entre sedes dejaba `REQUIERE_REVISION` y la primera sede conservaba el descuento | `stock.revertir` + `DEVUELTA` en Inventario; saga con progreso por sede en Pedidos (ver [diseno-di.md](diseno-di.md#di3--diseño-elegido)) |
| La réplica de catálogo entre sedes solo se había probado con un `catalogo-replicado.json` sembrado | `scripts/dos-sedes.ps1` con dos instancias reales y RabbitMQ |
| `prueba-integral.ps1` no cubría cancelaciones ni el tiempo total del recorrido | Se agregaron 12 comprobaciones (cancelación por stock, por ruta, sin reservas residuales, sin ventas; `minutosTotales`) |
| Había procesos de una corrida anterior bloqueando la compilación | Se detuvieron con `./scripts/iniciar-sede.ps1 -Detener` (los registrados) y se cerró un Pedidos suelto que usaba datos temporales |

## Pendiente de verificar

- Dibujo de los diagramas Mermaid de `docs/uml.md` en GitHub.
- Pantalla de Ventas (y el resto de la interfaz) con un navegador.
- Dos sedes **completas** (cada una con Pedidos, Rutas y Web) en procesos separados.
