<#
.SYNOPSIS
  Sustituye temporalmente a Pedidos: envía a la sede el caso pan y café y comprueba las estadísticas.

.DESCRIPTION
  Usa el endpoint real POST /interno/v1/entregas de la web. La sede debe estar en marcha con
  CONVITEC_CLAVE_ENTREGAS definida. El script es el único emisor simulado: Pedidos todavía no llama a Ventas.
  Se puede ejecutar varias veces y también después de reiniciar la sede: las entregas son idempotentes
  y los totales esperados no cambian.

.EXAMPLE
  $env:CONVITEC_CLAVE_ENTREGAS = 'clave-de-prueba'
  dotnet run --project WebVentas/src/ConviTEC.Web -- --sede SJ --datos C:\convitec-datos --urls http://127.0.0.1:5301
  # En otra terminal:
  ./WebVentas/scripts/demo-entregas.ps1 -Clave 'clave-de-prueba'
#>
param(
    [string]$Url = 'http://127.0.0.1:5301',
    [Parameter(Mandatory)][string]$Clave,
    [string]$Sede = 'SJ'
)
$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/')

Write-Host 'Emisor simulado: este script hace el papel de Pedidos. No es el módulo real.' -ForegroundColor Yellow

$recorrido = '30000000-0000-4000-8000-000000000001'
$pan = @"
{"pedidoId":"10000000-0000-4000-8000-0000000000a1","sedeId":"$Sede","recorridoId":"$recorrido","destinoId":"HER","entregadoEn":"2026-11-25T11:20:00-06:00","minutosTraslado":20,"lineas":[{"productoId":"PAN","nombre":"Pan","cantidad":4,"precioUnitarioCentimos":50000}],"totalCentimos":200000}
"@
$cafe = @"
{"pedidoId":"10000000-0000-4000-8000-0000000000a2","sedeId":"$Sede","recorridoId":"$recorrido","destinoId":"HER","entregadoEn":"2026-11-25T12:00:00-06:00","minutosTraslado":60,"lineas":[{"productoId":"CAF","nombre":"Café","cantidad":1,"precioUnitarioCentimos":300000}],"totalCentimos":300000}
"@

function Enviar([string]$cuerpo) {
    Invoke-RestMethod -Method Post -Uri "$Url/interno/v1/entregas" -Body $cuerpo `
        -ContentType 'application/json; charset=utf-8' -Headers @{ 'X-ConviTEC-Entregas' = $Clave }
}

$fallos = [System.Collections.Generic.List[string]]::new()
function Comprobar([string]$nombre, $obtenido, $esperado) {
    if ("$obtenido" -eq "$esperado") { Write-Host "  OK   $nombre = $obtenido" }
    else { Write-Host "  FALLA ${nombre}: esperado $esperado y se obtuvo $obtenido" -ForegroundColor Red; $fallos.Add($nombre) }
}

try {
    Write-Host "Comprobando que la sede responde en $Url ..."
    $respuestaSede = Invoke-RestMethod -Uri "$Url/api/v1/sede"
    Comprobar 'sedeId de la web' $respuestaSede.sedeId $Sede

    Write-Host 'Enviando las dos entregas, cada una dos veces (reenvío tras un acuse perdido)...'
    foreach ($evento in @($pan, $cafe, $pan, $cafe)) {
        $acuse = Enviar $evento
        Write-Host "  acuse 200 para el pedido $($acuse.pedidoId)"
    }

    Write-Host 'Comprobando ventas y estadísticas...'
    # Windows PowerShell 5.1 entrega un arreglo JSON como un solo objeto; ForEach-Object lo desenrolla.
    $ventas = @(Invoke-RestMethod -Uri "$Url/api/v1/ventas" | ForEach-Object { $_ })
    $ingresos = Invoke-RestMethod -Uri "$Url/api/v1/estadisticas/ingresos"
    $productos = @(Invoke-RestMethod -Uri "$Url/api/v1/estadisticas/productos" | ForEach-Object { $_ })
    $estrella = Invoke-RestMethod -Uri "$Url/api/v1/estadisticas/producto-estrella"
    $peores = @(Invoke-RestMethod -Uri "$Url/api/v1/estadisticas/peores-pedidos" | ForEach-Object { $_ })

    Comprobar 'ventas registradas (sin duplicados)' $ventas.Count 2
    Comprobar 'ingresos en céntimos (5 000 colones)' $ingresos.totalCentimos 500000
    Comprobar 'primero por unidades' $productos[0].productoId 'PAN'
    Comprobar 'unidades de PAN' $productos[0].unidades 4
    Comprobar 'estrella por ingresos' $estrella.producto.productoId 'CAF'
    Comprobar 'peor pedido (primero)' $peores[0].pedidoId '10000000-0000-4000-8000-0000000000a2'
    Comprobar 'colones por minuto del café' $peores[0].colonesPorMinuto 50
    Comprobar 'colones por minuto del pan' $peores[1].colonesPorMinuto 100
}
catch {
    Write-Host "No se pudo completar la comprobación: $($_.Exception.Message)" -ForegroundColor Red
    exit 2
}

if ($fallos.Count -gt 0) { Write-Host "Resultado: $($fallos.Count) comprobación(es) fallaron." -ForegroundColor Red; exit 1 }
Write-Host 'Resultado: todas las comprobaciones pasaron. Reinicie la sede y ejecute el script otra vez: los totales no deben cambiar.' -ForegroundColor Green
