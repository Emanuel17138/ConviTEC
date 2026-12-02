<#
.SYNOPSIS
  Arranca los cuatro servicios de una sede (Inventario, Rutas, Pedidos y Web) ya conectados entre si.

.DESCRIPTION
  Compila, prepara datos de demostracion y deja en marcha:
    Inventario  http://127.0.0.1:5101   (sin RabbitMQ: los comandos de stock viajan por HTTP)
    Rutas       http://127.0.0.1:5155
    Pedidos     http://127.0.0.1:5201
    Web         http://127.0.0.1:5301   <- la que se abre en el navegador
  Los cuatro usan el mismo codigo de sede (por omision SEDE_SJ, el que fija rutas.json en Rutas).
  Los procesos quedan ocultos; sus registros estan en <Datos>\logs. Para detenerlos: -Detener.

.PARAMETER Limpiar
  Borra los datos de demostracion (pedidos, ventas, inventario y recorridos) antes de arrancar.

.PARAMETER TiempoReal
  Rutas espera los minutos simulados de cada parada antes de aceptar la entrega. Por omision, el modo
  demostracion no espera: la hora y los minutos registrados no cambian.

.EXAMPLE
  ./scripts/iniciar-sede.ps1 -Limpiar
  # Abra http://127.0.0.1:5301
  ./scripts/iniciar-sede.ps1 -Detener
#>
param(
    [string]$Sede = 'SEDE_SJ',
    [string]$Datos = (Join-Path $PSScriptRoot '..\datos-integracion'),
    [string]$Clave = 'clave-local-convitec',
    [switch]$Limpiar,
    [switch]$SinCompilar,
    [switch]$TiempoReal,
    [switch]$Detener
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$Datos = [System.IO.Path]::GetFullPath($Datos)
$logs = Join-Path $Datos 'logs'
$archivoProcesos = Join-Path $Datos 'procesos.json'
$recorridos = Join-Path $raiz 'Rutas\src\ConviTEC.Rutas.Api\Datos\recorridos.json'

function Detener-Servicios {
    if (-not (Test-Path $archivoProcesos)) { Write-Host 'No hay servicios registrados en este directorio de datos.'; return }
    $registrados = @(Get-Content $archivoProcesos -Raw | ConvertFrom-Json | ForEach-Object { $_ })
    foreach ($p in $registrados) {
        # cmd evita que un proceso que ya termino se convierta en error de PowerShell.
        & cmd.exe /c ('taskkill /PID ' + $p.pid + ' /T /F >nul 2>&1')
        Write-Host ('  detenido ' + $p.nombre + ' (pid ' + $p.pid + ')')
    }
    Remove-Item $archivoProcesos -Force
}

if ($Detener) { Detener-Servicios; return }

function Q([string]$texto) { '"' + $texto + '"' }

# Si ya hay servicios de una corrida anterior, se detienen primero (liberan los bloqueos de datos).
Detener-Servicios
if ($Limpiar) {
    if (Test-Path $Datos) { Remove-Item $Datos -Recurse -Force }
    if (Test-Path $recorridos) { Remove-Item $recorridos -Force }
}
New-Item -ItemType Directory -Force -Path $logs | Out-Null

# Datos de Inventario: se siembran una sola vez, con el codigo de sede elegido.
$inventario = Join-Path $Datos 'inventario'
New-Item -ItemType Directory -Force -Path $inventario | Out-Null
if (-not (Test-Path (Join-Path $inventario 'maestro-productos.json'))) {
    $plantillas = Join-Path $PSScriptRoot 'datos-demo'
    Copy-Item (Join-Path $plantillas 'maestro-productos.json') $inventario
    $existencias = (Get-Content (Join-Path $plantillas 'existencias-iniciales.json') -Raw -Encoding UTF8).Replace('__SEDE__', $Sede)
    [System.IO.File]::WriteAllText((Join-Path $inventario 'existencias-iniciales.json'), $existencias, (New-Object System.Text.UTF8Encoding($false)))
}

if (-not $SinCompilar) {
    Write-Host 'Compilando los cuatro servicios...'
    foreach ($proyecto in @('Inventario\src\ConviTEC.Inventario.Api', 'Rutas\src\ConviTEC.Rutas.Api', 'Pedidos\src\ConviTEC.Pedidos.Api', 'WebVentas\src\ConviTEC.Web')) {
        $salida = & dotnet build (Join-Path $raiz $proyecto) --nologo -v quiet 2>&1
        if ($LASTEXITCODE -ne 0) { $salida | Out-Host; throw ('No compila ' + $proyecto) }
    }
}

# Configuracion compartida: la heredan los procesos que se lanzan abajo y se restaura al terminar.
$anteriores = @{}
$entorno = @{
    'CONVITEC_CLAVE_INTERNA'   = $Clave
    'CONVITEC_CLAVE_ENTREGAS'  = $Clave
    'Pedidos__Url'             = 'http://127.0.0.1:5201'
    'Rutas__ModoDemostracion'  = $(if ($TiempoReal) { 'false' } else { 'true' })
    'Modulos__Inventario'      = 'http://127.0.0.1:5101'
    'Modulos__Rutas'           = 'http://127.0.0.1:5155'
    'Modulos__Pedidos'         = 'http://127.0.0.1:5201'
    'ASPNETCORE_URLS'          = $null
}
foreach ($k in $entorno.Keys) {
    $anteriores[$k] = [Environment]::GetEnvironmentVariable($k)
    [Environment]::SetEnvironmentVariable($k, $entorno[$k])
}

# Cada servicio se lanza con el host de dotnet sobre su .dll (el modo normal de ejecutar una aplicacion .NET),
# con su carpeta de proyecto como directorio de trabajo: Rutas y la web buscan sus archivos desde ahi.
function Servicio([string]$nombre, [string]$proyecto, [string]$dll, [int]$puerto, [string]$salud, [string[]]$argumentos, [string]$urls = '') {
    $carpeta = Join-Path $raiz $proyecto
    @{ nombre = $nombre; puerto = $puerto; salud = $salud; urls = $urls; carpeta = $carpeta
       args = @((Q (Join-Path $carpeta ('bin\Debug\net10.0\' + $dll + '.dll')))) + $argumentos }
}
$servicios = @(
    (Servicio 'inventario' 'Inventario\src\ConviTEC.Inventario.Api' 'ConviTEC.Inventario.Api' 5101 '/api/v1/inventario' @(
        '--sede', $Sede, '--datos', (Q $inventario), '--url', 'http://127.0.0.1:5101', '--rabbitmq', 'ninguno')),
    (Servicio 'rutas' 'Rutas\src\ConviTEC.Rutas.Api' 'ConviTEC.Rutas.Api' 5155 '/api/v1/destinos' @() 'http://127.0.0.1:5155'),
    (Servicio 'pedidos' 'Pedidos\src\ConviTEC.Pedidos.Api' 'ConviTEC.Pedidos.Api' 5201 '/api/v1/pedidos' @(
        '--sede', $Sede, '--datos', (Q $Datos), '--urls', 'http://127.0.0.1:5201',
        '--inventarios', ($Sede + '=http://127.0.0.1:5101'), '--rutas', 'http://127.0.0.1:5155', '--ventas', 'http://127.0.0.1:5301')),
    (Servicio 'web' 'WebVentas\src\ConviTEC.Web' 'ConviTEC.Web' 5301 '/api/v1/sede' @(
        '--sede', $Sede, '--datos', (Q $Datos), '--urls', 'http://127.0.0.1:5301'))
)

$lanzados = @()
try {
    foreach ($s in $servicios) {
        if ($s.urls) { [Environment]::SetEnvironmentVariable('ASPNETCORE_URLS', $s.urls) } else { [Environment]::SetEnvironmentVariable('ASPNETCORE_URLS', $null) }
        $proceso = Start-Process -FilePath 'dotnet' -ArgumentList $s.args -WorkingDirectory $s.carpeta -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $logs ($s.nombre + '.log')) -RedirectStandardError (Join-Path $logs ($s.nombre + '.err.log'))
        $lanzados += @{ nombre = $s.nombre; pid = $proceso.Id }
        ($lanzados | ConvertTo-Json -Compress) | Set-Content $archivoProcesos -Encoding UTF8

        $url = 'http://127.0.0.1:' + $s.puerto + $s.salud
        $listo = $false
        for ($i = 0; $i -lt 60 -and -not $listo; $i++) {
            if ($proceso.HasExited) { break }
            try { Invoke-RestMethod -Uri $url -TimeoutSec 2 | Out-Null; $listo = $true } catch { Start-Sleep -Milliseconds 500 }
        }
        if (-not $listo) {
            Write-Host ('No arranco ' + $s.nombre + '. Ultimas lineas de su registro:') -ForegroundColor Red
            Get-Content (Join-Path $logs ($s.nombre + '.err.log')) -Tail 8 -ErrorAction SilentlyContinue | Out-Host
            Get-Content (Join-Path $logs ($s.nombre + '.log')) -Tail 8 -ErrorAction SilentlyContinue | Out-Host
            throw ('Fallo el arranque de ' + $s.nombre)
        }
        Write-Host ('  listo ' + $s.nombre + ' en el puerto ' + $s.puerto)
    }
}
catch {
    Detener-Servicios
    throw
}
finally {
    foreach ($k in $anteriores.Keys) { [Environment]::SetEnvironmentVariable($k, $anteriores[$k]) }
}

Write-Host ''
Write-Host ('Sede ' + $Sede + ' en marcha. Abra http://127.0.0.1:5301') -ForegroundColor Green
Write-Host ('Registros en ' + $logs + '. Para detener: ./scripts/iniciar-sede.ps1 -Detener')
