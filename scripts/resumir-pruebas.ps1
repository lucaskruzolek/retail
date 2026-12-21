<#
.SYNOPSIS
    Resume en pocas lineas los resultados TRX de dotnet test.

.DESCRIPTION
    Lee los archivos .trx de una carpeta y muestra, por ensamblado de pruebas, cuantas pasaron y cuanto tardaron. De cada
    prueba fallida muestra solo el nombre, las primeras lineas del mensaje y la linea del test donde fallo. Con todo en
    verde la salida ocupa unas pocas lineas, en lugar de una linea por prueba (que con --verbosity normal llega a 1 MB y
    llena la ventana de contexto de un agente).

    El detalle completo queda en los .trx (se abren con Visual Studio o con cualquier visor de XML).

    En GitHub Actions (variable GITHUB_STEP_SUMMARY) agrega ademas el resumen en Markdown a la pagina de la ejecucion.

.PARAMETER Directorio
    Carpeta donde dotnet test dejo los .trx (--results-directory). Se busca tambien en subcarpetas.

.PARAMETER MaximoFallos
    Cuantas pruebas fallidas se detallan como maximo. El resto se cuenta, pero no se muestra.

.OUTPUTS
    Codigo de salida 0 si todas las pruebas pasaron; 1 si alguna fallo, si una corrida se aborto o si no hay .trx.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Directorio,

    [int]$MaximoFallos = 15
)

$ErrorActionPreference = "Stop"

$raiz = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

function Get-RutaRelativa([string]$ruta) {
    if ($ruta.StartsWith($raiz, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $ruta.Substring($raiz.Length).TrimStart('\', '/').Replace('\', '/')
    }
    return $ruta
}

# Primera linea de la pila que apunta a un archivo de pruebas (o, si no hay, a cualquier .cs). El runtime puede estar en
# espanol ("en ... :linea 12") o en ingles ("in ... :line 12").
function Get-LineaDelTest([string]$pila) {
    if ([string]::IsNullOrWhiteSpace($pila)) {
        return $null
    }

    $patron = '(?:\bin|\ben) (?<archivo>[A-Za-z]:[\\/][^:]+?\.cs):(?:line|l\S{1,2}nea) (?<linea>\d+)'
    $candidatas = [regex]::Matches($pila, $patron)
    if ($candidatas.Count -eq 0) {
        return $null
    }

    $elegida = $candidatas | Where-Object { $_.Groups['archivo'].Value -match '[\\/]tests[\\/]' } | Select-Object -First 1
    if ($null -eq $elegida) {
        $elegida = $candidatas[0]
    }

    return "{0}:{1}" -f (Get-RutaRelativa $elegida.Groups['archivo'].Value), $elegida.Groups['linea'].Value
}

function Get-MensajeBreve([string]$mensaje) {
    if ([string]::IsNullOrWhiteSpace($mensaje)) {
        return @()
    }

    return $mensaje -split "`r?`n" |
        ForEach-Object { $_.Trim() } |
        Where-Object { $_ -ne '' } |
        Select-Object -First 3 |
        ForEach-Object { if ($_.Length -gt 240) { $_.Substring(0, 240) + '...' } else { $_ } }
}

if (-not (Test-Path $Directorio)) {
    Write-Host "No existe la carpeta de resultados: $Directorio" -ForegroundColor Red
    exit 1
}

$archivos = @(Get-ChildItem -Path $Directorio -Filter *.trx -Recurse | Sort-Object Name)
if ($archivos.Count -eq 0) {
    Write-Host "No hay archivos .trx en $Directorio (la corrida no llego a ejecutar pruebas)." -ForegroundColor Red
    exit 1
}

$filas = @()
$fallos = @()
$abortos = @()

foreach ($archivo in $archivos) {
    # -LiteralPath: si dos proyectos generan el mismo nombre, dotnet test agrega "[1]" y -Path lo leeria como comodin.
    [xml]$trx = Get-Content -LiteralPath $archivo.FullName -Raw -Encoding UTF8
    $corrida = $trx.TestRun

    $nombre = $archivo.BaseName
    $definicion = @($corrida.TestDefinitions.UnitTest) | Select-Object -First 1
    if ($null -ne $definicion -and $definicion.storage) {
        # El .trx guarda la ruta del ensamblado en minusculas; el espacio de nombres de las clases conserva las mayusculas.
        $ensamblado = [System.IO.Path]::GetFileNameWithoutExtension($definicion.storage)
        $clase = [string]$definicion.TestMethod.className
        if ($clase.StartsWith($ensamblado, [System.StringComparison]::OrdinalIgnoreCase)) {
            $ensamblado = $clase.Substring(0, $ensamblado.Length)
        }
        $nombre = $ensamblado -replace '^Retail\.', ''
    }

    $contadores = $corrida.ResultSummary.Counters
    $segundos = 0.0
    if ($corrida.Times.start -and $corrida.Times.finish) {
        $segundos = ([datetime]$corrida.Times.finish - [datetime]$corrida.Times.start).TotalSeconds
    }

    $fallidas = [int]$contadores.failed + [int]$contadores.error + [int]$contadores.timeout + [int]$contadores.aborted
    $filas += [pscustomobject]@{
        Nombre   = $nombre
        Pasaron  = [int]$contadores.passed
        Total    = [int]$contadores.total
        Fallaron = $fallidas
        Segundos = $segundos
    }

    foreach ($resultado in @($corrida.Results.UnitTestResult)) {
        if ($null -eq $resultado -or $resultado.outcome -ne 'Failed') {
            continue
        }

        $info = $resultado.Output.ErrorInfo
        $fallos += [pscustomobject]@{
            Prueba  = $resultado.testName
            Mensaje = @(Get-MensajeBreve ([string]$info.Message))
            Linea   = Get-LineaDelTest ([string]$info.StackTrace)
        }
    }

    # Una corrida abortada (por ejemplo, el proceso de pruebas se cayo) deja el motivo en RunInfos y no en un resultado.
    if ($corrida.ResultSummary.outcome -in @('Aborted', 'Error')) {
        foreach ($info in @($corrida.ResultSummary.RunInfos.RunInfo)) {
            if ($null -ne $info -and $info.outcome -eq 'Error') {
                $abortos += "{0}: {1}" -f $nombre, (@(Get-MensajeBreve ([string]$info.Text)) -join ' ')
            }
        }
    }
}

# ---------------------------------------------------------------- Consola
Write-Host ("Pruebas - resultados en {0}" -f (Get-RutaRelativa (Resolve-Path $Directorio).Path))
foreach ($fila in $filas) {
    $estado = if ($fila.Fallaron -gt 0) { 'FALLA' } else { 'OK   ' }
    $color = if ($fila.Fallaron -gt 0) { 'Red' } else { 'Green' }
    Write-Host ("  {0} {1,-28} {2,5}/{3,-5} {4,7:N1} s" -f $estado, $fila.Nombre, $fila.Pasaron, $fila.Total, $fila.Segundos) -ForegroundColor $color
}

foreach ($aborto in $abortos) {
    Write-Host "  ABORTADA $aborto" -ForegroundColor Red
}

if ($fallos.Count -gt 0) {
    Write-Host ""
    Write-Host ("Fallos ({0}):" -f $fallos.Count) -ForegroundColor Red
    foreach ($fallo in ($fallos | Select-Object -First $MaximoFallos)) {
        Write-Host ("  - {0}" -f $fallo.Prueba)
        foreach ($linea in $fallo.Mensaje) {
            Write-Host ("      {0}" -f $linea)
        }
        if ($fallo.Linea) {
            Write-Host ("      en {0}" -f $fallo.Linea)
        }
    }
    if ($fallos.Count -gt $MaximoFallos) {
        Write-Host ("  ... y {0} mas: el detalle esta en los .trx." -f ($fallos.Count - $MaximoFallos))
    }
}

# ---------------------------------------------------------------- GitHub Actions
if ($env:GITHUB_STEP_SUMMARY) {
    $md = @('## Pruebas', '', '| Ensamblado | Pasaron | Fallaron | Tiempo |', '| :--- | ---: | ---: | ---: |')
    foreach ($fila in $filas) {
        $md += "| {0} | {1}/{2} | {3} | {4:N1} s |" -f $fila.Nombre, $fila.Pasaron, $fila.Total, $fila.Fallaron, $fila.Segundos
    }
    foreach ($aborto in $abortos) {
        $md += '', "**Corrida abortada:** $aborto"
    }
    if ($fallos.Count -gt 0) {
        $md += '', ("### Fallos ({0})" -f $fallos.Count)
        foreach ($fallo in ($fallos | Select-Object -First $MaximoFallos)) {
            $md += "- ``{0}``: {1}{2}" -f $fallo.Prueba, ($fallo.Mensaje -join ' '), $(if ($fallo.Linea) { " (``$($fallo.Linea)``)" } else { '' })
        }
    }
    # Sin BOM: Add-Content -Encoding UTF8 de Windows PowerShell 5.1 lo agrega y ensucia el Markdown de la pagina.
    [System.IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, ($md -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
}

$hayFallos = ($fallos.Count -gt 0) -or ($abortos.Count -gt 0) -or (@($filas | Where-Object { $_.Fallaron -gt 0 }).Count -gt 0)
if ($hayFallos) {
    exit 1
}
exit 0
