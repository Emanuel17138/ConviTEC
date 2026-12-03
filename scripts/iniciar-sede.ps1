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

.PARAMETER Desplazamiento
  Suma este numero a los cuatro puertos (5101, 5155, 5201 y 5301) para poder tener varias sedes en el mismo equipo
  (por ejemplo 0 y 10). Con un valor distinto de 0 los datos van a datos-sedes\<Sede> en lugar de datos-integracion.

.PARAMETER Rabbit
  URI del broker (amqp://usuario:clave@host:5672/). Por omision 'ninguno': la sede trabaja sola y el stock viaja por
  HTTP. Con una URI, Inventario y Pedidos hablan con las demas sedes por RabbitMQ (necesario si estan en otro equipo).

.PARAMETER Sedes
  Codigos de todas las sedes del sistema, separados por comas. Las que no son -Sede se tratan como remotas.

.PARAMETER Limpiar
  Borra los datos de demostracion (pedidos, ventas, inventario y recorridos) antes de arrancar.

.PARAMETER TiempoReal
  Rutas espera los minutos simulados de cada parada antes de aceptar la entrega. Por omision, el modo
  demostracion no espera: la hora y los minutos registrados no cambian.

.EXAMPLE
  ./scripts/iniciar-sede.ps1 -Limpiar
  # Abra http://127.0.0.1:5301
  ./scripts/iniciar-sede.ps1 -Detener

.EXAMPLE
  # Dos sedes en este equipo y las otras dos en otro (ver scripts/sedes-equipo.ps1, que lo hace por usted)
  ./scripts/iniciar-sede.ps1 -Sede SEDE_LIB -Desplazamiento 10 -Rabbit amqp://convitec:clave@192.168.1.10:5672/
#>
param(
    [string]$Sede = 'SEDE_SJ',
    [string]$Datos = '',
    [string]$Clave = 'clave-local-convitec',
    [int]$Desplazamiento = 0,
    [string]$Rabbit = 'ninguno',
    [string]$Sedes = 'SEDE_SJ,SEDE_LIB,SEDE_ALA,SEDE_LIM',
    [switch]$Limpiar,
    [switch]$SinCompilar,
    [switch]$TiempoReal,
    [switch]$Detener
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$conRabbit = -not [string]::Equals($Rabbit, 'ninguno', [System.StringComparison]::OrdinalIgnoreCase)
if (-not $Datos) {
    # Una sede sola y sin broker conserva el directorio de siempre; con varias sedes cada una tiene el suyo.
    $propio = Join-Path $PSScriptRoot ('..\datos-sedes\' + $Sede)
    $Datos = if ($Detener) {
        # Para detener no se repiten -Rabbit ni -Desplazamiento: se usa el directorio que tenga servicios registrados.
        if (Test-Path (Join-Path $propio 'procesos.json')) { $propio } else { Join-Path $PSScriptRoot '..\datos-integracion' }
    } elseif ($Desplazamiento -eq 0 -and -not $conRabbit) { Join-Path $PSScriptRoot '..\datos-integracion' } else { $propio }
}
$Datos = [System.IO.Path]::GetFullPath($Datos)
$logs = Join-Path $Datos 'logs'
$archivoProcesos = Join-Path $Datos 'procesos.json'
# Rutas guarda sus recorridos en el directorio de datos de la sede (Rutas__Recorridos), asi dos sedes no comparten archivo.
$recorridos = Join-Path $Datos 'rutas\recorridos.json'
$listaSedes = @($Sedes.Split(',', [System.StringSplitOptions]::RemoveEmptyEntries) | ForEach-Object { $_.Trim() })
if ($listaSedes -notcontains $Sede) { $listaSedes = @($Sede) + $listaSedes }
$remotas = @($listaSedes | Where-Object { $_ -ne $Sede })
$pInv = 5101 + $Desplazamiento; $pRut = 5155 + $Desplazamiento; $pPed = 5201 + $Desplazamiento; $pWeb = 5301 + $Desplazamiento
$urlInv = 'http://127.0.0.1:' + $pInv; $urlRut = 'http://127.0.0.1:' + $pRut
$urlPed = 'http://127.0.0.1:' + $pPed; $urlWeb = 'http://127.0.0.1:' + $pWeb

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
    'Pedidos__Url'             = $urlPed
    'Rutas__ModoDemostracion'  = $(if ($TiempoReal) { 'false' } else { 'true' })
    'Rutas__Recorridos'        = $recorridos
    'Modulos__Inventario'      = $urlInv
    'Modulos__Rutas'           = $urlRut
    'Modulos__Pedidos'         = $urlPed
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
# Con broker, Inventario conoce a las demas sedes (--remotas) y Pedidos manda el stock por RabbitMQ (--rabbitmq/--sedes).
# Sin broker todo es local: el stock viaja por HTTP y no hay sedes remotas.
$argsInventario = @('--sede', $Sede, '--datos', (Q $inventario), '--url', $urlInv, '--rabbitmq', $Rabbit)
$argsPedidos = @('--sede', $Sede, '--datos', (Q $Datos), '--urls', $urlPed,
    '--inventarios', ($Sede + '=' + $urlInv), '--rutas', $urlRut, '--ventas', $urlWeb)
if ($conRabbit) {
    if ($remotas.Count -gt 0) { $argsInventario += @('--remotas', ($remotas -join ',')) }
    $argsPedidos += @('--rabbitmq', $Rabbit, '--sedes', ($listaSedes -join ','))
}
$servicios = @(
    (Servicio 'inventario' 'Inventario\src\ConviTEC.Inventario.Api' 'ConviTEC.Inventario.Api' $pInv '/api/v1/inventario' $argsInventario),
    (Servicio 'rutas' 'Rutas\src\ConviTEC.Rutas.Api' 'ConviTEC.Rutas.Api' $pRut '/api/v1/destinos' @() $urlRut),
    (Servicio 'pedidos' 'Pedidos\src\ConviTEC.Pedidos.Api' 'ConviTEC.Pedidos.Api' $pPed '/api/v1/pedidos' $argsPedidos),
    (Servicio 'web' 'WebVentas\src\ConviTEC.Web' 'ConviTEC.Web' $pWeb '/api/v1/sede' @(
        '--sede', $Sede, '--datos', (Q $Datos), '--urls', $urlWeb))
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
Write-Host ('Sede ' + $Sede + ' en marcha. Abra ' + $urlWeb) -ForegroundColor Green
$comandoDetener = './scripts/iniciar-sede.ps1 -Detener' + $(if ($Datos -ne [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\datos-integracion'))) { ' -Sede ' + $Sede } else { '' })
Write-Host ('Registros en ' + $logs + '. Para detener: ' + $comandoDetener)
