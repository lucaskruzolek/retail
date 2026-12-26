<#
.SYNOPSIS
    Registra la tarea programada que mantiene al dia la copia de Retail en la nube. Se ejecuta UNA vez, como
    administrador, SOLO en la PC servidor, despues de convertir-instalacion.ps1 y de configurar el token
    (Retail.Cli cifrar-token-nube; ver docs/SINCRONIZACION_NUBE.md).

.DESCRIPTION
    La tarea "Retail - Copia en la nube" corre como SYSTEM y ejecuta "<raiz>\actual\Retail.Cli.exe sincronizar" cada 5
    minutos: sube a la nube solo lo que cambio en la base. Este script:

      1. Exige el formato convertido (junction "actual") y se niega si usuarios sin privilegios pueden modificar la
         instalacion: la tarea corre como SYSTEM (misma regla que registrar-tarea-actualizacion.ps1).
      2. Verifica que esta PC aloje SQL Server.
      3. Da a "NT AUTHORITY\SYSTEM" lectura (db_datareader) sobre la base de Retail, y nada mas.
      4. Registra la tarea. No se superponen ejecuciones y sin Internet se posterga hasta la siguiente. Volver a ejecutar
         el script la actualiza (es idempotente).

    Con -WhatIf se muestra cada accion sin ejecutarla.

.PARAMETER RutaInstalacion
    Carpeta de la instalacion convertida. Por defecto C:\Program Files\Retail POS.

.PARAMETER Quitar
    Elimina la tarea programada. No revierte el permiso de lectura de SYSTEM ni borra la copia de la nube.

.EXAMPLE
    .\registrar-tarea-sincronizacion.ps1
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$RutaInstalacion = (Join-Path $env:ProgramFiles "Retail POS"),

    [switch]$Quitar
)

$ErrorActionPreference = "Stop"

Import-Module (Join-Path $PSScriptRoot "RetailPermisos.psm1") -Force

$NombreTarea = "Retail - Copia en la nube"
$CuentaSistema = "NT AUTHORITY\SYSTEM"
$CuentaSql = "[NT AUTHORITY\SYSTEM]"
$Minutos = 5

if (-not (Test-Administrador))
{
    if (-not $WhatIfPreference)
    {
        throw "Este script debe ejecutarse como administrador: abra PowerShell con 'Ejecutar como administrador' y vuelva a intentarlo."
    }

    Write-Warning "Vista previa sin permisos de administrador: para aplicar los cambios hay que ejecutar el script como administrador."
}

if ($Quitar)
{
    if (-not (Get-ScheduledTask -TaskName $NombreTarea -ErrorAction SilentlyContinue))
    {
        Write-Host "La tarea '$NombreTarea' no estaba registrada: no hay nada que eliminar."
    }
    elseif ($PSCmdlet.ShouldProcess($NombreTarea, "Eliminar la tarea programada"))
    {
        Unregister-ScheduledTask -TaskName $NombreTarea -Confirm:$false
        Write-Host "Tarea '$NombreTarea' eliminada."
    }

    return
}

# --- 1. Instalacion ---------------------------------------------------------------------------------------------------

if (-not (Test-Path -LiteralPath $RutaInstalacion -PathType Container))
{
    throw "No existe la carpeta de instalacion '$RutaInstalacion'. Indique la carpeta con -RutaInstalacion."
}

$Raiz = (Resolve-Path -LiteralPath $RutaInstalacion).Path.TrimEnd('\')
$Actual = Join-Path $Raiz "actual"
$CliActual = Join-Path $Actual "Retail.Cli.exe"

if (-not (Get-DestinoDeActual $Raiz) -or -not (Test-Path -LiteralPath $CliActual -PathType Leaf))
{
    throw "La instalacion '$Raiz' no esta convertida al formato de versiones (falta 'actual\Retail.Cli.exe'). Ejecute primero .\convertir-instalacion.ps1 -RutaInstalacion '$Raiz' como administrador."
}

$usuarioApp = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$escribibles = @(Get-EscrituraEnInstalacionConvertida -Raiz $Raiz -CuentasExtra @($usuarioApp))
if ($escribibles.Count -gt 0)
{
    $detalle = ($escribibles | Select-Object -First 5) -join [Environment]::NewLine
    throw "La instalacion '$Raiz' puede ser modificada por usuarios sin privilegios y la tarea corre como SYSTEM. Instale Retail POS en una carpeta que solo los administradores puedan modificar. Hallazgos:$([Environment]::NewLine)$detalle"
}

# --- 2. PC servidor ---------------------------------------------------------------------------------------------------

$configuracion = Read-ConfiguracionDeCli $Actual
$instancia = if ($configuracion.Instancia) { $configuracion.Instancia } else { ".\SQLEXPRESS" }
$baseDeDatos = if ($configuracion.BaseDeDatos) { $configuracion.BaseDeDatos } else { "RetailDb" }

if (-not (Test-InstanciaValida $instancia))
{
    throw "La instancia '$instancia' no es valida."
}

if ($baseDeDatos -notmatch '^[A-Za-z0-9_\-]+$')
{
    throw "El nombre de la base '$baseDeDatos' no es valido: solo se admiten letras, numeros, guion y guion bajo."
}

try
{
    $equipoDelMotor = Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "SELECT CAST(SERVERPROPERTY('ComputerNamePhysicalNetBIOS') AS nvarchar(128));" -Escalar
    $esSysadmin = Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "SELECT IS_SRVROLEMEMBER('sysadmin');" -Escalar
    $existeBase = Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "SELECT DB_ID(N'$baseDeDatos');" -Escalar
}
catch
{
    throw "No se pudo consultar la instancia '$instancia': $($_.Exception.Message)"
}

if ([string]$equipoDelMotor -ine $env:COMPUTERNAME)
{
    throw "La instancia '$instancia' no corre en esta PC: la copia en la nube solo se sube desde la PC servidor ('$equipoDelMotor')."
}

if ($esSysadmin -ne 1)
{
    throw "El usuario actual no es sysadmin de '$instancia': no puede dar permisos. Ejecute el script con la cuenta que instalo SQL Server."
}

if ($existeBase -is [DBNull] -or $null -eq $existeBase)
{
    throw "La base '$baseDeDatos' no existe en '$instancia'."
}

# --- 3. Permiso de lectura --------------------------------------------------------------------------------------------

if ($PSCmdlet.ShouldProcess("$instancia ($baseDeDatos)", "Dar lectura (db_datareader) a $CuentaSistema"))
{
    Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "IF SUSER_ID(N'$CuentaSistema') IS NULL CREATE LOGIN $CuentaSql FROM WINDOWS;"
    Invoke-ConsultaSql -Instancia $instancia -Base $baseDeDatos -Sql "IF DATABASE_PRINCIPAL_ID(N'$CuentaSistema') IS NULL CREATE USER $CuentaSql FOR LOGIN $CuentaSql;"
    Invoke-ConsultaSql -Instancia $instancia -Base $baseDeDatos -Sql "ALTER ROLE db_datareader ADD MEMBER $CuentaSql;"
}

# --- 4. Tarea programada ----------------------------------------------------------------------------------------------

if ($PSCmdlet.ShouldProcess($NombreTarea, "Registrar (o actualizar) la tarea: '$CliActual sincronizar' como $CuentaSistema cada $Minutos minutos"))
{
    $accion = New-ScheduledTaskAction -Execute $CliActual -Argument "sincronizar" -WorkingDirectory $Actual

    # El disparador de arranque no admite repeticion por parametros en Windows PowerShell 5.1: se copia de uno "una vez".
    $patron = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes $Minutos) -RepetitionDuration (New-TimeSpan -Days 3650)
    $alArrancar = New-ScheduledTaskTrigger -AtStartup
    $alArrancar.Delay = "PT3M"
    $alArrancar.Repetition = $patron.Repetition

    $principal = New-ScheduledTaskPrincipal -UserId $CuentaSistema -LogonType ServiceAccount -RunLevel Highest
    $ajustes = New-ScheduledTaskSettingsSet `
        -MultipleInstances IgnoreNew `
        -ExecutionTimeLimit (New-TimeSpan -Hours 2) `
        -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries

    # Dos disparadores: el de arranque empieza a repetir recien en el proximo encendido; el otro cubre desde ahora.
    [void](Register-ScheduledTask `
        -TaskName $NombreTarea `
        -Description "Sube a la nube lo que cambio en la base de Retail POS (Retail.Cli sincronizar)." `
        -Action $accion `
        -Trigger @($alArrancar, $patron) `
        -Principal $principal `
        -Settings $ajustes `
        -Force)

    Write-Host "Tarea '$NombreTarea' registrada: cada $Minutos minutos."
    Write-Host "Para probarla ahora:"
    Write-Host "  Start-ScheduledTask -TaskName `"$NombreTarea`""
    Write-Host "  Get-ScheduledTaskInfo -TaskName `"$NombreTarea`"   (LastTaskResult 0 = exito; 3 = postergada, por ejemplo sin Internet)"
    Write-Host "Registros de la tarea: $(Join-Path $env:SystemRoot 'System32\config\systemprofile\AppData\Local\Retail POS\logs')"
}
