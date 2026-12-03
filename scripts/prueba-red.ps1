<#
.SYNOPSIS
  Comprueba que las sedes repartidas en varios equipos se ven y se abastecen entre si por RabbitMQ.

.DESCRIPTION
  Se ejecuta contra la web de UNA sede (por omision http://127.0.0.1:5301) con todas las sedes ya en marcha
  (scripts/sedes-equipo.ps1 en cada equipo). Comprueba:
    1. El catalogo de esa sede trae la oferta del producto de las cuatro sedes: la replica llego por mensajeria,
       incluso la de sedes que corren en otro equipo (espera hasta -EsperaSegundos).
    2. Un pedido mayor que la existencia propia se reparte: queda PENDIENTE_DESPACHO con asignaciones en la sede
       propia y en al menos una remota (la reserva y la confirmacion viajaron por RabbitMQ).
    3. El catalogo de esa sede refleja el descuento en cada sede remota que abasteció parte del pedido.
  Guarda la evidencia en datos-sedes\evidencia-red.txt. Sale con codigo 0 si todo coincide.
  Use datos limpios (-Limpiar al arrancar): la prueba calcula cuanto pedir a partir de lo que el catalogo informa.

.EXAMPLE
  ./scripts/prueba-red.ps1                                   # contra la sede de este equipo en el puerto 5301
  ./scripts/prueba-red.ps1 -Url http://127.0.0.1:5311        # contra la segunda sede de este equipo
#>
param(
    [string]$Url = 'http://127.0.0.1:5301',
    [string[]]$Sedes = @('SEDE_SJ', 'SEDE_LIB', 'SEDE_ALA', 'SEDE_LIM'),
    [string]$Producto = 'PAN',
    [string]$Destino = 'HER',
    [int]$Extra = 5,
    [int]$EsperaSegundos = 60
)
$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/')
$Sedes = @($Sedes | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$fallos = [System.Collections.Generic.List[string]]::new()
$evidencia = [System.Collections.Generic.List[string]]::new()
$archivoEvidencia = Join-Path $PSScriptRoot '..\datos-sedes\evidencia-red.txt'

function Anotar([string]$linea, [string]$color = '') {
    if ($color) { Write-Host $linea -ForegroundColor $color } else { Write-Host $linea }
    $evidencia.Add($linea)
}
function Comprobar([string]$nombre, $obtenido, $esperado) {
    if ("$obtenido" -eq "$esperado") { Anotar ('  OK    ' + $nombre + ' = ' + $obtenido) }
    else { Anotar ('  FALLA ' + $nombre + ': esperado ' + $esperado + ' y se obtuvo ' + $obtenido) 'Red'; $fallos.Add($nombre) }
}
function Leer([string]$ruta) {
    # Windows PowerShell 5.1 entrega un arreglo JSON como un solo objeto; ForEach-Object lo desenrolla.
    Invoke-RestMethod -Uri ($Url + '/api/v1/' + $ruta) -TimeoutSec 10 | ForEach-Object { $_ }
}
# Ofertas del producto en el catalogo de esta sede: hashtable sedeId -> disponible.
function Ofertas {
    $mapa = @{}
    foreach ($p in @(Leer 'catalogo')) {
        if ($p.producto.productoId -ne $Producto) { continue }
        foreach ($o in @($p.ofertas)) { $mapa[$o.sedeId] = [int]$o.disponible }
    }
    return $mapa
}
function Resumen([hashtable]$mapa) { (($Sedes | ForEach-Object { $_ + '=' + $(if ($mapa.ContainsKey($_)) { $mapa[$_] } else { '?' }) }) -join '  ') }

try {
    Anotar ('Prueba de red entre sedes (' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ') contra ' + $Url)
    $sede = (Leer 'sede').sedeId
    Anotar ('  sede consultada: ' + $sede)
    if ($Sedes -notcontains $sede) { throw ('La sede consultada (' + $sede + ') no esta en -Sedes (' + ($Sedes -join ',') + ').') }
    $remotas = @($Sedes | Where-Object { $_ -ne $sede })

    # 1. La replica de catalogo de todas las sedes llego por mensajeria.
    $limite = (Get-Date).AddSeconds($EsperaSegundos)
    $antes = Ofertas
    while ((Get-Date) -lt $limite -and (@($Sedes | Where-Object { -not $antes.ContainsKey($_) }).Count -gt 0)) {
        Start-Sleep -Milliseconds 700
        try { $antes = Ofertas } catch { }
    }
    Anotar ('ANTES   ofertas de ' + $Producto + ' vistas desde ' + $sede + ': ' + (Resumen $antes))
    foreach ($s in $Sedes) { Comprobar ('el catalogo de ' + $sede + ' tiene la oferta de ' + $s) $antes.ContainsKey($s) $true }
    if ($fallos.Count -gt 0) { throw 'Faltan sedes en el catalogo: revise que esten en marcha, que usen el mismo broker y que el broker sea alcanzable.' }

    # 2. Un pedido que la sede propia no puede cubrir sola.
    $propia = [int]$antes[$sede]
    $cantidad = $propia + $Extra
    $totalRemoto = ($remotas | ForEach-Object { $antes[$_] } | Measure-Object -Sum).Sum
    if ($totalRemoto -lt $Extra) { throw ('Las sedes remotas solo tienen ' + $totalRemoto + ' de ' + $Producto + '; use datos limpios (-Limpiar).') }
    $solicitud = [guid]::NewGuid().ToString()
    $json = '{"solicitudId":"' + $solicitud + '","destinoId":"' + $Destino + '","lineas":[{"productoId":"' + $Producto + '","cantidad":' + $cantidad + '}]}'
    Anotar ('PEDIDO  ' + $cantidad + ' de ' + $Producto + ' a ' + $Destino + ' (la sede propia tiene ' + $propia + ')')
    $pedido = Invoke-RestMethod -Method Post -Uri ($Url + '/api/v1/pedidos') -Body $json -ContentType 'application/json; charset=utf-8' -TimeoutSec 60
    Comprobar 'estado del pedido' $pedido.estado 'PENDIENTE_DESPACHO'
    $asignaciones = @($pedido.asignaciones)
    Anotar ('  asignaciones: ' + (($asignaciones | ForEach-Object { $_.sedeId + ' x' + $_.cantidad }) -join ', '))
    $tomadoPropio = ($asignaciones | Where-Object { $_.sedeId -eq $sede } | Measure-Object -Property cantidad -Sum).Sum
    Comprobar ('la sede propia (' + $sede + ') aporta todo lo que tiene') ([int]$tomadoPropio) $propia
    Comprobar 'las asignaciones suman lo pedido' (($asignaciones | Measure-Object -Property cantidad -Sum).Sum) $cantidad
    $deRemotas = @($asignaciones | Where-Object { $_.sedeId -ne $sede })
    Comprobar 'hay al menos una sede remota que abastece' ($deRemotas.Count -ge 1) $true

    # 3. El catalogo de esta sede refleja el descuento en cada remota (llega por mensajeria).
    $esperado = @{}
    foreach ($s in $Sedes) { $esperado[$s] = [int]$antes[$s] - [int](($asignaciones | Where-Object { $_.sedeId -eq $s } | Measure-Object -Property cantidad -Sum).Sum) }
    $limite = (Get-Date).AddSeconds($EsperaSegundos)
    $inicio = Get-Date
    $despues = Ofertas
    while ((Get-Date) -lt $limite) {
        $falta = @($remotas | Where-Object { $despues[$_] -ne $esperado[$_] })
        if ($falta.Count -eq 0) { break }
        Start-Sleep -Milliseconds 500
        try { $despues = Ofertas } catch { }
    }
    $segundos = [math]::Round(((Get-Date) - $inicio).TotalSeconds, 2)
    Anotar ('DESPUES ofertas de ' + $Producto + ' vistas desde ' + $sede + ': ' + (Resumen $despues) + '  (' + $segundos + ' s)')
    foreach ($s in $remotas) { Comprobar ('catalogo: disponible de ' + $Producto + ' en ' + $s) $despues[$s] $esperado[$s] }
}
catch {
    Anotar ('No se pudo completar la prueba: ' + $_.Exception.Message) 'Red'
    $fallos.Add('prueba interrumpida')
}

if ($fallos.Count -eq 0) { Anotar 'Resultado: las sedes se sincronizan y se abastecen entre si por RabbitMQ.' 'Green' }
else { Anotar ('Resultado: fallaron ' + $fallos.Count + ' comprobacion(es).') 'Red' }
New-Item -ItemType Directory -Force -Path (Split-Path $archivoEvidencia) | Out-Null
Set-Content -Path $archivoEvidencia -Value $evidencia -Encoding UTF8
Write-Host ('Evidencia en ' + [System.IO.Path]::GetFullPath($archivoEvidencia))
if ($fallos.Count -gt 0) { exit 1 }
