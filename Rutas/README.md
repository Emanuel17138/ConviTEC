# Rutas — ConviTEC

Grafo de destinos y recorridos de entrega de una sede (C#, .NET 10).

```powershell
dotnet build Rutas/ConviTEC.Rutas.slnx
dotnet test Rutas/ConviTEC.Rutas.slnx
$env:Pedidos__Url = 'http://127.0.0.1:5201'; $env:CONVITEC_CLAVE_INTERNA = 'clave'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5155'
dotnet run --project Rutas/src/ConviTEC.Rutas.Api
```

Debe iniciarse por HTTP: el perfil `https` redirige y la web no sigue redirecciones. Las sedes y sus códigos (`SEDE_SJ`, `SEDE_LIB`, `SEDE_ALA`, `SEDE_LIM`) salen de `src/ConviTEC.Rutas/Datos/rutas.json`. El estado de los recorridos se guarda por omisión en `src/ConviTEC.Rutas.Api/Datos/recorridos.json` (no se versiona). Con la variable `Rutas__Recorridos` (o `Rutas:Recorridos`) se puede indicar otro archivo; los scripts de `scripts/` lo hacen para que cada sede de una misma computadora tenga el suyo.

## API (`/api/v1`)

| Operación | Respuesta |
|---|---|
| `GET /destinos` | Nodos del grafo `{nodoId, nombre}` |
| `GET /rutas/validar?origen=&destino=` | `{alcanzable}` según la búsqueda de camino del grafo. El origen puede ser una sede (`SEDE_SJ`) o un nodo |
| `POST /recorridos` `{sedeId, recorridoId?, corteEn?}` | Inicia un recorrido tomando de Pedidos los pendientes hasta el corte. `recorridoId` debe ser un UUID (se genera si falta). Repetirlo con el mismo id devuelve el mismo recorrido; `503 PEDIDOS_NO_DISPONIBLE` si Pedidos falla (se reintenta con el mismo id) |
| `GET /recorridos`, `GET /recorridos/{id}` | Salidas (más reciente primero) y detalle con las paradas completadas |
| `GET /recorridos/{id}/siguiente` | Calcula y fija la siguiente parada; repetirlo devuelve la misma |
| `POST /recorridos/{id}/entregas` `{pedidoId}` | Confirma un pedido de la parada en proceso. Rutas avisa a Pedidos y solo después la da por hecha. `409 ENTREGA_ANTICIPADA` si aún no llega la hora de la parada, `409 SIN_PARADA_EN_PROCESO` si no se calculó, `400 PEDIDO_FUERA_DE_PARADA` |

Con `Rutas__ModoDemostracion=true` la hora de llegada se considera alcanzada al confirmar; los minutos y la hora registrados no cambian.
