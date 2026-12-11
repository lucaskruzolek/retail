<#
.SYNOPSIS
    Convierte la instalacion de Retail POS al formato de "una carpeta por version" que usan las actualizaciones
    automaticas (Track 6.8, AU-3). Se ejecuta en CADA PC, como administrador, una sola vez por instalacion.

.DESCRIPTION
    Formato anterior (carpeta plana):              Formato convertido:

        C:\Program Files\Retail POS\                   C:\Program Files\Retail POS\
            Retail.App.exe, Retail.Cli.exe, ...            versiones\1.3.0\   (todo el contenido del ZIP)
                                                           descargas\         (ZIP en curso; lo usa la tarea)
                                                           actual  --->       junction a versiones\1.3.0

    Con el formato convertido la tarea de actualizacion instala la version nueva en OTRA carpeta y cambia el junction
    "actual" (instantaneo); volver atras es apuntarlo de nuevo a la version anterior. Ademas Retail.Cli no se reemplaza
    a si mismo mientras corre.

    Se usa tanto en una instalacion existente como en una recien descomprimida (el ZIP trae los archivos en la raiz):

      1. Se niega si hay procesos Retail.App, Retail.Cli o node ejecutandose desde la carpeta (no se pueden mover
         archivos en uso). Cierre la aplicacion y espere a que termine la tarea de actualizacion o de copia.
      2. Se niega si la carpeta (o su contenido, o una carpeta superior) puede ser modificada por usuarios sin
         privilegios: las tareas programadas corren como SYSTEM desde ahi (misma regla que registrar-tarea-backup.ps1).
      3. Obtiene la version con "Retail.Cli.exe version" (si falla, con la version de producto de Retail.App.exe, sin el
         sufijo "+commit") y mueve todo el contenido de la raiz, salvo "versiones", "descargas" y "actual", a
         versiones\<version>\.
      4. Crea el junction "actual" hacia esa version.
      5. Crea o actualiza los accesos directos "Retail POS" (Escritorio publico y Menu Inicio comun) apuntando a
         actual\Retail.App.exe.
      6. Si existe la tarea programada de la copia de seguridad, cambia su accion para que use actual\Retail.Cli.exe (si
         no, al borrar versiones viejas quedaria apuntando a una carpeta inexistente).

    Estrategia para no dejar la instalacion a medias (el paso 3 es el unico delicado): los archivos se mueven primero a
    una carpeta de preparacion DENTRO de "versiones" (en el mismo disco un movimiento es un simple cambio de nombre, sin
    copiar datos) y la carpeta se renombra a su nombre final al terminar. Si cualquier movimiento, el cambio de nombre o la
    creacion del junction falla (por ejemplo, un antivirus bloquea un archivo), se devuelve TODO a la raiz y la instalacion
    queda exactamente como estaba. Lo que viene despues del junction (accesos directos y tarea de copia) no puede dejar
    la aplicacion inutilizable: si falla, se avisa y se indica como repararlo.

    Es idempotente: si la instalacion ya esta convertida (no hay archivos sueltos en la raiz), lo informa y termina con
    codigo 0. Si la raiz ya esta convertida pero se descomprimio ahi un ZIP nuevo (hay archivos sueltos y ya existe
    "actual"), esos archivos se convierten en la version nueva y "actual" pasa a apuntar a ella (plan B manual de la guia de
    instalacion). Si esa version ya existe en "versiones", el script se detiene sin pisar nada.

.PARAMETER RutaInstalacion
    Carpeta de la instalacion. Por defecto C:\Program Files\Retail POS.

.EXAMPLE
    .\convertir-instalacion.ps1

    Convierte C:\Program Files\Retail POS.

.EXAMPLE
    .\convertir-instalacion.ps1 -WhatIf

    Muestra que haria (version detectada, archivos a mover) sin cambiar nada; no exige ser administrador.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$RutaInstalacion = (Join-Path $env:ProgramFiles "Retail POS")
)

$ErrorActionPreference = "Stop"

Import-Module (Join-Path $PSScriptRoot "RetailPermisos.psm1") -Force

# Nombre de la tarea de copia: debe coincidir con $NombreTarea de registrar-tarea-backup.ps1.
$NombreTareaCopia = "Retail POS - Copia de seguridad diaria"
$NombreAcceso = "Retail POS.lnk"
# Lo que se queda en la raiz cuando la instalacion esta convertida.
$ReservadosEnRaiz = @("versiones", "descargas", "actual")
# Nombres de proceso que usan archivos de la instalacion (la app, la herramienta y el sidecar de facturacion).
$ProcesosAControlar = @("Retail.App", "Retail.Cli", "node")

function Get-VersionDeLaInstalacion([string]$Carpeta)
{
    # 1. Retail.Cli.exe version: el contrato fijo del Track 6.8 (imprime p. ej. 1.3.0 y sale con 0).
    $cli = Join-Path $Carpeta "Retail.Cli.exe"
    if (Test-Path -LiteralPath $cli -PathType Leaf)
    {
        try
        {
            $salida = & $cli version
            if ($LASTEXITCODE -eq 0)
            {
                $texto = ("$salida").Trim()
                if ($texto -match '^[0-9A-Za-z][0-9A-Za-z.\-]*$')
                {
                    return $texto
                }
            }
        }
        catch
        {
            Write-Warning "Retail.Cli.exe version fallo ($($_.Exception.Message)); se usa la version de Retail.App.exe."
        }
    }

    # 2. Respaldo: la version de producto del ejecutable de la aplicacion, sin el sufijo "+commit" que agrega .NET.
    $app = Join-Path $Carpeta "Retail.App.exe"
    if (Test-Path -LiteralPath $app -PathType Leaf)
    {
        $producto = (Get-Item -LiteralPath $app).VersionInfo.ProductVersion
        if ($producto)
        {
            $texto = $producto.Split('+')[0].Trim()
            if ($texto -match '^[0-9A-Za-z][0-9A-Za-z.\-]*$')
            {
                return $texto
            }
        }
    }

    return $null
}

function Restore-RaizDesdeCarpeta([string]$Origen, [string]$Raiz)
{
    # Rollback: devuelve a la raiz todo lo que hay en la carpeta de preparacion. Sigue aunque un elemento falle: es mejor
    # recuperar lo posible y avisar que detenerse a medias.
    foreach ($elemento in @(Get-ChildItem -LiteralPath $Origen -Force))
    {
        try
        {
            Move-Item -LiteralPath $elemento.FullName -Destination $Raiz
        }
        catch
        {
            Write-Warning "No se pudo devolver '$($elemento.Name)' a la raiz: $($_.Exception.Message). Quedo en '$Origen'."
        }
    }
}

function Set-AccesoDirecto([string]$Carpeta, [string]$Destino, [string]$CarpetaDeTrabajo)
{
    if ([string]::IsNullOrWhiteSpace($Carpeta) -or -not (Test-Path -LiteralPath $Carpeta))
    {
        Write-Warning "No se encontro la carpeta '$Carpeta': no se creo el acceso directo ahi."
        return
    }

    $shell = New-Object -ComObject WScript.Shell
    $acceso = $shell.CreateShortcut((Join-Path $Carpeta $NombreAcceso))
    $acceso.TargetPath = $Destino
    $acceso.WorkingDirectory = $CarpetaDeTrabajo
    $acceso.IconLocation = "$Destino,0"
    $acceso.Description = "Retail POS"
    $acceso.Save()
    Write-Host "Acceso directo actualizado: $(Join-Path $Carpeta $NombreAcceso)"
}

# --- Requisitos -----------------------------------------------------------------------------------------------------

$vistaPrevia = [bool]$WhatIfPreference
if (-not (Test-Administrador))
{
    if (-not $vistaPrevia)
    {
        throw "Este script debe ejecutarse como administrador: abra PowerShell con 'Ejecutar como administrador' y vuelva a intentarlo (con -WhatIf se puede ver la vista previa sin permisos)."
    }

    Write-Warning "Vista previa sin permisos de administrador: para aplicar los cambios hay que ejecutar el script como administrador."
}

if (-not (Test-Path -LiteralPath $RutaInstalacion -PathType Container))
{
    throw "No existe la carpeta de instalacion '$RutaInstalacion'. Descomprima ahi el ZIP de Retail POS o indique la carpeta con -RutaInstalacion."
}

$Raiz = (Resolve-Path -LiteralPath $RutaInstalacion).Path.TrimEnd('\')
$Versiones = Join-Path $Raiz "versiones"
$Actual = Join-Path $Raiz "actual"

# Todo lo que hay en la raiz salvo las carpetas del formato convertido: es la "version" que hay que ubicar.
$sueltos = @(Get-ChildItem -LiteralPath $Raiz -Force | Where-Object { $ReservadosEnRaiz -notcontains $_.Name })

if ($sueltos.Count -eq 0)
{
    if (Get-DestinoDeActual $Raiz)
    {
        Write-Host "La instalacion ya esta convertida: $Actual apunta a $(Get-DestinoDeActual $Raiz). No hay nada que hacer."
        return
    }

    throw "La carpeta '$Raiz' no contiene una instalacion de Retail POS (esta vacia). Descomprima ahi el ZIP y vuelva a ejecutar el script."
}

$hayEjecutable = (Test-Path -LiteralPath (Join-Path $Raiz "Retail.App.exe")) -or (Test-Path -LiteralPath (Join-Path $Raiz "Retail.Cli.exe"))
if (-not $hayEjecutable)
{
    throw "En '$Raiz' no se encontro Retail.App.exe ni Retail.Cli.exe: no parece una instalacion de Retail POS. No se movio nada."
}

# --- 1. Procesos en uso ---------------------------------------------------------------------------------------------

$prefijo = $Raiz + "\"
$enUso = @(Get-Process -Name $ProcesosAControlar -ErrorAction SilentlyContinue | Where-Object {
        $ruta = $null
        try { $ruta = $_.Path } catch { $ruta = $null }
        $ruta -and $ruta.StartsWith($prefijo, [StringComparison]::OrdinalIgnoreCase)
    })

if ($enUso.Count -gt 0)
{
    $lista = ($enUso | ForEach-Object { "  - $($_.ProcessName) (PID $($_.Id)): $($_.Path)" }) -join [Environment]::NewLine
    throw ("Hay procesos ejecutandose desde '$Raiz': no se pueden mover archivos en uso. Cierre Retail POS (en todas las sesiones de usuario de esta PC) y, si es el caso, espere a que termine la tarea programada de copia o de actualizacion:" +
        "$([Environment]::NewLine)$lista")
}

# --- 2. Proteccion de la instalacion (escalada de privilegios) ------------------------------------------------------------
# Misma regla que registrar-tarea-backup.ps1: las tareas corren como SYSTEM desde esta carpeta; si alguien sin privilegios
# puede modificar un ejecutable, su contenido o una carpeta superior, obtiene SYSTEM. Se comprueba ANTES de mover nada, asi
# un rechazo no deja cambios. Los movimientos conservan la lista de acceso de cada archivo.
$escribibles = @(Get-EscrituraEnInstalacion -Ruta $Raiz)
if ($escribibles.Count -gt 0)
{
    $detalle = ($escribibles | Select-Object -First 5) -join [Environment]::NewLine
    throw ("La carpeta '$Raiz' (o su contenido, o una carpeta superior) puede ser modificada por usuarios sin privilegios y las tareas programadas corren como SYSTEM; esos usuarios podrian reemplazar un ejecutable y obtener SYSTEM." +
        "$([Environment]::NewLine)Use una carpeta que solo los administradores puedan modificar, por ejemplo C:\Program Files\Retail POS. Hallazgos:$([Environment]::NewLine)$detalle")
}

# --- 3. Version -------------------------------------------------------------------------------------------------------------

$version = Get-VersionDeLaInstalacion $Raiz
if (-not $version)
{
    throw "No se pudo determinar la version: 'Retail.Cli.exe version' fallo y Retail.App.exe no informa su version de producto. No se movio nada."
}

$destinoFinal = Join-Path $Versiones $version
$preparacion = Join-Path $Versiones ".convirtiendo-$version"

if (Test-Path -LiteralPath $destinoFinal)
{
    throw "Ya existe '$destinoFinal'. Si es la misma version, borre los archivos sueltos de '$Raiz' (todo salvo versiones, descargas y actual); si es una version nueva con el mismo numero, revise de donde sale. No se movio nada."
}

if (Test-Path -LiteralPath $preparacion)
{
    throw "Existe '$preparacion', resto de una conversion interrumpida. Revise su contenido: si son archivos de la instalacion, devuelvalos a '$Raiz' y borre esa carpeta; luego vuelva a ejecutar el script."
}

$actualPrevio = Get-DestinoDeActual $Raiz
Write-Host "Instalacion:      $Raiz"
Write-Host "Version:          $version"
Write-Host "Se mueven:        $($sueltos.Count) elementos de la raiz a $destinoFinal"
if ($actualPrevio)
{
    Write-Host "'actual' apunta hoy a $actualPrevio y pasara a $destinoFinal."
}
Write-Host ""

# --- 4. Mover a la carpeta de preparacion, renombrar y crear el junction -----------------------------------------------------

if ($PSCmdlet.ShouldProcess($Raiz, "Mover $($sueltos.Count) elementos a $destinoFinal y crear el junction 'actual'"))
{
    $junctionNuevo = Join-Path $Raiz "actual.nuevo"
    $renombrado = $false
    try
    {
        [void](New-Item -ItemType Directory -Path $Versiones -Force)
        [void](New-Item -ItemType Directory -Path $preparacion)

        foreach ($elemento in $sueltos)
        {
            Move-Item -LiteralPath $elemento.FullName -Destination $preparacion
        }

        # Un unico cambio de nombre pone la version en su lugar definitivo.
        Rename-Item -LiteralPath $preparacion -NewName $version
        $renombrado = $true

        # El junction se crea con otro nombre y se renombra: nunca queda un momento sin "actual" apuntando a algo valido
        # (cuando ya existia). Con un destino mal formado New-Item falla aqui y se hace el rollback.
        if (Test-Path -LiteralPath $junctionNuevo)
        {
            [System.IO.Directory]::Delete($junctionNuevo)
        }

        [void](New-Item -ItemType Junction -Path $junctionNuevo -Target $destinoFinal)

        if (Test-Path -LiteralPath $Actual)
        {
            # Directory.Delete sobre un junction borra SOLO el enlace, nunca el contenido de la version a la que apuntaba.
            [System.IO.Directory]::Delete($Actual)
        }

        [System.IO.Directory]::Move($junctionNuevo, $Actual)

        if (-not (Test-Path -LiteralPath (Join-Path $Actual "Retail.App.exe")) -and -not (Test-Path -LiteralPath (Join-Path $Actual "Retail.Cli.exe")))
        {
            throw "El junction 'actual' no muestra los ejecutables de la version."
        }
    }
    catch
    {
        $motivo = $_.Exception.Message
        Write-Warning "La conversion fallo ($motivo). Se deja la instalacion como estaba."

        if (Test-Path -LiteralPath $junctionNuevo)
        {
            [System.IO.Directory]::Delete($junctionNuevo)
        }

        # Si "actual" previo se alcanzo a borrar pero el nuevo no se creo, se restituye apuntando a la version anterior.
        if ($actualPrevio -and -not (Test-Path -LiteralPath $Actual) -and (Test-Path -LiteralPath $actualPrevio))
        {
            [void](New-Item -ItemType Junction -Path $Actual -Target $actualPrevio)
        }

        $origen = if ($renombrado) { $destinoFinal } else { $preparacion }
        if (Test-Path -LiteralPath $origen)
        {
            Restore-RaizDesdeCarpeta $origen $Raiz
            if (@(Get-ChildItem -LiteralPath $origen -Force).Count -eq 0)
            {
                Remove-Item -LiteralPath $origen -Force
            }
        }

        throw "No se pudo convertir la instalacion: $motivo"
    }

    Write-Host "Version movida a $destinoFinal y junction 'actual' creado."
}

# --- 5. Accesos directos -------------------------------------------------------------------------------------------------------
# A partir de aca la instalacion ya es usable: un error en estos pasos se avisa pero no deshace la conversion.

$exeActual = Join-Path $Actual "Retail.App.exe"
$pendientes = New-Object System.Collections.Generic.List[string]

if ($PSCmdlet.ShouldProcess("Escritorio publico y Menu Inicio comun", "Crear o actualizar el acceso directo '$NombreAcceso' hacia $exeActual"))
{
    try
    {
        Set-AccesoDirecto ([Environment]::GetFolderPath('CommonDesktopDirectory')) $exeActual $Actual
        Set-AccesoDirecto ([Environment]::GetFolderPath('CommonPrograms')) $exeActual $Actual
    }
    catch
    {
        Write-Warning "No se pudieron crear los accesos directos: $($_.Exception.Message)"
        $pendientes.Add("Cree a mano un acceso directo a $exeActual (los accesos directos viejos que apunten a la carpeta anterior ya no funcionan).")
    }
}

# --- 6. Tarea de copia de seguridad -------------------------------------------------------------------------------------------------

$tareaCopia = Get-ScheduledTask -TaskName $NombreTareaCopia -ErrorAction SilentlyContinue
if ($tareaCopia)
{
    $cliActual = Join-Path $Actual "Retail.Cli.exe"
    $accionActual = @($tareaCopia.Actions) | Select-Object -First 1
    $ejecutaDeLaInstalacion = $accionActual -and $accionActual.Execute -and ([IO.Path]::GetFullPath($accionActual.Execute)).StartsWith($prefijo, [StringComparison]::OrdinalIgnoreCase)

    if (-not $ejecutaDeLaInstalacion)
    {
        Write-Warning "La tarea '$NombreTareaCopia' no ejecuta un Retail.Cli de esta instalacion ($($accionActual.Execute)): no se modifico."
    }
    elseif ($PSCmdlet.ShouldProcess($NombreTareaCopia, "Cambiar la accion a '$cliActual $($accionActual.Arguments)'"))
    {
        try
        {
            $accion = New-ScheduledTaskAction -Execute $cliActual -Argument $accionActual.Arguments -WorkingDirectory $Actual
            [void](Set-ScheduledTask -TaskName $NombreTareaCopia -Action $accion)
            Write-Host "Tarea '$NombreTareaCopia' actualizada: ahora ejecuta $cliActual."
        }
        catch
        {
            Write-Warning "No se pudo actualizar la tarea '$NombreTareaCopia': $($_.Exception.Message)"
            $pendientes.Add("Ejecute .\registrar-tarea-backup.ps1 desde '$Actual' para que la copia diaria use la version vigente.")
        }
    }
}
else
{
    Write-Host "No hay tarea de copia de seguridad registrada en esta PC (normal en una terminal): no hay nada que actualizar."
}

# --- Resumen ----------------------------------------------------------------------------------------------------------------------------

if ($vistaPrevia)
{
    Write-Host ""
    Write-Host "Vista previa (-WhatIf): no se cambio nada."
    return
}

Write-Host ""
Write-Host "Resumen"
Write-Host "  - La version $version quedo en $destinoFinal."
Write-Host "  - $Actual apunta a esa version: usela siempre para ejecutar la aplicacion y los scripts (cd '$Actual')."
Write-Host "  - El acceso directo 'Retail POS' del Escritorio y del Menu Inicio abre actual\Retail.App.exe."
Write-Host "  - La configuracion de esta PC (%ProgramData%\Retail) no se toco."
Write-Host "  - Siguiente paso: en esta PC, .\registrar-tarea-actualizacion.ps1 (desde '$Actual')."
foreach ($pendiente in $pendientes)
{
    Write-Warning $pendiente
}

if ($pendientes.Count -gt 0)
{
    exit 1
}
