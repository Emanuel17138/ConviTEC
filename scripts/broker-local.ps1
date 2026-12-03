<#
.SYNOPSIS
  Levanta o detiene un RabbitMQ local y portatil (sin instalar nada en Windows) para las pruebas y demos con mensajeria.

.DESCRIPTION
  Descarga una sola vez Erlang/OTP y RabbitMQ Server (zip oficiales de GitHub) en %LOCALAPPDATA%\ConviTEC\broker
  y los ejecuta desde ahi. El broker solo escucha en 127.0.0.1:5672 (usuario guest/guest, que RabbitMQ limita a
  loopback; con -Red escucha en toda la red). Sus datos viven en esa misma carpeta, aparte de los de la aplicacion.
  Si ya hay algo escuchando en el puerto 5672 (por ejemplo un RabbitMQ instalado por usted), no arranca otro:
  lo reutiliza, y -Detener no lo toca.

.PARAMETER Accion
  Iniciar (por omision), Detener o Estado.

.PARAMETER Red
  Escucha en todas las interfaces (0.0.0.0:5672) para que las sedes de OTRO equipo se conecten. guest/guest solo
  funciona desde la propia maquina, asi que se crea el usuario -Usuario con la clave -Clave (obligatoria con -Red).
  Si la sesion es de administrador tambien abre el puerto 5672 en el firewall de Windows (perfiles Privado y Dominio);
  si no, imprime el comando que hay que ejecutar como administrador.

.EXAMPLE
  ./scripts/broker-local.ps1            # inicia (y descarga la primera vez)
  ./scripts/broker-local.ps1 Detener    # lo detiene si lo inicio este script
  ./scripts/broker-local.ps1 -Red -Clave MiClave123   # accesible desde otros equipos de la red
#>
param(
    [ValidateSet('Iniciar', 'Detener', 'Estado')]
    [string]$Accion = 'Iniciar',
    [switch]$Red,
    [string]$Usuario = 'convitec',
    [string]$Clave = ''
)
$ErrorActionPreference = 'Stop'
$base = Join-Path $env:LOCALAPPDATA 'ConviTEC\broker'
$erlang = Join-Path $base 'erlang'
$rabbit = Join-Path $base 'rabbitmq\rabbitmq_server-4.4.1'
$registro = Join-Path $base 'broker.pid'
$versionOtp = 'OTP-27.3.4.20'
$versionRabbit = 'v4.4.1'

function Puerto-Abierto([string]$direccion = '127.0.0.1') {
    try {
        $c = [System.Net.Sockets.TcpClient]::new()
        $ok = $c.ConnectAsync($direccion, 5672).Wait(1500)
        $c.Dispose()
        return $ok
    } catch { return $false }
}

# Direcciones IPv4 de este equipo en la red (sin loopback ni autoasignadas 169.254.x.x).
function Direcciones-Red {
    @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
        ForEach-Object { $_.IPAddress })
}

function Entorno-Broker {
    $env:ERLANG_HOME = $erlang
    $env:RABBITMQ_BASE = Join-Path $base 'datos'
    $env:RABBITMQ_NODE_IP_ADDRESS = $(if ($Red) { '0.0.0.0' } else { '127.0.0.1' })
    $env:RABBITMQ_NODENAME = 'convitec@localhost'
    New-Item -ItemType Directory -Force $env:RABBITMQ_BASE | Out-Null
}

# Con -Red: crea (o actualiza) el usuario de red, abre el firewall y muestra la URI que usan las sedes remotas.
function Configurar-Red {
    $ctl = Join-Path $rabbit 'sbin\rabbitmqctl.bat'
    & $ctl add_user $Usuario $Clave *> $null
    if ($LASTEXITCODE -ne 0) {
        & $ctl change_password $Usuario $Clave *> $null
        if ($LASTEXITCODE -ne 0) { throw ('No se pudo crear ni actualizar el usuario ' + $Usuario + ' en RabbitMQ.') }
    }
    & $ctl set_permissions -p / $Usuario '.*' '.*' '.*' *> $null
    if ($LASTEXITCODE -ne 0) { throw ('No se pudieron asignar permisos a ' + $Usuario + '.') }

    $regla = 'ConviTEC RabbitMQ 5672'
    $comando = 'New-NetFirewallRule -DisplayName "' + $regla + '" -Direction Inbound -Protocol TCP -LocalPort 5672 -Action Allow -Profile Private,Domain'
    $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (Get-NetFirewallRule -DisplayName $regla -ErrorAction SilentlyContinue) {
        Write-Host 'Firewall: la regla del puerto 5672 ya existe.'
    } elseif ($admin) {
        New-NetFirewallRule -DisplayName $regla -Direction Inbound -Protocol TCP -LocalPort 5672 -Action Allow -Profile Private, Domain | Out-Null
        Write-Host 'Firewall: puerto 5672 abierto (perfiles Privado y Dominio).'
    } else {
        Write-Host 'Firewall: abra el puerto 5672 ejecutando esto en PowerShell como administrador:' -ForegroundColor Yellow
        Write-Host ('  ' + $comando)
        Write-Host '  (si la red esta marcada como Publica, cambiela a Privada o use -Profile Any)'
    }
    Write-Host ''
    Write-Host 'Desde los otros equipos use una de estas URI (-Rabbit):' -ForegroundColor Green
    foreach ($ip in (Direcciones-Red)) { Write-Host ('  amqp://' + $Usuario + ':' + $Clave + '@' + $ip + ':5672/') }
}

function Instalar {
    if ((Test-Path (Join-Path $erlang 'bin\erl.exe')) -and (Test-Path $rabbit)) { return }
    New-Item -ItemType Directory -Force $base | Out-Null
    $descargas = @(
        @{ url = "https://github.com/erlang/otp/releases/download/$versionOtp/otp_win64_$($versionOtp.Substring(4)).zip"; zip = (Join-Path $base 'otp.zip'); destino = $erlang },
        @{ url = "https://github.com/rabbitmq/rabbitmq-server/releases/download/$versionRabbit/rabbitmq-server-windows-$($versionRabbit.Substring(1)).zip"; zip = (Join-Path $base 'rabbit.zip'); destino = (Join-Path $base 'rabbitmq') }
    )
    foreach ($d in $descargas) {
        if (Test-Path $d.destino) { continue }
        Write-Host ('Descargando ' + $d.url)
        & curl.exe -L -s -f -o $d.zip $d.url
        if ($LASTEXITCODE -ne 0) { throw ('No se pudo descargar ' + $d.url) }
        Expand-Archive $d.zip $d.destino -Force
        Remove-Item $d.zip -Force
    }
}

switch ($Accion) {
    'Estado' {
        if (Puerto-Abierto) { Write-Host 'Hay un broker escuchando en 127.0.0.1:5672.' } else { Write-Host 'No hay broker en 127.0.0.1:5672.'; exit 1 }
    }
    'Detener' {
        if (-not (Test-Path $registro)) { Write-Host 'Este script no inicio ningun broker (no se toca el que haya en 5672).'; return }
        Entorno-Broker
        & cmd.exe /c ('"' + (Join-Path $rabbit 'sbin\rabbitmqctl.bat') + '" stop >nul 2>&1')
        $pidBroker = [int](Get-Content $registro)
        & cmd.exe /c ('taskkill /PID ' + $pidBroker + ' /T /F >nul 2>&1')
        Remove-Item $registro -Force
        Write-Host 'Broker detenido.'
    }
    'Iniciar' {
        if ($Red -and [string]::IsNullOrWhiteSpace($Clave)) { throw 'Con -Red indique la clave del usuario de red: -Clave <clave>.' }
        if (Puerto-Abierto) {
            if (-not $Red) { Write-Host 'Ya hay un broker en 127.0.0.1:5672: se reutiliza.'; return }
            $alcanzable = @(Direcciones-Red | Where-Object { Puerto-Abierto $_ })
            if ($alcanzable.Count -eq 0) {
                throw 'Ya hay un broker en 5672 pero solo escucha en este equipo. Detengalo (./scripts/broker-local.ps1 Detener, o el servicio RabbitMQ si lo instalo usted) y repita con -Red.'
            }
            if (Test-Path $registro) { Entorno-Broker; Configurar-Red }
            else { Write-Host 'Ya hay un broker accesible por red que no inicio este script: se reutiliza. Cree usted el usuario de red.' }
            return
        }
        Instalar
        Entorno-Broker
        $salida = Join-Path $base 'broker.log'
        $p = Start-Process -FilePath (Join-Path $rabbit 'sbin\rabbitmq-server.bat') -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput $salida -RedirectStandardError (Join-Path $base 'broker.err.log')
        $p.Id | Set-Content $registro
        for ($i = 0; $i -lt 90; $i++) {
            if (Puerto-Abierto) {
                if ($Red) { Write-Host 'Broker listo y escuchando en toda la red (puerto 5672).'; Configurar-Red }
                else { Write-Host 'Broker listo en amqp://guest:guest@127.0.0.1:5672/' }
                return
            }
            if ($p.HasExited) { break }
            Start-Sleep -Seconds 2
        }
        Get-Content $salida -Tail 20 -ErrorAction SilentlyContinue | Out-Host
        Get-Content (Join-Path $base 'broker.err.log') -Tail 20 -ErrorAction SilentlyContinue | Out-Host
        throw 'El broker no abrio el puerto 5672.'
    }
}
