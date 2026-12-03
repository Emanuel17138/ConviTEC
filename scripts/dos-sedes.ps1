<#
.SYNOPSIS
  Demuestra la sincronizacion de inventarios entre dos sedes REALES (San Jose y Liberia) por RabbitMQ.

.DESCRIPTION
  Levanta dos instancias reales de Inventario, cada una con su propio directorio de datos, conectadas al mismo
  RabbitMQ, y comprueba que una reposicion hecha en San Jose por la API normal llega a Liberia solo por mensajes:
    SEDE_SJ  http://127.0.0.1:5111   datos en <Datos>\SEDE_SJ
    SEDE_LIB http://127.0.0.1:5112   datos en <Datos>\SEDE_LIB
  Nada se precarga: los directorios de datos se crean vacios (sin catalogo-replicado.json) en cada Iniciar -Limpiar,
  de modo que lo que Liberia sabe de San Jose solo puede haber llegado por mensajeria.
  Los datos viven en datos-dos-sedes\ (ignorado por Git), aparte de los de la demo de una sede (datos-integracion\).
  Si no hay broker en 127.0.0.1:5672 se inicia el RabbitMQ portatil de scripts\broker-local.ps1.

.PARAMETER Accion
  Iniciar   levanta las dos sedes (compila, siembra datos y espera a que respondan).
  Probar    ejecuta la prueba de sincronizacion contra las dos sedes en marcha (codigo de salida 0 si todo coincide).
  Detener   detiene las dos sedes (y el broker local solo con -DetenerBroker).
  Todo      Iniciar + Probar + Detener, con los datos limpios (lo que se usa para una verificacion rapida).

.EXAMPLE
  ./scripts/dos-sedes.ps1 Iniciar
  ./scripts/dos-sedes.ps1 Probar
  ./scripts/dos-sedes.ps1 Detener
#>
param(
    [ValidateSet('Iniciar', 'Probar', 'Detener', 'Todo')]
    [string]$Accion = 'Todo',
    [string]$Datos = (Join-Path $PSScriptRoot '..\datos-dos-sedes'),
    [string]$Rabbit = 'amqp://guest:guest@127.0.0.1:5672/',
    [int]$Cantidad = 7,
    [int]$EsperaSegundos = 45,
    [switch]$SinCompilar,
    [switch]$DetenerBroker
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$Datos = [System.IO.Path]::GetFullPath($Datos)
$logs = Join-Path $Datos 'logs'
$archivoProcesos = Join-Path $Datos 'procesos.json'
$sj = @{ id = 'SEDE_SJ'; nombre = 'San Jose'; puerto = 5111; cafe = 10 }
$lib = @{ id = 'SEDE_LIB'; nombre = 'Liberia'; puerto = 5112; cafe = 4 }

function Url([hashtable]$sede) { 'http://127.0.0.1:' + $sede.puerto }
function Get-Json([string]$url) { Invoke-RestMethod -Uri $url -TimeoutSec 5 | ForEach-Object { $_ } }

function Detener-Sedes {
    if (Test-Path $archivoProcesos) {
        $registrados = @(Get-Content $archivoProcesos -Raw | ConvertFrom-Json | ForEach-Object { $_ })
        foreach ($p in $registrados) {
            & cmd.exe /c ('taskkill /PID ' + $p.pid + ' /T /F >nul 2>&1')
            Write-Host ('  detenido ' + $p.nombre + ' (pid ' + $p.pid + ')')
        }
        Remove-Item $archivoProcesos -Force
    } else {
        Write-Host 'No hay sedes registradas en este directorio de datos.'
    }
    if ($DetenerBroker) { & (Join-Path $PSScriptRoot 'broker-local.ps1') Detener }
}

function Lanzar-Sede([hashtable]$sede, [hashtable]$otra) {
    $dll = Join-Path $raiz 'Inventario\src\ConviTEC.Inventario.Api\bin\Debug\net10.0\ConviTEC.Inventario.Api.dll'
    $argumentos = @('"' + $dll + '"', '--sede', $sede.id, '--datos', ('"' + (Join-Path $Datos $sede.id) + '"'),
                    '--url', (Url $sede), '--remotas', $otra.id, '--rabbitmq', $Rabbit)
    $p = Start-Process -FilePath 'dotnet' -ArgumentList $argumentos -WorkingDirectory (Split-Path $dll) -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $logs ($sede.id + '.log')) -RedirectStandardError (Join-Path $logs ($sede.id + '.err.log'))
    $registrados = @()
    if (Test-Path $archivoProcesos) { $registrados = @(Get-Content $archivoProcesos -Raw | ConvertFrom-Json | ForEach-Object { $_ } | Where-Object { $_.nombre -ne $sede.id }) }
    $registrados += @{ nombre = $sede.id; pid = $p.Id }
    ($registrados | ConvertTo-Json -Compress) | Set-Content $archivoProcesos -Encoding UTF8
    return $p.Id
}

function Esperar-Sede([hashtable]$sede) {
    for ($i = 0; $i -lt 60; $i++) {
        try { Invoke-RestMethod -Uri ((Url $sede) + '/api/v1/inventario') -TimeoutSec 2 | Out-Null; return $true } catch { Start-Sleep -Milliseconds 500 }
    }
    return $false
}

function Detener-Proceso([string]$nombre) {
    if (-not (Test-Path $archivoProcesos)) { return }
    $registrados = @(Get-Content $archivoProcesos -Raw | ConvertFrom-Json | ForEach-Object { $_ })
    foreach ($p in $registrados) {
        if ($p.nombre -eq $nombre) { & cmd.exe /c ('taskkill /PID ' + $p.pid + ' /T /F >nul 2>&1') }
    }
}

function Iniciar-Sedes {
    Detener-Sedes
    if (Test-Path $Datos) { Remove-Item $Datos -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $logs | Out-Null

    # Broker: se reutiliza el que haya en 5672 o se inicia el portatil.
    & (Join-Path $PSScriptRoot 'broker-local.ps1') Iniciar

    $plantillas = Join-Path $PSScriptRoot 'datos-demo'
    foreach ($sede in @($sj, $lib)) {
        $dir = Join-Path $Datos $sede.id
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        Copy-Item (Join-Path $plantillas 'maestro-productos.json') $dir
        $existencias = '{"sedeId":"' + $sede.id + '","existencias":[{"productoId":"ARR","existencia":12},{"productoId":"CAF","existencia":' + $sede.cafe + '},{"productoId":"PAN","existencia":20}]}'
        [System.IO.File]::WriteAllText((Join-Path $dir 'existencias-iniciales.json'), $existencias, (New-Object System.Text.UTF8Encoding($false)))
    }

    if (-not $SinCompilar) {
        Write-Host 'Compilando Inventario...'
        $salida = & dotnet build (Join-Path $raiz 'Inventario\src\ConviTEC.Inventario.Api') --nologo -v quiet 2>&1
        if ($LASTEXITCODE -ne 0) { $salida | Out-Host; throw 'No compila Inventario.Api' }
    }

    $lanzados = @()
    try {
        foreach ($par in @(@($sj, $lib), @($lib, $sj))) {
            [void](Lanzar-Sede $par[0] $par[1])
        }
        foreach ($sede in @($sj, $lib)) {
            if (-not (Esperar-Sede $sede)) {
                Get-Content (Join-Path $logs ($sede.id + '.err.log')) -Tail 10 -ErrorAction SilentlyContinue | Out-Host
                throw ('No arranco ' + $sede.id)
            }
            Write-Host ('  lista ' + $sede.nombre + ' (' + $sede.id + ') en ' + (Url $sede))
        }
    } catch {
        Detener-Sedes
        throw
    }
    Write-Host ('Datos aislados en ' + $Datos + '. Registros en ' + $logs)
}

function Oferta-De([string]$urlConsulta, [string]$sedeOferta, [string]$producto) {
    $catalogo = @(Get-Json ($urlConsulta + '/api/v1/catalogo'))
    foreach ($p in $catalogo) {
        if ($p.producto.productoId -ne $producto) { continue }
        foreach ($o in @($p.ofertas)) { if ($o.sedeId -eq $sedeOferta) { return $o } }
    }
    return $null
}

function Probar-Sincronizacion {
    $fallos = New-Object System.Collections.ArrayList
    $evidencia = New-Object System.Collections.ArrayList
    function Anotar([string]$linea) { Write-Host $linea; [void]$evidencia.Add($linea) }
    function Comprobar([string]$nombre, $obtenido, $esperado) {
        if ("$obtenido" -eq "$esperado") { Anotar ('  OK    ' + $nombre + ' = ' + $obtenido) }
        else { Anotar ('  FALLA ' + $nombre + ': esperado ' + $esperado + ' y se obtuvo ' + $obtenido); [void]$fallos.Add($nombre) }
    }

    Anotar ('Prueba de sincronizacion entre ' + $sj.id + ' y ' + $lib.id + ' por RabbitMQ (' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ')')

    # 1. La replica de Liberia no pudo venir de un archivo precargado: se espera a que la primera instantanea llegue por mensajes.
    $archivoReplica = Join-Path (Join-Path $Datos $lib.id) 'catalogo-replicado.json'
    Anotar ('Directorio de datos de Liberia: ' + (Join-Path $Datos $lib.id))
    $limite = (Get-Date).AddSeconds($EsperaSegundos)
    $antes = $null
    while ((Get-Date) -lt $limite -and $antes -eq $null) {
        try { $antes = Oferta-De (Url $lib) $sj.id 'CAF' } catch { $antes = $null }
        if ($antes -eq $null) { Start-Sleep -Milliseconds 500 }
    }
    if ($antes -eq $null) { Anotar ('  FALLA Liberia no recibio la oferta de CAF de ' + $sj.id + ' en ' + $EsperaSegundos + ' s'); [void]$fallos.Add('sin instantanea'); return 1 }
    Anotar ('  Liberia ya conoce a San Jose por mensajeria (primera instantanea recibida): CAF disponible=' + $antes.disponible + ' revision=' + $antes.revision)

    # 2. Valores antes.
    $sjAntes = @(Get-Json ((Url $sj) + '/api/v1/inventario')) | Where-Object { $_.producto.productoId -eq 'CAF' }
    Anotar ('ANTES   San Jose (su propia API):      CAF existencia=' + $sjAntes.existencia + ' disponible=' + $sjAntes.disponible)
    Anotar ('ANTES   Liberia (copia de San Jose):   CAF disponible=' + $antes.disponible + ' revision=' + $antes.revision)
    Comprobar 'Liberia ve el mismo disponible que tiene San Jose' $antes.disponible $sjAntes.disponible

    # 3. Reposicion por la API normal de San Jose.
    $operacion = [guid]::NewGuid().ToString()
    $cuerpo = '{"operacionId":"' + $operacion + '","cantidad":' + $Cantidad + '}'
    $repuesto = Invoke-RestMethod -Method Post -Uri ((Url $sj) + '/api/v1/inventario/CAF/reposiciones') -Body $cuerpo -ContentType 'application/json'
    Anotar ('REPOSICION POST ' + (Url $sj) + '/api/v1/inventario/CAF/reposiciones  cantidad=' + $Cantidad + '  -> existencia=' + $repuesto.existencia + ' disponible=' + $repuesto.disponible)
    $esperado = [int]$sjAntes.disponible + $Cantidad
    Comprobar 'San Jose aplico la reposicion' $repuesto.disponible $esperado

    # 4. Consultar desde Liberia hasta recibir la nueva disponibilidad.
    $limite = (Get-Date).AddSeconds($EsperaSegundos)
    $inicio = Get-Date
    $despues = $antes
    $consultas = 0
    while ((Get-Date) -lt $limite) {
        $consultas++
        $despues = Oferta-De (Url $lib) $sj.id 'CAF'
        if ($despues -ne $null -and [int]$despues.disponible -eq $esperado) { break }
        Start-Sleep -Milliseconds 300
    }
    $segundos = [math]::Round(((Get-Date) - $inicio).TotalSeconds, 2)
    Anotar ('DESPUES Liberia (copia de San Jose):   CAF disponible=' + $despues.disponible + ' revision=' + $despues.revision + '  (tras ' + $consultas + ' consulta(s), ' + $segundos + ' s)')
    Comprobar 'Liberia recibio por mensajeria la nueva disponibilidad de San Jose' $despues.disponible $esperado
    Comprobar 'la revision de la oferta subio' ([int]$despues.revision -gt [int]$antes.revision) $true

    # 5. Sentido contrario: una reposicion en Liberia llega a San Jose.
    $libAntes = @(Get-Json ((Url $lib) + '/api/v1/inventario')) | Where-Object { $_.producto.productoId -eq 'CAF' }
    $ofertaLibEnSj = Oferta-De (Url $sj) $lib.id 'CAF'
    $cuerpo2 = '{"operacionId":"' + [guid]::NewGuid().ToString() + '","cantidad":3}'
    $repuestoLib = Invoke-RestMethod -Method Post -Uri ((Url $lib) + '/api/v1/inventario/CAF/reposiciones') -Body $cuerpo2 -ContentType 'application/json'
    $esperadoLib = [int]$libAntes.disponible + 3
    $limite = (Get-Date).AddSeconds($EsperaSegundos)
    $enSj = $ofertaLibEnSj
    while ((Get-Date) -lt $limite) {
        $enSj = Oferta-De (Url $sj) $lib.id 'CAF'
        if ($enSj -ne $null -and [int]$enSj.disponible -eq $esperadoLib) { break }
        Start-Sleep -Milliseconds 300
    }
    Anotar ('SENTIDO INVERSO  Liberia repone 3 (disponible ' + $libAntes.disponible + ' -> ' + $repuestoLib.disponible + '); San Jose ve: antes=' + $(if ($ofertaLibEnSj) { $ofertaLibEnSj.disponible } else { 'sin dato' }) + ' despues=' + $enSj.disponible)
    Comprobar 'San Jose recibio la nueva disponibilidad de Liberia' $enSj.disponible $esperadoLib

    # 7. Control: Liberia APAGADA. San Jose repone; el mensaje espera en la cola durable inventario.SEDE_LIB y Liberia
    #    se pone al dia al volver, sin que nadie le copie ningun archivo.
    Detener-Proceso $lib.id
    Start-Sleep -Seconds 2
    $apagada = $false
    try { Invoke-RestMethod -Uri ((Url $lib) + '/api/v1/inventario') -TimeoutSec 2 | Out-Null } catch { $apagada = $true }
    Comprobar 'Liberia esta apagada durante la reposicion' $apagada $true
    $cuerpo3 = '{"operacionId":"' + [guid]::NewGuid().ToString() + '","cantidad":2}'
    $repuesto3 = Invoke-RestMethod -Method Post -Uri ((Url $sj) + '/api/v1/inventario/CAF/reposiciones') -Body $cuerpo3 -ContentType 'application/json'
    $esperado3 = [int]$repuesto3.disponible
    Anotar ('CONTROL  San Jose repone 2 con Liberia apagada -> disponible=' + $esperado3 + ' (Liberia seguia viendo ' + $esperado + ')')
    [void](Lanzar-Sede $lib $sj)
    if (-not (Esperar-Sede $lib)) { [void]$fallos.Add('Liberia no volvio'); Anotar '  FALLA Liberia no volvio a arrancar' }
    $limite = (Get-Date).AddSeconds($EsperaSegundos)
    $alVolver = $null
    while ((Get-Date) -lt $limite) {
        try { $alVolver = Oferta-De (Url $lib) $sj.id 'CAF' } catch { $alVolver = $null }
        if ($alVolver -ne $null -and [int]$alVolver.disponible -eq $esperado3) { break }
        Start-Sleep -Milliseconds 300
    }
    Anotar ('CONTROL  Liberia al volver ve CAF de San Jose: disponible=' + $alVolver.disponible)
    Comprobar 'Liberia recibio de la cola lo que San Jose publico mientras estaba apagada' $alVolver.disponible $esperado3

    # 6. La copia de Liberia quedo persistida por el propio proceso (no precargada por el script).
    Comprobar 'Liberia persistio su copia replicada' (Test-Path $archivoReplica) $true

    if ($fallos.Count -eq 0) { Anotar 'Resultado: la sincronizacion por RabbitMQ funciona entre las dos sedes.' }
    else { Anotar ('Resultado: fallaron ' + $fallos.Count + ' comprobacion(es).') }
    Set-Content -Path (Join-Path $Datos 'evidencia.txt') -Value $evidencia -Encoding UTF8
    return $fallos.Count
}

switch ($Accion) {
    'Iniciar' { Iniciar-Sedes }
    'Detener' { Detener-Sedes }
    'Probar' {
        if (-not (Test-Path $archivoProcesos)) { throw 'No hay sedes en marcha. Ejecute primero: ./scripts/dos-sedes.ps1 Iniciar' }
        $fallos = Probar-Sincronizacion
        if ($fallos -gt 0) { exit 1 }
    }
    'Todo' {
        $codigo = 0
        try {
            Iniciar-Sedes
            $fallos = Probar-Sincronizacion
            if ($fallos -gt 0) { $codigo = 1 }
        } catch {
            Write-Host ('No se pudo completar la prueba: ' + $_.Exception.Message) -ForegroundColor Red
            $codigo = 2
        } finally {
            Detener-Sedes
        }
        exit $codigo
    }
}
