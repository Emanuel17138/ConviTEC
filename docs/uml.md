# UML de clases del sistema integrado

Los diagramas usan [Mermaid](https://mermaid.js.org/), que GitHub dibuja directamente en esta página. Todas las clases e interfaces que aparecen existen en el código (los nombres y las firmas se copiaron de los archivos `.cs`); de cada una solo se muestran los miembros que explican el flujo. Son cinco diagramas de clases (una vista general y una por módulo), una secuencia que sigue un pedido de principio a fin y dos diagramas de estados.

| Vista | Qué muestra |
|---|---|
| [1. General](#1-vista-general) | Los cuatro módulos, sus puertos y por dónde se hablan (HTTP o RabbitMQ) |
| [2. Inventario](#2-inventario) | Existencias, lotes de reserva, catálogo global y mensajería |
| [3. Pedidos](#3-pedidos) | La saga de un pedido, sus puertos y la persistencia |
| [4. Distribución y rutas](#4-distribución-y-rutas) | Grafo, Dijkstra, recorridos y entregas |
| [5. Ventas y Web](#5-ventas-y-web) | Registro durable de ventas, estadísticas y proxy de la interfaz |
| [6. Un pedido de principio a fin](#6-un-pedido-de-principio-a-fin) | Consulta de existencias → pedido → entrega → venta |
| [7. Estados](#7-estados) | Estados del pedido y del lote de reserva |

## 1. Vista general

Cada módulo es un proceso. Los **puertos** (interfaces) son las costuras entre módulos: `ServicioPedidos` solo conoce interfaces y cada adaptador concreto traduce a HTTP o a RabbitMQ. Las flechas punteadas con etiqueta cruzan procesos.

```mermaid
classDiagram
    direction LR

    class ModulosLocales {
        +Mapear(RouteGroupBuilder) void
    }
    class RecepcionEntregas {
        +Mapear(WebApplication) void
    }
    class IPuertoVentas {
        <<interface>>
        +RegistrarVenta(VentaEntregada) AcuseVenta
    }
    class RegistroVentas {
        +RegistrarVenta(VentaEntregada) AcuseVenta
        +Instantanea() VentaEntregada[]
    }
    class Estadisticas {
        <<static>>
    }

    class ServicioPedidos {
        +CrearPedidoAsync(string, string, LineaSolicitada[]) Task
        +TomarPendientesAsync(string, DateTimeOffset) Task
        +RegistrarEntregaAsync(EntregaRecibida) Task
        +RecuperarAsync() Task
    }
    class IClienteStockPedidos {
        <<interface>>
    }
    class IConsultaCatalogoPedidos {
        <<interface>>
    }
    class IClienteRutasPedido {
        <<interface>>
    }
    class IPuertoVentasPedidos {
        <<interface>>
    }
    class ClienteStockPedidosHttp
    class ClienteStockPedidosRabbit
    class ConsultaCatalogoHttp
    class ClienteRutasPedido
    class PuertoVentasHttp

    class ClienteInventario {
        +CrearReservar(string, string, string, LineaReserva[]) Sobre
        +CrearConfirmar(string, string, string) Sobre
        +CrearRevertir(string, string, string) Sobre
    }
    class DespachadorInventario {
        +Registrar(IManejadorMensaje) void
        +Despachar(Sobre) ResultadoDespacho
    }
    class ManejadorComandosStock
    class ProveedorStock {
        +Reservar(SolicitudReserva) ResultadoStock
        +Confirmar(SolicitudDecision) ResultadoStock
        +Revertir(SolicitudDecision) ResultadoStock
    }
    class InventarioLocal
    class IConsultaCatalogo {
        <<interface>>
        +ConsultarCatalogo() ProductoGlobal[]
    }
    class SincronizadorCatalogo

    class IPuertoPedidos {
        <<interface>>
        +TomarPendientes(string, DateTimeOffset) Carga[]
        +RegistrarEntrega(Entrega) ResultadoEntrega
    }
    class PuertoPedidosHttp
    class ServicioRecorridos
    class ConstructorRecorridos
    class GrafoRutas {
        +BuscarCamino(string, string, int) string[]
    }
    class ServicioValidacionRutasApi {
        +EsAlcanzable(string, string) bool
    }

    ModulosLocales ..> ServicioPedidos : HTTP pedidos
    ModulosLocales ..> ServicioRecorridos : HTTP recorridos
    ModulosLocales ..> IConsultaCatalogo : HTTP catalogo e inventario
    ModulosLocales ..> RegistroVentas : consulta ventas
    RecepcionEntregas ..> IPuertoVentas
    IPuertoVentas <|.. RegistroVentas
    Estadisticas ..> RegistroVentas : lee Instantanea

    ServicioPedidos ..> IClienteStockPedidos
    ServicioPedidos ..> IConsultaCatalogoPedidos
    ServicioPedidos ..> IClienteRutasPedido
    ServicioPedidos ..> IPuertoVentasPedidos
    IClienteStockPedidos <|.. ClienteStockPedidosHttp
    IClienteStockPedidos <|.. ClienteStockPedidosRabbit
    IConsultaCatalogoPedidos <|.. ConsultaCatalogoHttp
    IClienteRutasPedido <|.. ClienteRutasPedido
    IPuertoVentasPedidos <|.. PuertoVentasHttp

    ClienteStockPedidosHttp ..> DespachadorInventario : HTTP stock
    ClienteStockPedidosRabbit ..> DespachadorInventario : RabbitMQ stock
    ClienteStockPedidosHttp --> ClienteInventario : arma el sobre
    ClienteStockPedidosRabbit --> ClienteInventario : arma el sobre
    ConsultaCatalogoHttp ..> IConsultaCatalogo : HTTP catalogo
    ClienteRutasPedido ..> ServicioValidacionRutasApi : HTTP validar
    PuertoVentasHttp ..> RecepcionEntregas : HTTP entregas

    DespachadorInventario --> ManejadorComandosStock
    ManejadorComandosStock --> ProveedorStock
    ProveedorStock --> InventarioLocal
    SincronizadorCatalogo ..> InventarioLocal : lee cambios

    IPuertoPedidos <|.. PuertoPedidosHttp
    PuertoPedidosHttp ..> ServicioPedidos : HTTP cargas y entregas
    ServicioRecorridos --> IPuertoPedidos
    ServicioRecorridos --> ConstructorRecorridos
    ConstructorRecorridos --> GrafoRutas
    ServicioValidacionRutasApi --> GrafoRutas
```

Lectura rápida del flujo:

- **Web → los demás.** La interfaz habla con un solo origen; `ModulosLocales` reenvía cada ruta al módulo de su sede.
- **Pedidos → Inventario.** Consulta el catálogo global (HTTP) y manda `stock.reservar`, `stock.confirmar` y `stock.revertir` por HTTP o RabbitMQ con el **mismo sobre v1** y el mismo `DespachadorInventario` (por eso el comportamiento de negocio es idéntico en los dos transportes).
- **Pedidos → Rutas** para validar el camino; **Rutas → Pedidos** para tomar los pendientes y confirmar las entregas; **Pedidos → Web** para registrar la venta.
- **Inventario ↔ Inventario** por RabbitMQ: `SincronizadorCatalogo` publica los cambios de disponible a las otras sedes.

## 2. Inventario

```mermaid
classDiagram
    direction TB

    class Producto {
        +ProductoId string
        +Nombre string
        +PrecioUnitarioCentimos long
    }
    class StockLocal {
        +Existencia int
        +Reservada int
        +Disponible int
    }
    class LoteReserva {
        +PedidoId string
        +CoordinadoraSedeId string
        +Estado EstadoReserva
        +Lineas() LineaReserva[]
        +ConEstado(EstadoReserva) LoteReserva
    }
    class LineaReserva {
        +ProductoId string
        +Cantidad int
        +PrecioUnitarioCentimos long
    }
    class EstadoReserva {
        <<enumeration>>
        Reservada
        Confirmada
        Liberada
        Rechazada
        Inexistente
        Devuelta
    }
    class ResultadoStock {
        +Operacion string
        +EstadoReserva EstadoReserva
        +Codigo string
    }
    class ProductoGlobal {
        +Producto Producto
        +Ofertas Oferta[]
    }
    class OfertaReplicada {
        +SedeId string
        +Disponible int
        +Revision long
    }
    class SalidaPendiente {
        +MensajeId string
        +DestinoSedeId string
        +Disponible int
        +Revision long
    }

    class InventarioLocal {
        +ConsultarInventario() StockLocal[]
        +BuscarStock(string, StockLocal) bool
        +BuscarLote(string, LoteReserva) bool
        +Aplicar(Func) T
    }
    class CambioInventario {
        +ModificarStock(string, int, int) void
        +CrearLote(LoteReserva) void
        +ActualizarLote(LoteReserva) void
        +RegistrarComando(ComandoRegistrado) void
    }
    class EstadoInventario
    class ServicioReposiciones {
        +Reponer(string, string, int) ResultadoReposicion
    }
    class ProveedorStock {
        +Reservar(SolicitudReserva) ResultadoStock
        +Confirmar(SolicitudDecision) ResultadoStock
        +Liberar(SolicitudDecision) ResultadoStock
        +Revertir(SolicitudDecision) ResultadoStock
    }
    class CatalogoReplicado {
        +AplicarCambio(string, EntradaCatalogo) bool
        +AplicarInstantanea(string, EntradaCatalogo[]) int
        +ConsultarOfertas() OfertaReplicada[]
    }
    class IConsultaCatalogo {
        <<interface>>
        +EstaInicializado bool
        +ConsultarCatalogo() ProductoGlobal[]
    }
    class ConsultaCatalogo
    class CargadorInventario
    class CargadorCatalogo

    class Sobre {
        +Tipo string
        +MensajeId string
        +OrigenSedeId string
        +DestinoSedeId string
    }
    class CodificadorSobre
    class IManejadorMensaje {
        <<interface>>
        +Tipos string[]
        +Manejar(Sobre) ResultadoDespacho
    }
    class DespachadorInventario {
        +Registrar(IManejadorMensaje) void
        +Despachar(Sobre) ResultadoDespacho
    }
    class ManejadorComandosStock
    class ManejadorMensajesCatalogo
    class ClienteInventario
    class IPublicadorMensajes {
        <<interface>>
        +PublicarAsync(string, Sobre) Task
    }
    class SincronizadorCatalogo {
        +Avisar() void
        +EjecutarAsync(CancellationToken) Task
    }

    class IIndiceOrdenado {
        <<interface>>
        +Insertar(clave, valor) bool
        +Buscar(clave, valor) bool
    }
    class ArbolAvl
    class ArbolBinarioBusqueda

    class ConexionRabbit
    class PublicadorRabbit
    class ConsumidorInventario
    class ServidorSede {
        <<static>>
        +Crear(InventarioLocal, string) WebApplication
    }
    class RutasInventario
    class RutasCatalogo
    class RutasComandosStock
    class ServicioMensajeria

    StockLocal --> Producto
    LoteReserva *-- LineaReserva
    LoteReserva --> EstadoReserva
    ResultadoStock --> EstadoReserva
    ProductoGlobal --> Producto
    OfertaReplicada --> Producto

    InventarioLocal *-- EstadoInventario
    InventarioLocal ..> CambioInventario : crea por operacion
    InventarioLocal ..> SalidaPendiente
    EstadoInventario *-- ArbolAvl
    CatalogoReplicado *-- ArbolAvl
    IIndiceOrdenado <|.. ArbolAvl
    IIndiceOrdenado <|.. ArbolBinarioBusqueda
    CargadorInventario ..> InventarioLocal : arranca
    CargadorCatalogo ..> CatalogoReplicado : arranca

    ServicioReposiciones --> InventarioLocal
    ProveedorStock --> InventarioLocal
    ProveedorStock ..> ResultadoStock
    ProveedorStock ..> LoteReserva
    IConsultaCatalogo <|.. ConsultaCatalogo
    ConsultaCatalogo --> InventarioLocal
    ConsultaCatalogo --> CatalogoReplicado

    IManejadorMensaje <|.. ManejadorComandosStock
    IManejadorMensaje <|.. ManejadorMensajesCatalogo
    DespachadorInventario o-- IManejadorMensaje
    ManejadorComandosStock --> ProveedorStock
    ManejadorMensajesCatalogo --> InventarioLocal
    ManejadorMensajesCatalogo --> CatalogoReplicado
    DespachadorInventario ..> CodificadorSobre
    CodificadorSobre ..> Sobre
    ClienteInventario ..> Sobre
    ClienteInventario --> IPublicadorMensajes
    SincronizadorCatalogo --> IPublicadorMensajes
    SincronizadorCatalogo --> InventarioLocal

    IPublicadorMensajes <|.. PublicadorRabbit
    PublicadorRabbit --> ConexionRabbit
    ConsumidorInventario --> ConexionRabbit
    ConsumidorInventario --> DespachadorInventario
    ServicioMensajeria --> ConsumidorInventario
    ServicioMensajeria --> SincronizadorCatalogo
    ServidorSede ..> RutasInventario
    ServidorSede ..> RutasCatalogo
    ServidorSede ..> RutasComandosStock
    RutasInventario --> ServicioReposiciones
    RutasCatalogo --> IConsultaCatalogo
    RutasComandosStock --> DespachadorInventario
```

Puntos de diseño que el diagrama hace visibles:

- **Un solo escritor.** Toda operación pasa por `InventarioLocal.Aplicar`, que arma un `CambioInventario` en memoria, guarda el snapshot completo y solo entonces lo instala. `ProveedorStock` y `ServicioReposiciones` nunca tocan el estado directamente.
- **Estructuras propias.** Los índices son `ArbolAvl` y `ArbolBinarioBusqueda` detrás de `IIndiceOrdenado`; no se usan `Dictionary`, `List` ni `OrderBy` en el dominio.
- **Mismo manejador para HTTP y RabbitMQ.** `RutasComandosStock` (HTTP) y `ConsumidorInventario` (RabbitMQ) entregan el sobre al mismo `DespachadorInventario`.
- **`Revertir`** es la compensación: lleva un lote a un estado final desde cualquier estado (ver [estados](#7-estados)).

## 3. Pedidos

```mermaid
classDiagram
    direction TB

    class ServicioPedidos {
        +InicializarAsync() Task
        +CrearPedidoAsync(string, string, LineaSolicitada[]) Task
        +ObtenerHistorialAsync() Task
        +ObtenerPendientesAsync() Task
        +ObtenerAsync(string) Task
        +TomarPendientesAsync(string, DateTimeOffset) Task
        +RegistrarEntregaAsync(EntregaRecibida) Task
        +ReintentarVentasPendientesAsync() Task
        +RecuperarAsync() Task
        +ReintentarCancelacionesAsync() Task
    }
    class Pedido {
        +PedidoId string
        +SolicitudId string
        +Estado EstadoPedido
        +MotivoCodigo string
        +Lineas LineaPedido[]
        +Asignaciones AsignacionPedido[]
        +Progreso ProgresoSede[]
        +CalcularTotalCentimos() long
    }
    class LineaPedido {
        +ProductoId string
        +Cantidad int
        +PrecioUnitarioCentimos long
    }
    class AsignacionPedido {
        +SedeId string
        +ProductoId string
        +Cantidad int
    }
    class ProgresoSede {
        +SedeId string
        +Fase FaseSede
    }
    class FaseSede {
        <<enumeration>>
        Pendiente
        ReservaEnviada
        Reservada
        ConfirmacionEnviada
        Confirmada
        Conciliada
    }
    class EstadoPedido {
        <<enumeration>>
        Reservando
        Confirmando
        PendienteDespacho
        EnReparto
        Entregado
        Cancelando
        Cancelado
        RequiereRevision
    }
    class LineaSolicitada
    class EntregaRecibida
    class CargaPedido
    class ProductoCatalogo
    class OfertaCatalogo
    class ErrorPedidos {
        +Tipo TipoError
        +Codigo string
    }

    class IClienteStockPedidos {
        <<interface>>
        +ReservarAsync(string, string, LineaReserva[]) Task
        +ConfirmarAsync(string, string) Task
        +LiberarAsync(string, string) Task
        +RevertirAsync(string, string) Task
    }
    class IConsultaCatalogoPedidos {
        <<interface>>
        +ConsultarAsync() Task
    }
    class IClienteRutasPedido {
        <<interface>>
        +ExisteRutaAsync(string, string) Task
    }
    class IPuertoVentasPedidos {
        <<interface>>
        +EnviarAsync(Pedido) Task
    }
    class IRepositorioPedidos {
        <<interface>>
        +CargarAsync() Task
        +GuardarAsync(Pedido[]) Task
    }

    class ClienteStockPedidosHttp
    class ClienteStockPedidosRabbit
    class ConsultaCatalogoHttp
    class ClienteRutasPedido
    class PuertoVentasHttp
    class RepositorioPedidosJson

    class ServidorPedidos {
        <<static>>
    }
    class TareasPedidos {
        <<BackgroundService>>
    }

    ServicioPedidos *-- Pedido : arreglo propio
    Pedido *-- LineaPedido
    Pedido *-- AsignacionPedido
    Pedido *-- ProgresoSede
    Pedido --> EstadoPedido
    ProgresoSede --> FaseSede
    ProductoCatalogo *-- OfertaCatalogo

    ServicioPedidos --> IClienteStockPedidos
    ServicioPedidos --> IConsultaCatalogoPedidos
    ServicioPedidos --> IClienteRutasPedido
    ServicioPedidos --> IPuertoVentasPedidos
    ServicioPedidos --> IRepositorioPedidos
    ServicioPedidos ..> ErrorPedidos : lanza
    ServicioPedidos ..> LineaSolicitada
    ServicioPedidos ..> EntregaRecibida
    ServicioPedidos ..> CargaPedido

    IClienteStockPedidos <|.. ClienteStockPedidosHttp
    IClienteStockPedidos <|.. ClienteStockPedidosRabbit
    IConsultaCatalogoPedidos <|.. ConsultaCatalogoHttp
    IClienteRutasPedido <|.. ClienteRutasPedido
    IPuertoVentasPedidos <|.. PuertoVentasHttp
    IRepositorioPedidos <|.. RepositorioPedidosJson

    ServidorPedidos --> ServicioPedidos : endpoints api v1 e internos
    TareasPedidos --> ServicioPedidos : recuperar y reintentar
```

Cómo trabaja `ServicioPedidos` (todo con arreglos propios, sin `List` ni LINQ):

1. **Crear** (`CrearPedidoAsync`): valida, lee el catálogo global, reparte cada línea entre las sedes (primero la propia), valida la ruta, guarda el pedido en `RESERVANDO` y ejecuta la saga.
2. **Saga**: por cada sede proveedora, *primero se guarda la fase* (`ProgresoSede`) y *después* se llama a Inventario. Reservar → confirmar. Si cualquier paso falla, `Cancelando` + **revertir en todas las sedes** y, solo cuando todas acusan, `Cancelado`.
3. **Recuperar** (`RecuperarAsync` al arrancar y `ReintentarCancelacionesAsync` cada 3 s en `TareasPedidos`) continúa donde quedó cada pedido usando `Progreso`, sin repetir lo ya conciliado.
4. **Entrega**: `TomarPendientesAsync` y `RegistrarEntregaAsync` son el canal interno con Rutas; la venta se envía a Ventas por `IPuertoVentasPedidos` y se reintenta hasta que Ventas acusa.

## 4. Distribución y rutas

```mermaid
classDiagram
    direction TB

    class Nodo {
        +NodoId string
        +Nombre string
    }
    class Conexion {
        +NodoOrigenId string
        +NodoDestinoId string
        +Minutos int
    }
    class Sede {
        +SedeId string
        +NodoId string
    }
    class Destino {
        +DestinoId string
        +NodoId string
    }
    class DatosRutas {
        +Nodos Nodo[]
        +Conexiones Conexion[]
        +Sedes Sede[]
    }
    class Carga {
        +PedidoId string
        +DestinoId string
    }
    class Parada {
        +DestinoId string
        +Camino string[]
        +PedidoIds string[]
        +MinutosTramo int
        +MinutosAcumulados int
        +LlegadaEn DateTimeOffset
    }
    class Recorrido {
        +RecorridoId string
        +SedeId string
        +Estado string
        +Paradas Parada[]
        +MinutosTotales int
    }
    class Entrega
    class ResultadoEntrega
    class EstadoPersistenciaRecorridos

    class CargadorRutas {
        <<static>>
        +Cargar(string) DatosRutas
    }
    class ValidadorRutas {
        <<static>>
        +Validar(DatosRutas) void
    }
    class GrafoRutas {
        +ObtenerMinutos(string, string) int
        +BuscarCamino(string, string, int) string[]
    }
    class ConstructorRecorridos {
        +ObtenerNodoDestino(string) string
        +ConstruirSiguienteParada(string, Carga[], int, DateTimeOffset) Parada
    }
    class ServicioRecorridos {
        +IniciarRecorrido(string, string, DateTimeOffset) Recorrido
        +ObtenerSiguienteParada(string) Parada
        +RegistrarEntrega(string, string, DateTimeOffset) ResultadoEntrega
    }
    class AlmacenRecorridos {
        +Guardar(EstadoPersistenciaRecorridos) void
        +Cargar() EstadoPersistenciaRecorridos
    }
    class IPuertoPedidos {
        <<interface>>
        +TomarPendientes(string, DateTimeOffset) Carga[]
        +RegistrarEntrega(Entrega) ResultadoEntrega
    }
    class PuertoPedidosHttp
    class PuertoPedidosNoDisponible
    class ServicioRecorridosApi
    class ServicioDestinosApi
    class ServicioValidacionRutasApi {
        +EsAlcanzable(string, string) bool
    }

    DatosRutas *-- Nodo
    DatosRutas *-- Conexion
    DatosRutas *-- Sede
    Recorrido *-- Parada
    Parada ..> Carga
    CargadorRutas ..> DatosRutas : lee rutas.json
    ValidadorRutas ..> DatosRutas
    GrafoRutas ..> DatosRutas : matriz de adyacencia
    ConstructorRecorridos --> GrafoRutas : Dijkstra
    ConstructorRecorridos --> Destino
    ServicioRecorridos --> ConstructorRecorridos
    ServicioRecorridos --> IPuertoPedidos
    ServicioRecorridos --> AlmacenRecorridos
    ServicioRecorridos ..> Recorrido
    AlmacenRecorridos ..> EstadoPersistenciaRecorridos
    IPuertoPedidos <|.. PuertoPedidosHttp
    IPuertoPedidos <|.. PuertoPedidosNoDisponible
    IPuertoPedidos ..> Entrega
    IPuertoPedidos ..> ResultadoEntrega
    ServicioRecorridosApi --> ServicioRecorridos
    ServicioDestinosApi --> GrafoRutas
    ServicioValidacionRutasApi --> GrafoRutas
```

- `GrafoRutas` guarda una **matriz de adyacencia** y ejecuta **Dijkstra** con arreglos (`distancias`, `visitados`, `anteriores`); el desempate entre nodos es ordinal por identificador.
- `ConstructorRecorridos` elige el **siguiente destino pendiente con menos minutos desde la ubicación actual** (calculando un camino por cada candidato) y arma cada `Parada` con sus minutos acumulados; el tiempo total del recorrido es `MinutosTotales`.
- `ServicioValidacionRutasApi.EsAlcanzable` usa el mismo `BuscarCamino`: es lo que consulta Pedidos antes de aceptar un destino.

## 5. Ventas y Web

```mermaid
classDiagram
    direction TB

    class IPuertoVentas {
        <<interface>>
        +RegistrarVenta(VentaEntregada) AcuseVenta
    }
    class RegistroVentas {
        +RegistrarVenta(VentaEntregada) AcuseVenta
        +Instantanea() VentaEntregada[]
        +Dispose() void
    }
    class Vector {
        +Agregar(T) void
        +Copia() T[]
    }
    class VentaEntregada {
        +PedidoId Guid
        +SedeId string
        +DestinoId string
        +MinutosTraslado int
        +Lineas LineaVenta[]
        +TotalCentimos long
    }
    class LineaVenta {
        +ProductoId string
        +Cantidad int
        +PrecioUnitarioCentimos long
    }
    class AcuseVenta
    class ErrorVenta
    class Estadisticas {
        <<static>>
        +Historial(VentaEntregada[]) VentaEntregada[]
        +Ingresos(VentaEntregada[]) decimal
        +Productos(VentaEntregada[]) ProductoVendido[]
        +Estrella(ProductoVendido[]) ProductoVendido
        +PeoresPedidos(VentaEntregada[]) Rendimiento[]
    }
    class ProductoVendido
    class Rendimiento
    class ServidorWeb {
        <<static>>
        +Crear(WebApplicationBuilder) WebApplication
    }
    class ModulosLocales {
        +Mapear(RouteGroupBuilder) void
    }
    class RecepcionEntregas {
        <<static>>
        +Mapear(WebApplication) void
    }

    IPuertoVentas <|.. RegistroVentas
    RegistroVentas *-- Vector
    RegistroVentas ..> VentaEntregada
    RegistroVentas ..> ErrorVenta : lanza
    RegistroVentas ..> AcuseVenta
    VentaEntregada *-- LineaVenta
    Estadisticas ..> VentaEntregada
    Estadisticas ..> ProductoVendido
    Estadisticas ..> Rendimiento
    ServidorWeb ..> RegistroVentas
    ServidorWeb ..> Estadisticas
    ServidorWeb ..> ModulosLocales
    ServidorWeb ..> RecepcionEntregas
    RecepcionEntregas --> IPuertoVentas
```

Este diagrama coincide con el DI3 de [`WebVentas/diseno.md`](../WebVentas/diseno.md), ampliado con `ServidorWeb`, `ModulosLocales` y `RecepcionEntregas`.

## 6. Un pedido de principio a fin

Del navegador a la venta: consulta de existencias, pedido repartido entre dos sedes, recorrido, entrega y registro de la venta. Los nombres entre paréntesis son las clases del diagrama.

```mermaid
sequenceDiagram
    autonumber
    actor D as Dependiente
    participant W as Web (ModulosLocales)
    participant P as Pedidos (ServicioPedidos)
    participant IA as Inventario SJ (ProveedorStock)
    participant IB as Inventario LIB (ProveedorStock)
    participant R as Rutas (ServicioRecorridos)
    participant V as Ventas (RegistroVentas)

    D->>W: Consultar existencias y catálogo global
    W->>IA: GET inventario y catalogo (CatalogoReplicado + InventarioLocal)
    IA-->>W: existencias propias y ofertas de otras sedes
    D->>W: Nuevo pedido: 7 cafés a Heredia
    W->>P: POST pedidos (solicitudId, destino, líneas)
    P->>IA: GET catalogo (IConsultaCatalogoPedidos)
    P->>P: Asignar: SJ 5 y LIB 2 (se guarda RESERVANDO)
    P->>R: GET rutas validar (ExisteRutaAsync, Dijkstra)
    R-->>P: alcanzable
    P->>IA: stock.reservar 5
    P->>IB: stock.reservar 2
    P->>P: estado CONFIRMANDO
    P->>IA: stock.confirmar
    P->>IB: stock.confirmar
    P-->>W: 201 PENDIENTE_DESPACHO
    Note over P,IB: Si cualquier paso falla: CANCELANDO, stock.revertir en SJ y LIB, y CANCELADO cuando ambas acusan
    D->>W: Iniciar recorrido
    W->>R: POST recorridos
    R->>P: cargas del corte (TomarPendientesAsync)
    P-->>R: pedidos pendientes pasan a EN_REPARTO
    R->>R: Dijkstra: siguiente destino con menos minutos
    D->>W: Confirmar entrega
    W->>R: POST entregas
    R->>P: entrega (hora de llegada y minutos acumulados)
    P->>P: ENTREGADO y venta pendiente de envío (se guarda)
    P->>V: POST entregas (VentaEntregada, clave interna)
    V-->>P: acuse (idempotente por pedidoId)
    D->>W: Ventas y estadísticas
    W->>V: historial, ingresos, producto estrella, peores pedidos
```

## 7. Estados

### Pedido

```mermaid
stateDiagram-v2
    [*] --> Cancelado : sin stock suficiente o destino sin ruta
    [*] --> Reservando : pedido aceptado
    Reservando --> Confirmando : todas las sedes reservaron
    Reservando --> Cancelando : una sede rechazó o no respondió
    Confirmando --> PendienteDespacho : todas las sedes confirmaron
    Confirmando --> Cancelando : una sede rechazó o no respondió la confirmación
    Cancelando --> Cancelado : todas las sedes acusaron la reversión
    Cancelando --> RequiereRevision : una sede rechazó revertir
    Cancelando --> Cancelando : una sede no responde, se reintenta
    PendienteDespacho --> EnReparto : Rutas toma el pedido
    EnReparto --> Entregado : Rutas confirma la entrega
    Cancelado --> [*]
    Entregado --> [*]
```

### Lote de reserva en una sede proveedora

```mermaid
stateDiagram-v2
    [*] --> Reservada : stock.reservar
    [*] --> Rechazada : stock.reservar inválido o sin stock
    [*] --> Liberada : stock.liberar o stock.revertir antes de reservar
    Reservada --> Confirmada : stock.confirmar descuenta la existencia
    Reservada --> Liberada : stock.liberar o stock.revertir
    Rechazada --> Liberada : stock.liberar o stock.revertir
    Confirmada --> Devuelta : stock.revertir devuelve la existencia
    Liberada --> [*]
    Devuelta --> [*]
```

`stock.revertir` es idempotente: sobre `Liberada` o `Devuelta` responde OK sin tocar nada, así que repetirlo (reintento, reinicio o reentrega) nunca devuelve el stock dos veces.
