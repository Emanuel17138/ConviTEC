# Diseño del módulo del integrante 4

## DI1 · Necesidad y criterios

El dependiente debe explicar cuánto vendió su sede, qué producto generó más ingresos y cuáles entregas rindieron menos por minuto. Los precios cambian y un acuse puede perderse después de cobrar. La evidencia de cada venta debe sobrevivir a ambos eventos. El módulo utiliza los requisitos RF10–RF12 y las reglas RNF06, RNF09 y RNF14–RNF19.

| Aspecto | Aplicación al diseño |
|---|---|
| Costo de operación | Se utilizan archivos locales y el servidor .NET del proyecto. La recuperación debe funcionar en los equipos de las sedes. |
| Recursos y ambiente | Una entrega escribe un archivo. Las consultas calculan indicadores bajo demanda. No se mide carbono ni se solicita infraestructura adicional. |
| Uso social y cultural | Interfaz en español, importes en colones y fechas de Costa Rica. Tablas con encabezados y formularios con etiquetas permiten navegar con teclado. |
| Salud y seguridad pública | La pantalla muestra tiempos de rutas calculados por otro módulo. El rendimiento económico es un indicador histórico. La aplicación carece de controles de conducción. |

## DI2 · Alternativas para conservar ventas

| Criterio | Un snapshot de todas las ventas | Un archivo inmutable por pedido |
|---|---|---|
| Escritura al entregar | Serializa todas las ventas más la nueva. Reemplaza el snapshot en una operación. | Serializa las líneas de una venta. Publica el archivo con el UUID del pedido. |
| Recuperación | Lee un único archivo cuyo tamaño crece con el historial. | Recorre los archivos definitivos y comprueba sede, UUID, líneas y montos. |
| Costo y diagnóstico | Pocas entradas de directorio. Un snapshot dañado compromete el conjunto. | Más entradas de directorio. La ruta identifica la venta que requiere revisión. |
| Repetición tras reinicio | El snapshot debe incluir todas las claves procesadas. | El propio archivo conserva la clave y el contenido histórico. |

Se eligió un archivo por pedido porque las ventas entregadas son inmutables. La escritura crece con las líneas del pedido. El costo asumido es recorrer el directorio al arrancar y mantener una copia local en memoria.

## DI3 · Clases, estructuras y algoritmos

```mermaid
classDiagram
    class IPuertoVentas {
        <<interface>>
        +RegistrarVenta(VentaEntregada) AcuseVenta
    }
    class RegistroVentas {
        +RegistrarVenta(VentaEntregada) AcuseVenta
        +Instantanea() VentaEntregada[]
    }
    class Estadisticas {
        +Productos(ventas) ProductoVendido[]
        +PeoresPedidos(ventas) Rendimiento[]
    }
    IPuertoVentas <|.. RegistroVentas
    RecepcionEntregas ..> IPuertoVentas
    RegistroVentas *-- Vector
    RegistroVentas ..> VentaEntregada
    VentaEntregada *-- LineaVenta
    ServidorWeb ..> Estadisticas
    ServidorWeb ..> RegistroVentas
    ServidorWeb ..> ModulosLocales
```

Un vector propio guarda las ventas en memoria y duplica su capacidad cuando se llena. La búsqueda de un UUID es lineal. Un candado serializa validación, escritura y actualización del índice. Los lectores obtienen una copia con arreglos de líneas independientes. El archivo temporal se vacía a disco y se renombra dentro del mismo directorio antes del acuse. Un temporal que dejó una caída queda fuera de la recuperación y puede reutilizarse al reintentar.

Para un total de L líneas y P productos, la agregación por búsqueda lineal cuesta O(L·P). El ordenamiento por inserción cuesta O(n²) en el peor caso y usa espacio auxiliar constante sobre el arreglo de salida. El volumen del ejercicio favorece estructuras sencillas que el equipo puede implementar y explicar. La estrella se elige por ingresos acumulados. La comparación de rendimiento usa productos cruzados de enteros de 128 bits. Los empates se resuelven por ID ascendente.

## DI4 · Validación

| Requisito | Evidencia reproducible |
|---|---|
| RF10 · Venta local durable | Reenvíos concurrentes, reinicio, conflicto de clave, rechazo de sede ajena y recuperación después de un fallo de disco. |
| RF11 · Estadísticas | Historial vacío, traslado cero, precio que cambia entre ventas, empates ordinales y cocientes que coinciden al redondear. |
| RF12 · Contrato HTTP | Pruebas del acuse interno y las cinco consultas de ventas. La consulta de «siguiente» comprueba primero la sede propietaria. Un módulo sin configurar devuelve 503. |
| RF12 · Operación integrada | Seguir en la web el procedimiento del README cuando Inventario, Pedidos y Rutas estén disponibles. Comparar el total y los minutos del pedido entregado con la venta. |
