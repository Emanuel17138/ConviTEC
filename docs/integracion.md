# Integración de los cuatro módulos

Esta guía describe cómo se conectan Inventario, Pedidos, Rutas y la Web de una sede, qué contrato usa cada conexión y qué se cambió en el código de cada integrante para lograrlo.

## Cómo se conectan

```
                 navegador
                     │  /api/v1/…   (un solo origen)
                     ▼
   ┌──────────────── Web (5301) ────────────────┐
   │  Ventas y estadísticas (RF10–RF12)          │◄──── POST /interno/v1/entregas (clave) ────┐
   └───┬──────────────┬───────────────┬──────────┘                                            │
       │ inventario,  │ pedidos       │ destinos, recorridos,                                 │
       │ catálogo     │               │ siguiente, iniciar, entregas                          │
       ▼              ▼               ▼                                                       │
  Inventario      Pedidos ───────►  Rutas                                                     │
    (5101)         (5201)  validar   (5155)                                                   │
       ▲              │ ◄── cargas, entregas (clave) ──┘                                      │
       │ comandos de  │                                                                       │
       └─ stock (HTTP o RabbitMQ) ◄─ reservar / confirmar / revertir ─ Pedidos ───────────────┘
```

1. **Nuevo pedido** (`POST /api/v1/pedidos`). Pedidos lee el catálogo global de su Inventario, toma nombre y precio de cada producto, reparte cada línea entre las sedes con disponibilidad (primero la propia), valida con Rutas que el destino sea alcanzable, reserva el stock en cada sede proveedora y lo confirma. El pedido queda `PENDIENTE_DESPACHO`. Si algo falla, revierte lo que haya hecho cada sede (reservas y también descuentos ya confirmados) y el pedido queda `CANCELADO` con su motivo cuando todos los inventarios están conciliados.
2. **Iniciar recorrido** (`POST /api/v1/recorridos`). Rutas pide a Pedidos los pendientes creados hasta la hora de corte; esos pedidos pasan a `EN_REPARTO`.
3. **Confirmar entrega** (`POST /api/v1/recorridos/{id}/entregas`). Rutas avisa a Pedidos con la hora de llegada y los minutos acumulados de la parada. Pedidos guarda `ENTREGADO` y la intención de venta, y envía la venta a la Web; si la Web no responde, lo reintenta cada pocos segundos. La venta se identifica por `pedidoId`, así que repetir el envío nunca duplica.
4. **Ventas** (web). Ingresos, unidades, producto estrella y rendimiento en colones por minuto salen de esas ventas.

## Configuración de una sede

`scripts/iniciar-sede.ps1` lo deja todo configurado. Estas son las piezas, por si se lanzan a mano:

| Servicio | Puerto | Datos / configuración |
|---|---|---|
| Inventario | 5101 | `--sede SEDE_SJ --datos <dir> --url http://127.0.0.1:5101 --rabbitmq ninguno` y `CONVITEC_CLAVE_INTERNA` |
| Rutas | 5155 | `ASPNETCORE_URLS=http://127.0.0.1:5155`, `Pedidos__Url=http://127.0.0.1:5201`, `CONVITEC_CLAVE_INTERNA`, `Rutas__ModoDemostracion` |
| Pedidos | 5201 | `--sede SEDE_SJ --datos <raíz> --urls http://127.0.0.1:5201 --inventarios SEDE_SJ=http://127.0.0.1:5101 --rutas http://127.0.0.1:5155 --ventas http://127.0.0.1:5301`, `CONVITEC_CLAVE_INTERNA`, `CONVITEC_CLAVE_ENTREGAS` |
| Web | 5301 | `--sede SEDE_SJ --datos <raíz> --urls http://127.0.0.1:5301`, `Modulos__Inventario`, `Modulos__Rutas`, `Modulos__Pedidos`, `CONVITEC_CLAVE_ENTREGAS` |

- **Código de sede.** Rutas fija `SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA` y `SEDE_LIM` en `rutas.json`; Inventario y la Web aceptan el código que se les indique. Todo el sistema integrado usa los de Rutas. No se cambió `rutas.json` porque 37 líneas de las pruebas de Rutas dependen de esos códigos.
- **Claves.** `CONVITEC_CLAVE_INTERNA` protege los canales Rutas → Pedidos y Pedidos → Inventario; `CONVITEC_CLAVE_ENTREGAS` protege Pedidos → Web. Los endpoints internos solo atienden desde loopback y no existen si la clave no está definida.
- **Modo demostración de Rutas.** Una parada lleva su hora de llegada (corte + minutos acumulados) y Rutas no acepta la entrega antes. En `Rutas__ModoDemostracion=true` (por omisión en el script) se acepta al instante, pero se registran la misma hora y los mismos minutos. Con `-TiempoReal` se espera.

## Stock: HTTP o RabbitMQ

Pedidos reserva, confirma y libera stock con el contrato v1 de Inventario (sobres `stock.reservar`, `stock.confirmar`, `stock.liberar`). El transporte es intercambiable:

- **RabbitMQ** (`--rabbitmq amqp://…` en Pedidos): el que diseñó el integrante 1 y el integrante 2 (`ClienteStockPedidosRabbit`).
- **HTTP** (por omisión): `POST /interno/v1/comandos-stock` de Inventario entrega el mismo sobre al mismo `DespachadorInventario` y responde con el `stock.resultado`. La idempotencia por `mensajeId` y el guardado durable son los del manejador. Sirve para ejecutar sin broker y para varias sedes en el mismo equipo (`--inventarios SEDE_SJ=…,SEDE_LIB=…`).

La réplica del catálogo entre sedes sigue siendo por RabbitMQ (`SincronizadorCatalogo`). Sin broker, el catálogo remoto solo contiene lo que traiga `catalogo-replicado.json`.

## Qué se cambió en el código de cada integrante

### Inventario (integrante 1)
- **Nuevo** `Inventario.Api/Http/RutasComandosStock.cs`: el endpoint `POST /interno/v1/comandos-stock` descrito arriba.
- `ServidorSede.Crear`: dos parámetros opcionales al final (`despachadorHttp`, `claveInterna`) que registran ese endpoint. Los llamadores existentes no cambian.
- `Program.cs`: `--rabbitmq ninguno` evita el servicio de mensajería (que reintentaba conectarse cada 5 s sin broker) y pasa el despachador a `ServidorSede`.
- **Nuevo comando** `stock.revertir` (`ProveedorStock.Revertir`, `ClienteInventario.CrearRevertir`, estado de lote `DEVUELTA`): compensación idempotente que permite cancelar un pedido aunque otra sede ya haya descontado. Ver [lotes-reserva.md](../Inventario/docs/lotes-reserva.md).
- **Nuevas** pruebas `Api/ComandosStockHttpTests.cs` (11) y `Negocio/RevertirStockTests.cs` (8), más una de RabbitMQ real.

### Rutas (integrante 3)
- **Nuevo** `Api/Servicios/PuertoPedidosHttp.cs`: implementa `IPuertoPedidos` por HTTP. Se usa cuando se define `Pedidos:Url`; sin ella queda `PuertoPedidosNoDisponible`.
- **Nuevo** `Api/Servicios/ServicioValidacionRutasApi.cs` y el endpoint `GET /api/v1/rutas/validar?origen&destino` (lo esperaba Pedidos).
- `Program.cs`: endpoints `POST /api/v1/recorridos` y `POST /api/v1/recorridos/{id}/entregas`, y el registro del puerto y del modo demostración.
- `Api/Servicios/ServicioRecorridosApi.cs`: un cerrojo alrededor de todas las operaciones (el servicio guarda su estado en arreglos y Kestrel atiende en paralelo), `IniciarRecorrido` idempotente que reutiliza la hora de corte del recorrido existente y `RegistrarEntrega` con modo demostración. `ServicioRecorridos` y el resto del dominio **no se tocaron**.
- **Nuevas** pruebas `IntegracionHttpTests.cs` (13).

### Pedidos (integrante 2)
Su rama `feature/pedidos` era una base de 521 líneas sin API ni pruebas y no compilaba. Se movió a `Pedidos/src/ConviTEC.Pedidos` y se completó:
- `ClienteStockPedidosRabbit.cs`: se corrigió el error de compilación (el lambda llamaba `_` a su primer parámetro y rompía los `out _`).
- `ModelosPedido.cs`: estados que entiende la web (`RESERVANDO`, `PENDIENTE_DESPACHO`, `EN_REPARTO`, `ENTREGADO`, …), líneas con nombre y precio histórico, asignaciones por sede, datos de entrega y venta.
- `ServicioPedidos.cs` (reescrito): saga con catálogo, reparto, ruta, reservas y confirmación; cancelación conciliada con `stock.revertir` (también de reservas y confirmaciones inciertas) con el progreso por sede guardado; `REQUIERE_REVISION` solo si una sede rechaza revertir; idempotencia por `solicitudId`; recuperación y reintento de pedidos interrumpidos; tomar cargas, registrar entrega y reintentar la venta.
- **Nuevos**: `Puertos.cs`, `ClienteStockPedidosHttp.cs`, `ConsultaCatalogoHttp.cs`, `PuertoVentasHttp.cs`, `ConviTEC.Pedidos.Api` (endpoints) y `ConviTEC.Pedidos.Tests` (54 pruebas).
- `ClienteRutasPedido.cs`: un fallo de comunicación con Rutas ya no se confunde con «sin ruta».
- `RepositorioPedidosJson.cs`: guarda con `Flush(true)` y los estados como texto.
- Se conservaron sus arreglos propios (sin `List` ni LINQ) y su criterio de no declarar cancelado un pedido hasta que las sedes lo confirmen: ahora lo cumple conciliando en lugar de dejarlo en revisión.

### Web (integrante 4)
- El proxy admite `POST /api/v1/recorridos` (la sede la fija la instancia, no el navegador) y `POST …/entregas` (verifica antes que el recorrido sea de la sede).
- Recorridos: botón «Iniciar recorrido» y un botón «Confirmar entrega» por pedido de la parada.
- `Program.cs`: mensaje claro cuando la sede no puede arrancar.

## Qué se comprobó y cómo

- **RabbitMQ real.** Las pruebas de Inventario y de Pedidos que usan el broker pasan con un RabbitMQ local (`./scripts/broker-local.ps1` lo levanta sin instalar nada). Sin broker, esas pruebas fallan al no poder conectar: no son defectos del código.
- **Réplica de catálogo entre dos sedes reales.** `./scripts/dos-sedes.ps1` levanta dos procesos de Inventario (San José y Liberia) con datos separados, repone en San José por la API normal y consulta desde Liberia hasta recibir la nueva disponibilidad por mensajería (ver el [README](../README.md)).
- **Cancelación entre sedes.** `CancelacionMultisedeTests` usa dos Inventarios reales (archivos en disco) y comprueba las cantidades finales; `CancelacionTransportesTests` repite el caso por HTTP y por RabbitMQ.

## Varias sedes completas en varios equipos

`scripts/sedes-equipo.ps1` levanta las sedes que le tocan a un equipo (cada una con sus cuatro servicios, puertos propios y datos en `datos-sedes/<sede>`) y `scripts/broker-local.ps1 -Red` deja RabbitMQ accesible desde la red. Entre sedes el stock viaja siempre por RabbitMQ (`--rabbitmq` y `--sedes` en Pedidos, `--rabbitmq` y `--remotas` en Inventario); dentro de una sede se mantiene el HTTP por loopback. Pasos en el [README](../README.md#ejecución-cuatro-sedes-en-dos-o-más-computadoras).

Cambios necesarios: Rutas lee `Rutas:Recorridos` (variable `Rutas__Recorridos`) para guardar `recorridos.json` fuera de su carpeta de proyecto, y así dos sedes del mismo equipo no comparten el archivo. Sin esa variable conserva la ubicación de siempre.

## Lo que se comprobó y lo que no

- **Se comprobó** (`scripts/prueba-red.ps1`): las cuatro sedes en marcha en un mismo equipo, repartidas en dos grupos de dos que se conectan al broker por la IP de red del equipo, no por loopback. Un pedido hecho en una sede de un grupo se abasteció con otra del otro grupo (SJ→ALA y ALA→LIB), y la existencia de la sede remota bajó en su propia API.
- **No se comprobó** con dos computadoras físicas: quedan por verificar en la red real el firewall del puerto 5672 y la visibilidad entre equipos. `sedes-equipo.ps1` falla con un mensaje claro si el broker no responde.
- **Recorridos y entregas de un pedido repartido entre sedes de equipos distintos.** La prueba de red llega hasta `PENDIENTE_DESPACHO`; el despacho (Rutas y Web) se prueba por sede con `prueba-integral.ps1`.

## Cancelación entre sedes

Una confirmación ya aplicada no se deshace con `stock.liberar` (devuelve `ESTADO_INCOMPATIBLE`), pero sí con `stock.revertir`. Si en un pedido repartido entre varias sedes una confirmación falla después de otra exitosa, Pedidos cancela el pedido, revierte en todas las sedes (devolviendo lo ya descontado) y lo marca `CANCELADO` solo cuando todas acusan. Si una sede no responde, el pedido sigue `CANCELANDO` y se reintenta hasta conciliar, incluso después de un reinicio. Los pasos están en el [README de Pedidos](../Pedidos/README.md#qué-hace-ante-los-fallos).
