# Atributo de diseño DI1–DI4 de todo ConviTEC

[`WebVentas/diseno.md`](../WebVentas/diseno.md) documenta DI1–DI4 para el módulo de Web y Ventas. Este documento los extiende a **todo el sistema integrado** (Inventario, Pedidos, Rutas y Ventas) y baja cada apartado a decisiones concretas del código y a resultados reales de ejecución. El UML de clases está en [uml.md](uml.md).

> **Nota sobre el enunciado.** El texto del enunciado del curso no está en el repositorio. Los cuatro apartados siguen los cuatro pasos que se piden de cada atributo —necesidades y restricciones, alternativas consideradas, diseño elegido y validación— y las reglas RF/RNF se citan tal como las nombran los documentos del repositorio (por ejemplo, RNF14: una sede nunca lee archivos ni estructuras de otra, solo mensajes; RNF16: la carga reconstruye y valida entrada por entrada). Si el enunciado numera estos pasos de otro modo, el contenido se reubica sin cambios.

| Apartado | Pregunta que responde | Dónde |
|---|---|---|
| [DI1](#di1--necesidades-y-restricciones) | ¿Qué necesita resolver el sistema y qué lo limita? | Tabla de necesidades, restricciones y criterios |
| [DI2](#di2--alternativas-consideradas) | ¿Qué otras opciones había en cada decisión importante? | Una tabla por decisión, con la razón de la elegida |
| [DI3](#di3--diseño-elegido) | ¿Cómo quedó el diseño y con qué costo? | Saga de pedidos, `stock.revertir`, estructuras y algoritmos |
| [DI4](#di4--validación) | ¿Cómo se sabe que funciona? | Resultados reales de pruebas y scripts |

## DI1 · Necesidades y restricciones

**Necesidad.** Una cadena con varias sedes necesita que el dependiente de una sede pueda: consultar un catálogo que incluya lo que tienen las otras sedes, pedir uno o varios productos aunque ninguna sede los tenga todos, saber si el destino es alcanzable, entregar con un recorrido eficiente y explicar después cuánto vendió, qué producto rindió más y qué entregas rindieron menos. Sobre todo, **ningún fallo puede dejar el inventario descuadrado**: ni una respuesta perdida, ni una sede apagada, ni un reinicio a mitad de un pedido.

### Restricciones

| Restricción | Origen | Efecto en el diseño |
|---|---|---|
| C# sobre .NET 10 en Windows, sin servicios externos de pago ni base de datos | Curso y equipos de las sedes | Archivos JSON locales con escritura atómica; RabbitMQ como único componente de infraestructura, y portátil (`scripts/broker-local.ps1`) |
| Colecciones y algoritmos propios: arreglos, árboles AVL/BST propios, Dijkstra e inserción escritos a mano; sin `List`, LINQ ni `OrderBy` en el dominio | Curso (se ve en el código y lo declara `ServicioPedidos`) | `ArbolAvl`/`ArbolBinarioBusqueda` detrás de `IIndiceOrdenado`; `Vector<T>` en Ventas; arreglos que se copian al crecer en Pedidos y Rutas |
| Una sede solo conoce a las otras por mensajes (RNF14) | Reglas del curso citadas en `Inventario/docs` | Réplica del catálogo con `catalogo.actualizado`/instantánea; ninguna sede lee los archivos de otra |
| Validar y reconstruir al arrancar entrada por entrada (RNF16) | Reglas del curso citadas en `Inventario/docs` | `ReconstructorEstado` informa archivo y posición del primer dato inválido y no instala estado parcial |
| Los mensajes y las órdenes pueden repetirse, perderse o llegar tarde | Naturaleza de HTTP y de RabbitMQ | Toda orden es idempotente por clave (`solicitudId`, `mensajeId`, `operacionId`, `pedidoId`) |
| Un proceso puede morir en cualquier instante | Operación real de una sede | Se guarda el estado **antes** de llamar a otro módulo; recuperación al arrancar |
| Los precios cambian después de vender | Ventas | Precio histórico guardado en cada línea de pedido y de venta |

### Criterios de calidad que guían todas las decisiones

| Criterio | Traducción en el proyecto |
|---|---|
| Costo de operación | Sin licencias ni BD; el broker portátil corre en un equipo corriente; consultas y estadísticas se calculan bajo demanda |
| Recursos y ambiente | Un archivo pequeño por servicio; sin sondeos continuos: la difusión de catálogo se despierta por evento y reintenta cada 5 s solo si hay pendientes |
| Uso social y cultural | Interfaz en español, colones y fechas de Costa Rica, tablas con encabezados (detalle en [WebVentas/diseno.md](../WebVentas/diseno.md#di1--necesidad-y-criterios)) |
| Salud y seguridad pública | Los tiempos de traslado son simulados y los muestra la interfaz como dato histórico; no hay control de conducción |
| Confianza (integridad del inventario) | Cancelación completa y conciliada; pruebas con fallas inyectadas sobre inventarios reales |
| Seguridad de los canales internos | Los endpoints `/interno/v1/*` solo atienden desde loopback y con clave (`CONVITEC_CLAVE_INTERNA`, `CONVITEC_CLAVE_ENTREGAS`); no existen si la clave no está definida |

## DI2 · Alternativas consideradas

### Cancelar un pedido cuando una sede ya descontó (el problema central)

San José 5 cafés, Liberia 2, se piden 7. San José confirma y la confirmación de Liberia falla. El contrato original no tenía forma de deshacer una confirmación.

| Alternativa | Qué implica | Por qué se descartó o se eligió |
|---|---|---|
| Dejar el pedido en `REQUIERE_REVISION` (lo que había) | Una persona concilia a mano | Incumple «cancelar completamente»: San José conserva el descuento hasta que alguien actúe |
| Ampliar `stock.liberar` para que también devuelva confirmaciones | Una orden hace dos cosas | Cambia el significado de un comando existente y sus pruebas; además «liberar» no distingue si la sede aplicó o no |
| Confirmación en dos fases (2PC) | Preparar en todas las sedes y confirmar solo si todas están listas | Exige bloquear stock entre fases y un coordinador durable; sigue necesitando recuperar si el coordinador muere entre fases |
| **Saga con compensación: `stock.revertir` + progreso persistido (elegida)** | Cada paso tiene su compensación; Pedidos guarda en qué fase va cada sede | Funciona aunque se pierda cualquier respuesta, es idempotente, se puede repetir tras un reinicio y mantiene los comandos existentes intactos |

### Qué compensación enviar cuando no se sabe el estado de la sede

| Opción | Problema |
|---|---|
| Enviar `liberar` si la respuesta se perdió al reservar y `devolver` si se perdió al confirmar | Pedidos no sabe cuál de las dos pasó: eso es justamente lo que se perdió |
| Consultar primero el estado del lote y decidir | Dos viajes y una carrera entre la consulta y la decisión |
| **Una sola orden que actúa según el estado real del lote (elegida)** | La sede decide con su estado: reservada → libera, confirmada → devuelve, sin rastro → bloquea una reserva tardía |

### Persistencia de cada módulo

| Módulo | Alternativas | Elegida y motivo |
|---|---|---|
| Inventario | Archivo por entidad, bitácora de cambios o snapshot completo | **Snapshot completo** con escritura temporal y reemplazo: cantidades, lote, resultado y salidas pendientes quedan o no quedan juntos en un cambio atómico (`InventarioLocal.Aplicar`) |
| Pedidos | Un archivo por pedido o el arreglo completo | **Arreglo completo** (`pedidos.json`) con `Flush(true)`: el volumen de una sede es pequeño y un cambio de estado guarda de una vez el pedido y su progreso |
| Rutas | En memoria o `recorridos.json` | **Archivo** con recuperación de la parada en proceso, para que repetir la consulta devuelva la misma parada |
| Ventas | Snapshot o un archivo inmutable por pedido | **Un archivo por pedido** (ver [WebVentas/diseno.md](../WebVentas/diseno.md#di2--alternativas-para-conservar-ventas)) |

### Transporte de los comandos de stock

| Opción | Evaluación |
|---|---|
| Solo RabbitMQ | Es el diseño de Inventario, pero obliga a tener broker para cualquier demo o prueba |
| Solo HTTP | No sirve para el catálogo entre sedes ni para esperar a una sede apagada |
| **Ambos con el mismo sobre v1 y el mismo `DespachadorInventario` (elegida)** | `POST /interno/v1/comandos-stock` y `ConsumidorInventario` entregan el sobre al mismo manejador: el comportamiento de negocio es idéntico y se prueba por los dos caminos |

### Sincronizar inventarios entre sedes

| Opción | Evaluación |
|---|---|
| Consultar a la otra sede cuando se necesita | Viola RNF14, falla si la sede está apagada y retrasa cada pedido |
| Leer su archivo | Viola RNF14 |
| **Difundir cambios + pedir instantánea al arrancar (elegida)** | Valores absolutos con revisión: el receptor aplica solo si la revisión supera la guardada, así que duplicar o reordenar mensajes no deshace nada |

### Estructuras y algoritmos

| Decisión | Alternativas | Elegida |
|---|---|---|
| Índices de Inventario | Arreglo ordenado, BST sin balancear, AVL | **AVL** (O(log n) garantizado) y BST para comparar, ambos tras `IIndiceOrdenado` |
| Camino más corto | Dijkstra con cola de prioridad, Floyd-Warshall, Dijkstra con matriz | **Dijkstra con matriz de adyacencia y arreglos**: O(V²), sin estructuras ajenas; el grafo de la demostración (`rutas.json`) tiene 13 nodos, 15 conexiones y 4 sedes |
| Ordenar historial y estadísticas | Ordenamientos de librería, mezcla, inserción | **Inserción estable**: pocos datos y fácil de explicar; O(n²) en el peor caso |
| Reparto de un pedido entre sedes | Minimizar sedes, repartir parejo o primero la propia | **Primero la propia sede**, luego las demás en el orden del catálogo: evita traslados entre sedes y es predecible |

### Códigos de sede

Rutas fija `SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA`, `SEDE_LIM` en `rutas.json` y 37 líneas de sus pruebas dependen de ellos. Se descartó traducir códigos entre módulos y se eligió **un solo código común** en toda la aplicación integrada.

## DI3 · Diseño elegido

Las clases e interfaces reales y sus relaciones están en [uml.md](uml.md). Aquí se explica lo que el diagrama no dice.

### Saga de un pedido (`Pedidos/src/ConviTEC.Pedidos/ServicioPedidos.cs`)

Cada pedido guarda, además de sus líneas y asignaciones, el **progreso por sede proveedora** (`Pedido.Progreso`):

```
Pendiente ─► ReservaEnviada ─► Reservada ─► ConfirmacionEnviada ─► Confirmada      (camino feliz)
                  │                              │
                  └───────────── cancelación: stock.revertir ─────────────► Conciliada
```

La regla de oro es **guardar la fase antes de llamar a la sede** y de nuevo al conocer su respuesta:

```csharp
await FijarFaseAsync(pedidoId, grupos[i].SedeId, FaseSede.ConfirmacionEnviada, ct);   // 1. se anota que el comando sale
ResultadoStock? r = await IntentarAsync(() => _stock.ConfirmarAsync(pedidoId, grupos[i].SedeId, ct));
if (r != null && Aceptado(r, EstadoReserva.Confirmada))
    await FijarFaseAsync(pedidoId, grupos[i].SedeId, FaseSede.Confirmada, ct);         // 2. se anota la respuesta
```

Si el proceso muere entre 1 y 2, el archivo dice «ConfirmacionEnviada»: la recuperación sabe que esa sede **pudo** descontar.

**Rechazo real frente a respuesta perdida.** Si la sede responde con un código distinto de OK, su stock no se tocó y la fase vuelve a `Reservada`. Si no hay respuesta (`r == null`), la fase se queda en `ConfirmacionEnviada`. En ambos casos el pedido pasa a `CANCELANDO` con motivo `CONFIRMACION_FALLIDA`.

**Cancelación conciliada** (`ConciliarAsync`): recorre las sedes que **todavía no** están `Conciliada`, les envía `stock.revertir` y guarda cada acuse. Solo cuando todas acusaron el pedido pasa a `CANCELADO`. Si una no responde, sigue `CANCELANDO` y `TareasPedidos` lo reintenta cada 3 s solo con las pendientes. Una sede que responde con error (no silencio) deja el pedido en `REQUIERE_REVISION`: es el único caso que necesita a una persona.

**Un trámite a la vez por pedido.** `IniciarTramite`/`TerminarTramite` evitan que la petición original y la tarea de reintento envíen las mismas órdenes en paralelo.

### `stock.revertir` en Inventario (`ProveedorStock.RevertirLote`)

| Lote en la sede | Efecto | Resultado |
|---|---|---|
| no existe | crea lote `LIBERADA` (bloquea una reserva tardía) | `LIBERADA` / OK |
| `RESERVADA` | `reservada -= cantidad`; `LIBERADA` | `LIBERADA` / OK |
| `RECHAZADA` | `LIBERADA` sin mover unidades | `LIBERADA` / OK |
| `CONFIRMADA` | `existencia += cantidad`; `DEVUELTA` | `DEVUELTA` / OK |
| `LIBERADA` o `DEVUELTA` | nada | mismo estado / OK |

La idempotencia no depende de un contador sino del **estado final del lote**: `DEVUELTA` y `LIBERADA` no vuelven a cambiar. Por eso repetir la orden (reintento, reinicio, reentrega de RabbitMQ) no puede devolver dos veces, aunque el `mensajeId` sea otro. El cambio corre dentro de `InventarioLocal.Aplicar`: cantidades, lote y salida de catálogo se guardan juntos o no se guardan.

**Compatibilidad de datos.** `DEVUELTA` es un valor nuevo del estado del lote. Los archivos existentes no lo contienen y se cargan igual; no cambió ningún campo ni formato anterior. `Pedido.Progreso` es un campo nuevo que los archivos viejos no traen: se reconstruye al cargar a partir del estado del pedido (`NormalizarProgreso`).

### Estructuras y algoritmos (costos)

| Pieza | Estructura / algoritmo | Costo | Dónde |
|---|---|---|---|
| Índices de stock, lotes, comandos, réplica | `ArbolAvl` ordinal | Buscar/insertar/eliminar O(log n) | `Inventario/Estructuras`, `EstadoInventario.NuevoIndice` |
| Vista del catálogo global | Recorrido en orden de un AVL con clave `productoId␟sedeId` | O(n log n) y O(n) memoria | `ConsultaCatalogo` |
| Reparto de un pedido | Doble recorrido de ofertas (propia primero) | O(L·S) con L líneas y S sedes | `ServicioPedidos.Asignar` |
| Agrupar por proveedora | Búsqueda lineal en arreglo | O(A·G) con A asignaciones y G sedes | `ServicioPedidos.Agrupar` |
| Camino más corto | Dijkstra con matriz de adyacencia | O(V²) | `GrafoRutas.BuscarCamino` |
| Siguiente destino | Un Dijkstra por destino pendiente y mínimo con desempate ordinal | O(D·V²) | `ConstructorRecorridos.SeleccionarSiguienteDestino` |
| Historial de pedidos y ventas | Inserción estable | O(n²) peor caso, espacio O(1) | `ServicioPedidos.OrdenarRecientesPrimero`, `Estadisticas.Ordenar` |
| Rendimiento de entregas | Comparar productos cruzados con enteros de 128 bits | exacto, sin redondeo | `Estadisticas.PeoresPedidos` |

El volumen del ejercicio (una sede, 3 productos de demostración y 13 nodos de ruta) favorece estructuras sencillas que el equipo puede implementar y explicar; los costos asumidos están en la tabla.

## DI4 · Validación

Todo lo siguiente se **ejecutó** en el equipo de desarrollo (Windows 11, .NET SDK 10.0.400) con RabbitMQ 4.4.1 local.

### Suites automáticas

| Módulo | Pruebas | Resultado |
|---|---|---|
| Inventario | 526 | 526 correctas (incluye 19 con RabbitMQ real) |
| Pedidos | 63 | 63 correctas (incluye 1 con RabbitMQ real y 1 con HTTP real) |
| Rutas | 93 | 93 correctas |
| Ventas | 12 | 12 correctas |
| **Total** | **694** | **694 correctas** |

Sin broker, 19 pruebas de Inventario y 1 de Pedidos fallan al no poder conectar (las 18 de Inventario que ya fallaban antes de esta entrega, más una de `stock.revertir` y una de Pedidos). Línea base antes de estos cambios: Pedidos 54, Rutas 93, Ventas 12 e Inventario 498 de 516 sin broker.

### Cancelación entre sedes: qué se comprobó (`Pedidos/tests/.../CancelacionMultisedeTests.cs`)

Las pruebas arman **dos Inventarios reales** (archivos en disco, `CargadorInventario`, `ProveedorStock`, `DespachadorInventario`) y solo simulan el transporte para inyectar fallas.

| Requisito de la entrega | Prueba | Verifica en el inventario real |
|---|---|---|
| Caso de aceptación (5 + 2 = 7; Liberia falla al confirmar) | `SanJoseConfirmaCinco_LiberiaRechazaLaConfirmacion_…` | `CANCELADO`; SJ `(5, 0)`, LIB `(2, 0)`; lotes `DEVUELTA`/`LIBERADA`; sin venta |
| Respuesta perdida después de aplicar | `LiberiaAplicaLaConfirmacionPeroSePierdeLaRespuesta_…` | LIB había quedado en `(0, 0)` y vuelve a `(2, 0)`; lote `DEVUELTA` |
| Reinicio durante la recuperación | `ReinicioDuranteLaRecuperacion_…` | Se reinician Pedidos y ambos Inventarios; solo se contacta a Liberia; SJ no se devuelve dos veces |
| Pedido exitoso descuenta una vez | `PedidoExitosoRepartidoEntreDosSedes_…` | SJ `(0,0)`, LIB `(0,0)`; un solo `confirmar` por sede; repetir solicitud y recuperar no cambia nada |
| Sede caída durante la conciliación | `SiLiberiaNoRespondeLaReversion_…` | `CANCELANDO` mientras Liberia no responda; `CANCELADO` al volver |
| Cualquier caída del proceso | `ElProcesoPuedeCaerEnCualquierGuardado_…` | Se mata el proceso en **cada uno de los 13 guardados** del flujo; tras reiniciar y recuperar, siempre `CANCELADO` con `(5, 0)` y `(2, 0)`, o confirmado con `(0, 0)` y `(0, 0)` |
| Mismo comportamiento por HTTP y RabbitMQ | `CancelacionTransportesTests` | El caso de aceptación con respuesta perdida, por Kestrel real y por el broker real |

**¿Las pruebas detectan el defecto?** Se comprobó con una mutación: si `Revertir` deja de devolver la existencia, 5 de las 6 pruebas de `CancelacionMultisedeTests` fallan (la sexta es la del pedido exitoso, que no revierte). El código restaurado las pasa todas.

### Sincronización entre dos sedes (`scripts/dos-sedes.ps1`)

Ejecución real con dos procesos de Inventario, datos separados y el mismo RabbitMQ (comprobado en PowerShell 7 y en Windows PowerShell 5.1):

| Paso | Valor observado |
|---|---|
| Antes: San José (su API) / Liberia (copia de San José) | CAF disponible 10 / 10, revisión 0 |
| Reposición en San José por `POST /api/v1/inventario/CAF/reposiciones` (+7) | existencia 17 |
| Después: Liberia (copia de San José) | CAF disponible **17**, revisión 1 |
| Sentido inverso: Liberia repone +3 | San José ve 4 → 7 |
| Control: San José repone +2 con Liberia apagada | Liberia seguía viendo 17; al volver ve **19** |

### Sede completa (`scripts/prueba-integral.ps1`, servicios reales)

47 comprobaciones, todas correctas: pedido de 4 panes (descuenta 20 → 16, repetir la solicitud no descuenta otra vez), recorridos de 20 y 60 minutos con Dijkstra, entregas, ventas (2), ingresos 5 000 colones, producto estrella `CAF`, rendimiento 50 y 100 colones por minuto, y las cancelaciones por stock insuficiente y por destino sin ruta sin unidades reservadas ni ventas.

### Lo que no se comprobó

- **Dos sedes completas** (cada una con su Pedidos, Rutas y Web) en procesos separados: se probó una sede completa y dos Inventarios reales sincronizados; el reparto de un pedido entre dos Inventarios reales se prueba dentro de las pruebas, no con dos servicios de Pedidos.
- **La interfaz gráfica** no se recorrió con un navegador automatizado en esta entrega; sus datos se verificaron por la API que consume y su código se revisó (`WebVentas/src/ConviTEC.Web/wwwroot`).
- **Una prueba de RabbitMQ falló una sola vez** en una corrida completa de Inventario (la nueva `SjRevierteEnLibUnaConfirmacion…`, a los 191 ms, con la suite tardando 3 min 31 s en lugar de 30 s). No se reprodujo en cuatro corridas completas posteriores ni en la corrida aislada; se atribuye a una pausa del broker o del equipo, pero no se diagnosticó con el mensaje de error.
