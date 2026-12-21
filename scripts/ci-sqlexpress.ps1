<#
.SYNOPSIS
    Instala SQL Server Express (instancia SQLEXPRESS) en un runner de GitHub Actions sin frenar la compilacion.

.DESCRIPTION
    La instalacion con Chocolatey tarda de 2 a 3 minutos y no depende de la compilacion, pero el workflow la hacia
    despues de compilar. Este script la parte en dos momentos:

      -Accion Iniciar   Lanza la instalacion en un proceso aparte y vuelve enseguida. El workflow sigue con restore y
                        build mientras tanto. (El runner de Windows termina los procesos sueltos recien al final del job.)
      -Accion Esperar   Antes de las pruebas: espera a que la instalacion termine, inicia el servicio y reintenta la
                        conexion hasta que el motor la acepta.

    -Accion Instalar es el trabajo del proceso aparte; no se invoca a mano.

    Si el servicio ya existe (un runner con SQL Express preinstalado), no se instala nada.
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Iniciar', 'Esperar', 'Instalar')]
    [string]$Accion,

    [int]$MinutosMaximos = 15
)

$ErrorActionPreference = "Stop"

$temporal = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
$log = Join-Path $temporal 'sqlexpress-instalacion.log'
$marca = Join-Path $temporal 'sqlexpress-instalacion.codigo'
$servicio = 'MSSQL$SQLEXPRESS'

switch ($Accion) {
    'Iniciar' {
        Remove-Item $marca, $log -ErrorAction SilentlyContinue
        if (Get-Service -Name $servicio -ErrorAction SilentlyContinue) {
            Set-Content -Path $marca -Value 0
            Write-Host 'SQL Server Express ya esta instalado en el runner.'
            return
        }

        Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList @(
            '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Accion', 'Instalar')
        Write-Host "Instalacion de SQL Server Express iniciada en segundo plano (log: $log)."
    }

    'Instalar' {
        $codigo = 1
        try {
            & choco install sql-server-express -y --no-progress *> $log
            $codigo = $LASTEXITCODE
        }
        finally {
            # La marca se escribe siempre, aun si choco falla: Esperar la lee para no quedarse esperando de mas.
            Set-Content -Path $marca -Value $codigo
        }
    }

    'Esperar' {
        $limite = (Get-Date).AddMinutes($MinutosMaximos)
        while (-not (Test-Path $marca)) {
            if ((Get-Date) -gt $limite) {
                if (Test-Path $log) { Get-Content $log -Tail 30 }
                throw "La instalacion de SQL Server Express no termino en $MinutosMaximos minutos."
            }
            Start-Sleep -Seconds 5
        }

        $codigo = [int](Get-Content $marca -Raw).Trim()
        # 3010 = instalado, requiere reinicio (el servicio igual queda utilizable).
        if ($codigo -ne 0 -and $codigo -ne 3010) {
            if (Test-Path $log) { Get-Content $log -Tail 30 }
            throw "choco install sql-server-express termino con codigo $codigo."
        }

        Start-Service -Name $servicio
        (Get-Service -Name $servicio).WaitForStatus('Running', '00:02:00')

        $cadena = 'Server=.\SQLEXPRESS;Database=master;Integrated Security=true;TrustServerCertificate=true'
        for ($intento = 1; $intento -le 12; $intento++) {
            try {
                $conexion = New-Object System.Data.SqlClient.SqlConnection($cadena)
                $conexion.Open()
                $conexion.Close()
                Write-Host "SQL Server Express listo (intento $intento)."
                return
            }
            catch {
                Write-Host "Esperando a SQL Server Express (intento $intento): $($_.Exception.Message)"
                Start-Sleep -Seconds 10
            }
        }
        throw 'SQL Server Express no acepto conexiones a tiempo.'
    }
}
