<#
.SYNOPSIS
  Arranca las sedes completas que le tocan a ESTE equipo cuando las cuatro sedes se reparten entre varias computadoras.

.DESCRIPTION
  Cada sede ejecuta cuatro servicios (Inventario, Rutas, Pedidos y Web) y se sincroniza con las demas por RabbitMQ.
  Un solo equipo aloja el broker (-Broker); los demas se conectan a el con -Rabbit. Las sedes de un mismo equipo usan
  puertos distintos: la primera 5101/5155/5201/5301, la segunda 5111/5165/5211/5311, y asi de 10 en 10
  (-DesplazamientoInicial mueve toda la serie). Cada sede guarda sus datos en datos-sedes\<Sede>.

  Los codigos son los de rutas.json: SEDE_SJ, SEDE_LIB, SEDE_ALA y SEDE_LIM.

.PARAMETER Sedes
  Sedes de este equipo, separadas por comas.

.PARAMETER Broker
  Este equipo aloja RabbitMQ: lo inicia escuchando en la red, crea el usuario -Usuario (clave -Clave) y abre el firewall.

.PARAMETER Rabbit
  URI del broker de OTRO equipo (amqp://usuario:clave@IP:5672/). Es lo que imprime -Broker en el equipo que lo aloja.

.PARAMETER Todas
  Las sedes de todo el sistema (por omision las cuatro). Cada sede las usa para conocer a las remotas.

.EXAMPLE
  # Equipo A (aloja el broker)
  ./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Broker -Clave MiClave123 -Limpiar
  # Equipo B (la URI la imprime el equipo A)
  ./scripts/sedes-equipo.ps1 -Sedes SEDE_ALA,SEDE_LIM -Rabbit amqp://convitec:MiClave123@192.168.1.10:5672/ -Limpiar
  # Detener (en cada equipo; en el A con -DetenerBroker tambien apaga el broker)
  ./scripts/sedes-equipo.ps1 -Sedes SEDE_SJ,SEDE_LIB -Detener -DetenerBroker
#>
param(
    [string[]]$Sedes = @(),
    [string[]]$Todas = @('SEDE_SJ', 'SEDE_LIB', 'SEDE_ALA', 'SEDE_LIM'),
    [switch]$Broker,
    [string]$Rabbit = '',
    [string]$Usuario = 'convitec',
    [string]$Clave = '',
    [int]$DesplazamientoInicial = 0,
    [switch]$Limpiar,
    [switch]$SinCompilar,
    [switch]$TiempoReal,
    [switch]$Detener,
    [switch]$DetenerBroker
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$iniciar = Join-Path $PSScriptRoot 'iniciar-sede.ps1'
$brokerScript = Join-Path $PSScriptRoot 'broker-local.ps1'

# "-Sedes A,B" llega como un arreglo desde PowerShell, pero como un solo texto con "powershell -File": se acepta ambos.
function Normalizar([string[]]$valores) { @($valores | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }
$Sedes = Normalizar $Sedes
$Todas = Normalizar $Todas
if ($Sedes.Count -eq 0 -and $Detener) { $Sedes = $Todas }
if ($Sedes.Count -eq 0) { throw 'Indique las sedes de este equipo: -Sedes SEDE_SJ,SEDE_LIB' }
foreach ($s in $Sedes) { if ($Todas -notcontains $s) { throw ('La sede ' + $s + ' no esta en -Todas (' + ($Todas -join ',') + ').') } }

if ($Detener) {
    foreach ($s in $Sedes) { Write-Host ('Deteniendo ' + $s); & $iniciar -Sede $s -Detener }
    if ($DetenerBroker) { & $brokerScript Detener }
    return
}

if ($Broker -and $Rabbit) { throw 'Use -Broker (este equipo aloja RabbitMQ) o -Rabbit (el broker esta en otro equipo), no ambos.' }
if (-not $Broker -and -not $Rabbit) { throw 'Indique donde esta RabbitMQ: -Broker en el equipo que lo aloja, o -Rabbit amqp://usuario:clave@IP:5672/ en los demas.' }

if ($Broker) {
    if ([string]::IsNullOrWhiteSpace($Clave)) { throw 'Con -Broker indique la clave del usuario de red: -Clave <clave> (sin caracteres especiales).' }
    & $brokerScript Iniciar -Red -Usuario $Usuario -Clave $Clave
    $Rabbit = 'amqp://' + [Uri]::EscapeDataString($Usuario) + ':' + [Uri]::EscapeDataString($Clave) + '@127.0.0.1:5672/'
}

# El broker tiene que responder antes de arrancar nada: si no, Inventario y Pedidos quedan reintentando sin avisar.
$uri = $null
if (-not [Uri]::TryCreate($Rabbit, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -ne 'amqp') { throw ('-Rabbit no es una URI amqp:// valida: ' + $Rabbit) }
$puertoBroker = if ($uri.Port -gt 0) { $uri.Port } else { 5672 }
$responde = $false
try {
    $c = [System.Net.Sockets.TcpClient]::new()
    $responde = $c.ConnectAsync($uri.Host, $puertoBroker).Wait(4000)
    $c.Dispose()
} catch { $responde = $false }
if (-not $responde) {
    throw ('No hay respuesta de RabbitMQ en ' + $uri.Host + ':' + $puertoBroker + '. Compruebe que el equipo del broker este encendido y en la misma red, ' +
        'que la IP sea la correcta y que el firewall de ese equipo deje pasar el puerto ' + $puertoBroker + ' (scripts\broker-local.ps1 -Red lo abre si se ejecuta como administrador).')
}
Write-Host ('RabbitMQ responde en ' + $uri.Host + ':' + $puertoBroker)

if (-not $SinCompilar) {
    Write-Host 'Compilando los cuatro servicios...'
    foreach ($proyecto in @('Inventario\src\ConviTEC.Inventario.Api', 'Rutas\src\ConviTEC.Rutas.Api', 'Pedidos\src\ConviTEC.Pedidos.Api', 'WebVentas\src\ConviTEC.Web')) {
        $salida = & dotnet build (Join-Path $raiz $proyecto) --nologo -v quiet 2>&1
        if ($LASTEXITCODE -ne 0) { $salida | Out-Host; throw ('No compila ' + $proyecto) }
    }
}

$resumen = @()
$arrancadas = @()
try {
    for ($i = 0; $i -lt $Sedes.Count; $i++) {
        $s = $Sedes[$i]
        $d = $DesplazamientoInicial + 10 * $i
        Write-Host ''
        Write-Host ('=== ' + $s + ' (puertos +' + $d + ') ===') -ForegroundColor Cyan
        & $iniciar -Sede $s -Desplazamiento $d -Rabbit $Rabbit -Sedes ($Todas -join ',') -SinCompilar -Limpiar:$Limpiar -TiempoReal:$TiempoReal
        $arrancadas += $s
        $resumen += [pscustomobject]@{ Sede = $s; Web = ('http://127.0.0.1:' + (5301 + $d)); Datos = (Join-Path $raiz ('datos-sedes\' + $s)) }
    }
}
catch {
    Write-Host ('Fallo el arranque: ' + $_.Exception.Message) -ForegroundColor Red
    foreach ($s in $arrancadas) { & $iniciar -Sede $s -Detener }
    throw
}

Write-Host ''
Write-Host 'Sedes de este equipo en marcha:' -ForegroundColor Green
$resumen | Format-Table -AutoSize | Out-String | Write-Host
Write-Host ('Para detener: ./scripts/sedes-equipo.ps1 -Sedes ' + ($Sedes -join ',') + ' -Detener')
