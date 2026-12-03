<#
.SYNOPSIS
  Recorre el flujo completo de la aplicacion contra los cuatro servicios reales de una sede.

.DESCRIPTION
  Pide dos pedidos por la API de la web (4 panes de 500 colones y un cafe de 3 000 colones), los despacha en dos
  recorridos reales de Rutas (pan a Heredia = 20 min, cafe a Paraiso = 60 min), confirma las entregas y comprueba:
  stock de Inventario, estados de Pedidos, recorridos de Rutas y ventas y estadisticas de la web.
  No simula ningun modulo: todos los servicios son los reales. Antes ejecute ./scripts/iniciar-sede.ps1 -Limpiar.
  Sale con codigo 0 si todo coincide.
#>
param(
    [string]$Url = 'http://127.0.0.1:5301'
)
$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/')
$fallos = [System.Collections.Generic.List[string]]::new()

function Comprobar([string]$nombre, $obtenido, $esperado) {
    if ("$obtenido" -eq "$esperado") { Write-Host ('  OK   ' + $nombre + ' = ' + $obtenido) }
    else { Write-Host ('  FALLA ' + $nombre + ': esperado ' + $esperado + ' y se obtuvo ' + $obtenido) -ForegroundColor Red; $fallos.Add($nombre) }
}
function Leer([string]$ruta) {
    # Windows PowerShell 5.1 entrega un arreglo JSON como un solo objeto; ForEach-Object lo desenrolla.
    Invoke-RestMethod -Uri ($Url + '/api/v1/' + $ruta) | ForEach-Object { $_ }
}
function Enviar([string]$ruta, [string]$json) {
    Invoke-RestMethod -Method Post -Uri ($Url + '/api/v1/' + $ruta) -Body $json -ContentType 'application/json; charset=utf-8'
}
function Existencia([string]$producto) { (@(Leer 'inventario') | Where-Object { $_.producto.productoId -eq $producto }).existencia }

function Pedir([string]$producto, [int]$cantidad, [string]$destino) {
    $solicitud = [guid]::NewGuid().ToString()
    $json = '{"solicitudId":"' + $solicitud + '","destinoId":"' + $destino + '","lineas":[{"productoId":"' + $producto + '","cantidad":' + $cantidad + '}]}'
    return @{ solicitud = $solicitud; json = $json; pedido = (Enviar 'pedidos' $json) }
}

try {
    Write-Host ('Comprobando la sede en ' + $Url + ' ...')
    $sede = Leer 'sede'
    Write-Host ('  sede ' + $sede.sedeId)
    $ventasAntes = @(Leer 'ventas').Count
    $ingresosAntes = [long](Leer 'estadisticas/ingresos').totalCentimos
    $canceladosAntes = @(@(Leer 'pedidos') | Where-Object { $_.estado -eq 'CANCELADO' }).Count
    $limpia = ($ventasAntes -eq 0)
    $panAntes = [int](Existencia 'PAN'); $cafAntes = [int](Existencia 'CAF')
    Write-Host ('  existencias iniciales: PAN ' + $panAntes + ', CAF ' + $cafAntes + '; ventas previas: ' + $ventasAntes)

    # ---------- Pan ----------
    Write-Host 'Pedido 1: 4 panes a Heredia...'
    $uno = Pedir 'PAN' 4 'HER'
    $pan = $uno.pedido
    Comprobar 'estado del pedido de pan' $pan.estado 'PENDIENTE_DESPACHO'
    Comprobar 'total del pedido de pan (centimos)' $pan.totalCentimos 200000
    Comprobar 'sede que abastece el pan' $pan.asignaciones[0].sedeId $sede.sedeId
    Comprobar 'existencia de PAN descontada' (Existencia 'PAN') ($panAntes - 4)
    $repetido = Enviar 'pedidos' $uno.json
    Comprobar 'reenviar la misma solicitud devuelve el mismo pedido' $repetido.pedidoId $pan.pedidoId
    Comprobar 'reenviar no vuelve a descontar PAN' (Existencia 'PAN') ($panAntes - 4)
    Comprobar 'el historial sigue con un solo pedido nuevo' @(@(Leer 'pedidos') | Where-Object { $_.solicitudId -eq $uno.solicitud }).Count 1

    Write-Host 'Despacho del pan: iniciar recorrido, calcular la parada y confirmar la entrega...'
    $r1 = Enviar 'recorridos' '{}'
    Comprobar 'recorrido 1 en curso' $r1.estado 'EN_CURSO'
    Comprobar 'el pedido de pan pasa a EN_REPARTO' (Leer ('pedidos/' + $pan.pedidoId)).estado 'EN_REPARTO'
    $p1 = (Leer ('recorridos/' + $r1.recorridoId + '/siguiente')).parada
    Comprobar 'parada del pan: destino' $p1.destinoId 'HER'
    Comprobar 'parada del pan: minutos acumulados' $p1.minutosAcumulados 20
    $e1 = Enviar ('recorridos/' + $r1.recorridoId + '/entregas') ('{"pedidoId":"' + $pan.pedidoId + '"}')
    Comprobar 'acuse de entrega del pan' $e1.estado 'ENTREGADO'
    Comprobar 'pedido de pan ENTREGADO' (Leer ('pedidos/' + $pan.pedidoId)).estado 'ENTREGADO'
    Comprobar 'recorrido 1 finalizado' (Leer ('recorridos/' + $r1.recorridoId)).estado 'FINALIZADO'
    Comprobar 'tiempo total del recorrido 1 (min)' (Leer ('recorridos/' + $r1.recorridoId)).minutosTotales 20
    Comprobar 'ventas tras entregar el pan' @(Leer 'ventas').Count ($ventasAntes + 1)

    # ---------- Cafe ----------
    Write-Host 'Pedido 2: 1 cafe a Paraiso...'
    $dos = Pedir 'CAF' 1 'PAR'
    $cafe = $dos.pedido
    Comprobar 'estado del pedido de cafe' $cafe.estado 'PENDIENTE_DESPACHO'
    Comprobar 'total del pedido de cafe (centimos)' $cafe.totalCentimos 300000
    Comprobar 'existencia de CAF descontada' (Existencia 'CAF') ($cafAntes - 1)
    Comprobar 'solo el cafe queda pendiente de despacho' @(Leer 'pedidos/pendientes').Count 1

    Write-Host 'Despacho del cafe...'
    $r2 = Enviar 'recorridos' '{}'
    $p2 = (Leer ('recorridos/' + $r2.recorridoId + '/siguiente')).parada
    Comprobar 'parada del cafe: destino' $p2.destinoId 'PAR'
    Comprobar 'parada del cafe: minutos acumulados' $p2.minutosAcumulados 60
    $e2 = Enviar ('recorridos/' + $r2.recorridoId + '/entregas') ('{"pedidoId":"' + $cafe.pedidoId + '"}')
    Comprobar 'acuse de entrega del cafe' $e2.estado 'ENTREGADO'
    Comprobar 'pedido de cafe ENTREGADO' (Leer ('pedidos/' + $cafe.pedidoId)).estado 'ENTREGADO'
    Comprobar 'tiempo total del recorrido 2 (min)' (Leer ('recorridos/' + $r2.recorridoId)).minutosTotales 60

    # ---------- Ventas ----------
    Write-Host 'Comprobando ventas y estadisticas en la web...'
    $ventas = @(Leer 'ventas')
    Comprobar 'ventas registradas' $ventas.Count ($ventasAntes + 2)
    Comprobar 'ingresos nuevos (centimos, 5 000 colones)' ([long](Leer 'estadisticas/ingresos').totalCentimos - $ingresosAntes) 500000
    $peores = @(Leer 'estadisticas/peores-pedidos')
    $rPan = $peores | Where-Object { $_.pedidoId -eq $pan.pedidoId }
    $rCafe = $peores | Where-Object { $_.pedidoId -eq $cafe.pedidoId }
    Comprobar 'colones por minuto del cafe' $rCafe.colonesPorMinuto 50
    Comprobar 'colones por minuto del pan' $rPan.colonesPorMinuto 100
    $posCafe = [array]::IndexOf(@($peores | ForEach-Object { $_.pedidoId }), $cafe.pedidoId)
    $posPan = [array]::IndexOf(@($peores | ForEach-Object { $_.pedidoId }), $pan.pedidoId)
    Comprobar 'el cafe va antes que el pan entre los peores pedidos' ($posCafe -lt $posPan) $true
    if ($limpia) {
        $productos = @(Leer 'estadisticas/productos')
        Comprobar 'primero por unidades' $productos[0].productoId 'PAN'
        Comprobar 'unidades de PAN' $productos[0].unidades 4
        Comprobar 'estrella por ingresos' (Leer 'estadisticas/producto-estrella').producto.productoId 'CAF'
    } else {
        Write-Host '  (se omiten los rankings absolutos: la sede ya tenia ventas; use iniciar-sede.ps1 -Limpiar)' -ForegroundColor Yellow
    }

    # ---------- Cancelaciones: no deben dejar rastro en el inventario ----------
    Write-Host 'Pedido 3: mas cafe del que hay (se cancela por falta de stock)...'
    $imposible = (Pedir 'CAF' 999 'HER').pedido
    Comprobar 'pedido sin stock queda CANCELADO' $imposible.estado 'CANCELADO'
    Comprobar 'motivo de la cancelacion por stock' $imposible.motivo.codigo 'STOCK_INSUFICIENTE'
    Write-Host 'Pedido 4: destino sin ruta (se cancela por ruta invalida)...'
    $sinRuta = (Pedir 'PAN' 1 'XXX').pedido
    Comprobar 'pedido sin ruta queda CANCELADO' $sinRuta.estado 'CANCELADO'
    Comprobar 'motivo de la cancelacion por ruta' $sinRuta.motivo.codigo 'DESTINO_INALCANZABLE'
    $inventarioFinal = @(Leer 'inventario')
    Comprobar 'las cancelaciones no dejan unidades reservadas' (($inventarioFinal | ForEach-Object { [int]$_.reservada } | Measure-Object -Sum).Sum) 0
    Comprobar 'CAF no se descuenta por la cancelacion' (Existencia 'CAF') ($cafAntes - 1)
    Comprobar 'PAN no se descuenta por la cancelacion' (Existencia 'PAN') ($panAntes - 4)
    Comprobar 'los cancelados no quedan pendientes de entrega' @(Leer 'pedidos/pendientes').Count 0
    Comprobar 'el historial conserva los pedidos cancelados' @(@(Leer 'pedidos') | Where-Object { $_.estado -eq 'CANCELADO' }).Count ($canceladosAntes + 2)
    Comprobar 'la cancelacion no genera ventas' @(Leer 'ventas').Count ($ventasAntes + 2)

    # ---------- Idempotencia de la entrega ----------
    Write-Host 'Reenviando la confirmacion de la entrega del pan (no debe duplicar la venta)...'
    $otra = Enviar ('recorridos/' + $r1.recorridoId + '/entregas') ('{"pedidoId":"' + $pan.pedidoId + '"}')
    Comprobar 'acuse repetido' $otra.estado 'ENTREGADO'
    Comprobar 'ventas siguen igual' @(Leer 'ventas').Count ($ventasAntes + 2)
    Comprobar 'existencias finales PAN' (Existencia 'PAN') ($panAntes - 4)
    Comprobar 'existencias finales CAF' (Existencia 'CAF') ($cafAntes - 1)
}
catch {
    Write-Host ('No se pudo completar la prueba: ' + $_.Exception.Message) -ForegroundColor Red
    if ($_.ErrorDetails -and $_.ErrorDetails.Message) { Write-Host $_.ErrorDetails.Message -ForegroundColor Red }
    exit 2
}

if ($fallos.Count -gt 0) { Write-Host ('Resultado: ' + $fallos.Count + ' comprobacion(es) fallaron.') -ForegroundColor Red; exit 1 }
Write-Host 'Resultado: todas las comprobaciones pasaron.' -ForegroundColor Green
