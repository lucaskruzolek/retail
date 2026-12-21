<#
.SYNOPSIS
    Corre las suites de pruebas que un cambio puede romper y muestra solo un resumen.

.DESCRIPTION
    Implementa la tabla "Verificacion Selectiva Local" de AGENTS.md:
      1. Elige las suites a partir de los archivos cambiados (-Auto, la opcion por defecto) o de -Suites.
      2. Compila la solucion una sola vez, en silencio; si falla, muestra solo los errores.
      3. Corre cada proyecto de pruebas con --no-build, todos en paralelo, con su salida a un .log.
      4. Resume los .trx con resumir-pruebas.ps1: pocas lineas si todo pasa y, por fallo, nombre, mensaje y linea.

    Todo el detalle queda en artifacts/test-results/<fecha-hora>/ (un .log y un .trx por proyecto).

.PARAMETER Suites
    Dominio, Aplicacion, App (sin las capturas), Snapshots, Integracion (sin Backups ni Rendimiento), Backups,
    Rendimiento o Todo. Si se omite, se eligen por el diff (-Auto).

.PARAMETER Base
    Referencia contra la que se calcula el diff en modo automatico. Se suman los cambios sin commitear y los archivos
    nuevos sin seguimiento.

.PARAMETER Configuracion
    Debug (por defecto, la del ciclo de desarrollo) o Release.

.PARAMETER SinCompilar
    Usa los binarios ya compilados (por ejemplo, para repetir una corrida sin cambios).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/probar.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/probar.ps1 -Suites Dominio,Aplicacion
#>
param(
    # Sin ValidateSet: con "powershell -File" la lista llega como un solo texto ("Dominio,Aplicacion") y se separa abajo.
    [string[]]$Suites,

    [string]$Base = 'origin/main',

    [ValidateSet('Debug', 'Release')]
    [string]$Configuracion = 'Debug',

    [switch]$SinCompilar
)

$ErrorActionPreference = "Stop"

$raiz = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $raiz

# ---------------------------------------------------------------- 1. Eleccion de suites
function Get-ArchivosCambiados {
    $archivos = @()
    git rev-parse --verify --quiet $Base *> $null
    if ($LASTEXITCODE -eq 0) {
        $archivos += @(git diff --name-only "$Base...HEAD")
    }
    else {
        Write-Host "Aviso: no existe '$Base'; solo se consideran los cambios sin commitear." -ForegroundColor Yellow
    }
    $archivos += @(git diff --name-only HEAD)
    $archivos += @(git ls-files --others --exclude-standard)
    return @($archivos | Where-Object { $_ } | Sort-Object -Unique)
}

# Misma tabla que AGENTS.md (seccion "Previo a un PR"). Las capturas (Category=Snapshot) solo corren si cambio XAML,
# un estilo o las propias pruebas de captura: son 2/3 del tiempo de la suite de la App y solo aportan ante cambios visuales.
function Get-SuitesPorDiff([string[]]$archivos) {
    $elegidas = New-Object System.Collections.Generic.HashSet[string]
    foreach ($a in $archivos) {
        $codigo = $a -match '\.(cs|xaml|csproj)$' -or $a -match '(^|/)(Directory\.Build\.props|\.editorconfig)$'
        if (-not $codigo -and $a -notmatch '^scripts/registrar-tarea-backup\.ps1$') {
            continue
        }

        if ($codigo) {
            [void]$elegidas.Add('Dominio')
            [void]$elegidas.Add('Aplicacion')
        }
        if ($a -match '(^|/)(Directory\.Build\.props|\.editorconfig)$') {
            [void]$elegidas.Add('App')
            [void]$elegidas.Add('Integracion')
        }
        if ($a -match '^(src/Retail\.App|tests/Retail\.App\.UnitTests)/') {
            [void]$elegidas.Add('App')
        }
        if ($a -match '\.xaml$' -or $a -match '^src/Retail\.App/Styles/' -or $a -match '^tests/Retail\.App\.UnitTests/Snapshots/') {
            [void]$elegidas.Add('Snapshots')
        }
        if ($a -match '^src/Retail\.(Domain|Application|Infrastructure)/' -or $a -match '^tests/Retail\.Infrastructure\.IntegrationTests/(?!Backups/)') {
            [void]$elegidas.Add('Integracion')
        }
        if ($a -match '(^|/)(Backups|Persistence/Migrations)/' -or $a -match '^scripts/registrar-tarea-backup\.ps1$') {
            [void]$elegidas.Add('Backups')
        }
        if ($a -match '(^|/)(Importacion[^/]*|ExcelCatalogParser[^/]*)$') {
            [void]$elegidas.Add('Rendimiento')
        }
    }
    return @($elegidas)
}

$suitesValidas = @('Dominio', 'Aplicacion', 'App', 'Snapshots', 'Integracion', 'Backups', 'Rendimiento', 'Todo')
if ($Suites) {
    $elegidas = @($Suites | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $invalidas = @($elegidas | Where-Object { $suitesValidas -notcontains $_ })
    if ($invalidas.Count -gt 0) {
        Write-Host ("Suite desconocida: {0}. Validas: {1}." -f ($invalidas -join ', '), ($suitesValidas -join ', ')) -ForegroundColor Red
        exit 2
    }
    if ($elegidas -contains 'Todo') {
        $elegidas = @('Dominio', 'Aplicacion', 'App', 'Snapshots', 'Integracion', 'Backups', 'Rendimiento')
    }
}
else {
    $cambiados = Get-ArchivosCambiados
    $elegidas = Get-SuitesPorDiff $cambiados
    if ($elegidas.Count -eq 0) {
        Write-Host ("Sin cambios de codigo frente a {0} ({1} archivos revisados): no hay suites que correr." -f $Base, $cambiados.Count)
        exit 0
    }
    Write-Host ("Suites elegidas por el diff ({0} archivos): {1}" -f $cambiados.Count, ($elegidas -join ', '))
}

# ---------------------------------------------------------------- 2. Proyectos y filtros
function Join-Filtros([string[]]$filtros) {
    if ($filtros.Count -eq 1) {
        return $filtros[0]
    }
    return ($filtros | ForEach-Object { "($_)" }) -join '|'
}

$corridas = @()
if ($elegidas -contains 'Dominio') {
    $corridas += [pscustomobject]@{ Nombre = 'Dominio'; Proyecto = 'tests/Retail.Domain.UnitTests'; Filtro = $null }
}
if ($elegidas -contains 'Aplicacion') {
    $corridas += [pscustomobject]@{ Nombre = 'Aplicacion'; Proyecto = 'tests/Retail.Application.UnitTests'; Filtro = $null }
}

$filtrosApp = @()
if ($elegidas -contains 'App') { $filtrosApp += 'Category!=Snapshot' }
if ($elegidas -contains 'Snapshots') { $filtrosApp += 'Category=Snapshot' }
if ($filtrosApp.Count -gt 0) {
    $filtro = if ($filtrosApp.Count -eq 2) { $null } else { $filtrosApp[0] }
    $corridas += [pscustomobject]@{ Nombre = 'App'; Proyecto = 'tests/Retail.App.UnitTests'; Filtro = $filtro }
}

$filtrosInfra = @()
if ($elegidas -contains 'Integracion') { $filtrosInfra += 'FullyQualifiedName!~IntegrationTests.Backups&Category!=Rendimiento' }
if ($elegidas -contains 'Backups') { $filtrosInfra += 'FullyQualifiedName~IntegrationTests.Backups' }
if ($elegidas -contains 'Rendimiento') { $filtrosInfra += 'Category=Rendimiento' }
if ($filtrosInfra.Count -gt 0) {
    $filtro = if ($filtrosInfra.Count -eq 3) { $null } else { Join-Filtros $filtrosInfra }
    $corridas += [pscustomobject]@{ Nombre = 'Integracion'; Proyecto = 'tests/Retail.Infrastructure.IntegrationTests'; Filtro = $filtro }
}

$resultados = Join-Path $raiz ("artifacts/test-results/{0}" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $resultados | Out-Null

# ---------------------------------------------------------------- 3. Compilacion unica
if (-not $SinCompilar) {
    $logCompilacion = Join-Path $resultados 'compilacion.log'
    $inicio = Get-Date
    & dotnet build Retail.sln --configuration $Configuracion --nologo -v q "-clp:ErrorsOnly" *> $logCompilacion
    if ($LASTEXITCODE -ne 0) {
        Write-Host "La compilacion fallo. Errores (sin repetir):" -ForegroundColor Red
        Get-Content $logCompilacion |
            Where-Object { $_ -match ': (error|warning) ' } |
            ForEach-Object { ($_ -replace '\s*\[[^\]]+\.csproj\]\s*$', '').Replace($raiz + '\', '') } |
            Sort-Object -Unique |
            Select-Object -First 25 |
            ForEach-Object { Write-Host "  $_" }
        Write-Host ("Salida completa: {0}" -f $logCompilacion.Replace($raiz + '\', ''))
        exit 1
    }
    Write-Host ("Compilacion {0}: OK ({1:N0} s)" -f $Configuracion, ((Get-Date) - $inicio).TotalSeconds)
}

# ---------------------------------------------------------------- 4. Pruebas en paralelo
# Cada proyecto corre en su propio proceso de pruebas, asi que pueden correr a la vez: la suite de la App (serial por
# WPF) no espera a la de integracion (atada a SQL Server) ni al reves.
$inicio = Get-Date
$trabajos = foreach ($corrida in $corridas) {
    $carpeta = Join-Path $resultados $corrida.Nombre
    $argumentos = @('test', $corrida.Proyecto, '--configuration', $Configuracion, '--no-build', '--nologo',
        '--logger', "trx;LogFileName=$($corrida.Nombre).trx", '--results-directory', $carpeta)
    if ($corrida.Filtro) {
        $argumentos += @('--filter', $corrida.Filtro)
    }

    Start-Job -Name $corrida.Nombre -ArgumentList $raiz, $argumentos, (Join-Path $resultados "$($corrida.Nombre).log") -ScriptBlock {
        param($raiz, $argumentos, $log)
        Set-Location $raiz
        & dotnet @argumentos *> $log
        return $LASTEXITCODE
    }
}

Write-Host ("Corriendo {0} en paralelo..." -f (($corridas | ForEach-Object { if ($_.Filtro) { "$($_.Nombre) [$($_.Filtro)]" } else { $_.Nombre } }) -join ', '))
$codigos = @{}
foreach ($trabajo in $trabajos) {
    $codigos[$trabajo.Name] = Receive-Job -Job $trabajo -Wait -AutoRemoveJob
}
Write-Host ("Pruebas terminadas en {0:N0} s." -f ((Get-Date) - $inicio).TotalSeconds)
Write-Host ""

# Un proyecto que no dejo .trx no llego a ejecutar pruebas (filtro sin coincidencias, falla al cargar, proceso caido):
# se muestra el final de su .log, que es donde esta el motivo.
$sinResultados = $false
foreach ($corrida in $corridas) {
    $trx = Get-ChildItem -Path (Join-Path $resultados $corrida.Nombre) -Filter *.trx -Recurse -ErrorAction SilentlyContinue
    if (-not $trx) {
        $sinResultados = $true
        Write-Host ("{0}: no dejo resultados (codigo {1}). Final de su log:" -f $corrida.Nombre, $codigos[$corrida.Nombre]) -ForegroundColor Red
        Get-Content (Join-Path $resultados "$($corrida.Nombre).log") -Tail 15 | ForEach-Object { Write-Host "  $_" }
    }
}

& (Join-Path $PSScriptRoot 'resumir-pruebas.ps1') -Directorio $resultados
$codigoResumen = $LASTEXITCODE

if ($sinResultados -or $codigoResumen -ne 0) {
    exit 1
}
exit 0
