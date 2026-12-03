<#
.SYNOPSIS
  Levanta o detiene un RabbitMQ local y portatil (sin instalar nada en Windows) para las pruebas y demos con mensajeria.

.DESCRIPTION
  Descarga una sola vez Erlang/OTP y RabbitMQ Server (zip oficiales de GitHub) en %LOCALAPPDATA%\ConviTEC\broker
  y los ejecuta desde ahi. El broker solo escucha en 127.0.0.1:5672 (usuario guest/guest, que RabbitMQ limita a
  loopback). Sus datos viven en esa misma carpeta, aparte de los de la aplicacion.
  Si ya hay algo escuchando en el puerto 5672 (por ejemplo un RabbitMQ instalado por usted), no arranca otro:
  lo reutiliza, y -Detener no lo toca.

.PARAMETER Accion
  Iniciar (por omision), Detener o Estado.

.EXAMPLE
  ./scripts/broker-local.ps1            # inicia (y descarga la primera vez)
  ./scripts/broker-local.ps1 Detener    # lo detiene si lo inicio este script
#>
param(
    [ValidateSet('Iniciar', 'Detener', 'Estado')]
    [string]$Accion = 'Iniciar'
)
$ErrorActionPreference = 'Stop'
$base = Join-Path $env:LOCALAPPDATA 'ConviTEC\broker'
$erlang = Join-Path $base 'erlang'
$rabbit = Join-Path $base 'rabbitmq\rabbitmq_server-4.4.1'
$registro = Join-Path $base 'broker.pid'
$versionOtp = 'OTP-27.3.4.20'
$versionRabbit = 'v4.4.1'

function Puerto-Abierto {
    try {
        $c = [System.Net.Sockets.TcpClient]::new()
        $ok = $c.ConnectAsync('127.0.0.1', 5672).Wait(1500)
        $c.Dispose()
        return $ok
    } catch { return $false }
}

function Entorno-Broker {
    $env:ERLANG_HOME = $erlang
    $env:RABBITMQ_BASE = Join-Path $base 'datos'
    $env:RABBITMQ_NODE_IP_ADDRESS = '127.0.0.1'
    $env:RABBITMQ_NODENAME = 'convitec@localhost'
    New-Item -ItemType Directory -Force $env:RABBITMQ_BASE | Out-Null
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
        if (Puerto-Abierto) { Write-Host 'Ya hay un broker en 127.0.0.1:5672: se reutiliza.'; return }
        Instalar
        Entorno-Broker
        $salida = Join-Path $base 'broker.log'
        $p = Start-Process -FilePath (Join-Path $rabbit 'sbin\rabbitmq-server.bat') -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput $salida -RedirectStandardError (Join-Path $base 'broker.err.log')
        $p.Id | Set-Content $registro
        for ($i = 0; $i -lt 90; $i++) {
            if (Puerto-Abierto) { Write-Host 'Broker listo en amqp://guest:guest@127.0.0.1:5672/'; return }
            if ($p.HasExited) { break }
            Start-Sleep -Seconds 2
        }
        Get-Content $salida -Tail 20 -ErrorAction SilentlyContinue | Out-Host
        Get-Content (Join-Path $base 'broker.err.log') -Tail 20 -ErrorAction SilentlyContinue | Out-Host
        throw 'El broker no abrio el puerto 5672.'
    }
}
