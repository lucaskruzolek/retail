<#
.SYNOPSIS
    Registra la tarea programada de la actualizacion automatica de Retail POS (Track 6.8, AU-2). Se ejecuta en CADA PC
    (servidor y terminales), como administrador, DESPUES de convertir-instalacion.ps1.

.DESCRIPTION
    La aplicacion nunca escribe en Program Files (el cajero no es administrador). Quien actualiza es una tarea
    programada que corre como SYSTEM y ejecuta "Retail.Cli actualizar": descarga la version nueva del bucket, verifica su
    firma y su SHA-256, la instala en versiones\<version> y cambia el junction "actual". Este script:

      1. Exige el formato convertido (versiones\<version> + junction "actual"; ver convertir-instalacion.ps1) y se
         niega si la carpeta, su contenido o cualquier carpeta superior puede ser modificada por usuarios sin
         privilegios (la tarea corre como SYSTEM: misma regla que registrar-tarea-backup.ps1).
      2. Detecta si esta PC es el SERVIDOR (aloja SQL Server: tiene ConnectionStrings:Mantenimiento en su
         appsettings.local.json, o su instancia es local) o una TERMINAL.
      3. Con -Canal, escribe Actualizaciones:Canal (piloto o estable) en %ProgramData%\Retail\appsettings.local.json
         (o RETAIL_CONFIG_DIR) conservando el resto del archivo. Ese archivo debe existir: lo crea configurar-terminal.ps1.
      4. SOLO EN EL SERVIDOR (AU-13): crea el login de SQL Server "NT AUTHORITY\SYSTEM" (si falta) y su usuario en la
         base de Retail, y lo agrega al rol db_owner de ESA base. La tarea del servidor migra la base con esa identidad.
         Por que db_owner y no sysadmin: migrar solo necesita cambiar el esquema de la base de Retail (tablas, columnas,
         indices y procedimientos); sysadmin daria control de toda la instancia y de todas las bases del equipo, que la
         actualizacion no necesita. Aun asi db_owner es amplio: pero quien ya ejecuta codigo como SYSTEM controla la PC
         completa, asi que el limite que importa es el alcance (una base, no el servidor). Ademas recibe ALTER ANY
         DATABASE (AU-22): si una actualizacion falla, la tarea restaura la copia previa en una base nueva y la
         intercambia con la vigente. Permite crear, renombrar y borrar bases de la instancia, no leer sus datos. Las
         terminales NO reciben
         ningun permiso de SQL Server: usan el login retail_app, sin permisos de esquema.
      5. Registra la tarea "Retail - Actualizacion automatica" que ejecuta "<raiz>\actual\Retail.Cli.exe actualizar"
         como SYSTEM, con directorio de trabajo "actual". Disparadores: al iniciar el equipo (con 2 minutos de demora
         para que arranque SQL Server y la red) y repeticion cada 5 minutos en el servidor o cada 60 en las terminales
         (es el respaldo: Retail pide la tarea al aprobar una version y al cerrarse, AU-21). No se
         superponen ejecuciones (IgnoreNew), cada una tiene 2 horas como maximo y, si la PC estaba apagada, corre apenas
         se enciende. Los usuarios comunes reciben permiso para INICIAR la tarea, nunca para modificarla: asi Retail puede
         pedirla sin ser administrador. Volver a ejecutar el script actualiza la tarea (es idempotente).

    Con -WhatIf se muestra cada accion sin ejecutarla; ese modo no exige ser administrador.

    Requisitos en el servidor: usuario sysadmin de la instancia y base creada y migrada (Retail.Cli migrar).

.PARAMETER RutaInstalacion
    Carpeta de la instalacion convertida. Por defecto C:\Program Files\Retail POS.

.PARAMETER Canal
    piloto o estable. Se escribe en Actualizaciones:Canal de appsettings.local.json. Sin este parametro no se toca el
    archivo (el canal de fabrica es estable). El canal "piloto" es para la PC de desarrollo: ahi la actualizacion del
    servidor es automatica; en "estable" la aprueba un Gerente desde Ajustes.

.PARAMETER Quitar
    Elimina la tarea programada. NO revierte los permisos de SQL Server (db_owner de SYSTEM en la base de Retail) ni toca
    la instalacion ni el canal: otro software o la copia de seguridad diaria podrian depender de ese login.

.EXAMPLE
    .\registrar-tarea-actualizacion.ps1 -Canal estable

    Registra la tarea en esta PC (comercio) y deja el canal estable en su configuracion.

.EXAMPLE
    .\registrar-tarea-actualizacion.ps1 -Quitar

    Elimina la tarea programada de la actualizacion automatica.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$RutaInstalacion = (Join-Path $env:ProgramFiles "Retail POS"),

    [ValidateSet("piloto", "estable")]
    [string]$Canal,

    [switch]$Quitar
)

$ErrorActionPreference = "Stop"

Import-Module (Join-Path $PSScriptRoot "RetailPermisos.psm1") -Force

# El script es ASCII (Windows PowerShell 5.1 lee sin BOM como ANSI): las vocales con tilde del nombre se arman por codigo.
$NombreTarea = "Retail - Actualizaci" + [char]0x00F3 + "n autom" + [char]0x00E1 + "tica"
$CuentaSistema = "NT AUTHORITY\SYSTEM"
$CuentaSql = "[NT AUTHORITY\SYSTEM]"
$MinutosServidor = 5
$MinutosTerminal = 60

function Set-Seccion($Raiz, [string]$Nombre)
{
    if (-not $Raiz.Contains($Nombre) -or $Raiz[$Nombre] -isnot [System.Collections.IDictionary])
    {
        $Raiz[$Nombre] = [ordered]@{}
    }

    return $Raiz[$Nombre]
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

$tareaActual = Get-ScheduledTask -TaskName $NombreTarea -ErrorAction SilentlyContinue

if ($Quitar)
{
    if ($tareaActual)
    {
        if ($PSCmdlet.ShouldProcess($NombreTarea, "Eliminar la tarea programada"))
        {
            Unregister-ScheduledTask -TaskName $NombreTarea -Confirm:$false
            Write-Host "Tarea '$NombreTarea' eliminada."
        }
    }
    else
    {
        Write-Host "La tarea '$NombreTarea' no estaba registrada: no hay nada que eliminar."
    }

    Write-Host "No se revirtieron los permisos de SQL Server (NT AUTHORITY\SYSTEM seguira como db_owner de la base de Retail en el servidor), ni se toco la instalacion ni la configuracion. Si ya no se necesitan, quitelos a mano."
    return
}

if (-not (Test-Path -LiteralPath $RutaInstalacion -PathType Container))
{
    throw "No existe la carpeta de instalacion '$RutaInstalacion'. Indique la carpeta con -RutaInstalacion."
}

$Raiz = (Resolve-Path -LiteralPath $RutaInstalacion).Path.TrimEnd('\')
$Actual = Join-Path $Raiz "actual"
$CliActual = Join-Path $Actual "Retail.Cli.exe"

# --- 1. Formato convertido -------------------------------------------------------------------------------------------
# La tarea apunta a "actual\Retail.Cli.exe": si la instalacion sigue plana, no existe "actual" y la tarea fallaria siempre.

if (-not (Get-DestinoDeActual $Raiz))
{
    throw "La instalacion '$Raiz' todavia no esta convertida al formato de versiones (falta el junction 'actual'). Ejecute primero .\convertir-instalacion.ps1 -RutaInstalacion '$Raiz' como administrador y vuelva a ejecutar este script."
}

if (-not (Test-Path -LiteralPath $CliActual -PathType Leaf))
{
    throw "No se encontro '$CliActual': la version vigente no tiene Retail.Cli.exe. Revise el contenido de 'versiones'."
}

$usuarioApp = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$escribibles = @(Get-EscrituraEnInstalacionConvertida -Raiz $Raiz -CuentasExtra @($usuarioApp))
if ($escribibles.Count -gt 0)
{
    $detalle = ($escribibles | Select-Object -First 5) -join [Environment]::NewLine
    throw ("La instalacion '$Raiz' (o su contenido, o una carpeta superior) puede ser modificada por usuarios sin privilegios y la tarea corre como SYSTEM; esos usuarios podrian reemplazar el ejecutable y obtener SYSTEM." +
        "$([Environment]::NewLine)Instale Retail POS en una carpeta que solo los administradores puedan modificar, por ejemplo C:\Program Files\Retail POS. Hallazgos:$([Environment]::NewLine)$detalle")
}

# --- 2. Canal (se valida antes de cambiar nada) ----------------------------------------------------------------------------

$carpetaLocal = Get-CarpetaConfiguracionLocal
$archivoLocal = Join-Path $carpetaLocal "appsettings.local.json"
if ($Canal -and -not (Test-Path -LiteralPath $archivoLocal -PathType Leaf))
{
    throw "No existe '$archivoLocal': esta PC todavia no esta configurada. Ejecute primero .\configurar-terminal.ps1 (ver la guia de instalacion en red) y despues este script con -Canal."
}

# --- 3. Servidor o terminal -------------------------------------------------------------------------------------------------------
# configurar-terminal.ps1 solo acepta ConnectionStrings:Mantenimiento en la PC servidor, y las terminales apuntan a otra PC.
# Con eso alcanza para decidir; en el servidor ademas se confirma consultando a SQL Server.

$configuracion = Read-ConfiguracionDeCli $Actual
$esServidor = [bool]$configuracion.Mantenimiento -or (Test-InstanciaLocal $configuracion.Instancia)
$minutos = if ($esServidor) { $MinutosServidor } else { $MinutosTerminal }
$instancia = $configuracion.Instancia
$baseDeDatos = if ($configuracion.BaseDeDatos) { $configuracion.BaseDeDatos } else { "RetailDb" }

if ($esServidor)
{
    if (-not $instancia)
    {
        $instancia = ".\SQLEXPRESS"
    }

    if (-not (Test-InstanciaValida $instancia))
    {
        throw "La instancia '$instancia' no es valida: solo se admiten letras, numeros y . _ - \ , : ( ) (sin punto y coma, signo igual, comillas ni espacios)."
    }

    if ($baseDeDatos -notmatch '^[A-Za-z0-9_\-]+$')
    {
        throw "El nombre de la base '$baseDeDatos' no es valido: solo se admiten letras, numeros, guion y guion bajo."
    }

    try
    {
        $equipoDelMotor = Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "SELECT CAST(SERVERPROPERTY('ComputerNamePhysicalNetBIOS') AS nvarchar(128));" -Escalar
        $esSysadmin = Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "SELECT IS_SRVROLEMEMBER('sysadmin');" -Escalar
        $existeBase = Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "SELECT DB_ID(N'$($baseDeDatos.Replace("'", "''"))');" -Escalar
    }
    catch
    {
        throw "No se pudo consultar la instancia '$instancia': $($_.Exception.Message). Si esta PC es una terminal y no el servidor, ejecute primero .\configurar-terminal.ps1 (que deja la conexion hacia el servidor)."
    }

    if ($equipoDelMotor -is [DBNull] -or [string]::IsNullOrWhiteSpace([string]$equipoDelMotor) -or $equipoDelMotor -ine $env:COMPUTERNAME)
    {
        throw "La instancia '$instancia' no corre en esta PC ('$equipoDelMotor' no es '$env:COMPUTERNAME'): esta PC no es el servidor. Verifique la configuracion con .\configurar-terminal.ps1."
    }

    if ($esSysadmin -ne 1)
    {
        throw "El usuario actual no es sysadmin de '$instancia': no puede crear el login ni dar permisos. Ejecute el script con la cuenta que instalo SQL Server."
    }

    if ($existeBase -is [DBNull] -or $null -eq $existeBase)
    {
        throw "La base '$baseDeDatos' no existe en '$instancia'. Cree y migre la base primero (Retail.Cli migrar) y vuelva a ejecutar este script."
    }
}

$rol = if ($esServidor) { "servidor" } else { "terminal" }
Write-Host "Instalacion:        $Raiz"
Write-Host "Ejecutable (tarea): $CliActual actualizar"
Write-Host "Rol de esta PC:     $rol (repite cada $minutos minutos)"
if ($esServidor)
{
    Write-Host "Instancia / base:   $instancia / $baseDeDatos"
}

if ($Canal)
{
    Write-Host "Canal:              $Canal ($archivoLocal)"
}

Write-Host ""

# --- 4. Canal en appsettings.local.json ----------------------------------------------------------------------------------------------

if ($Canal -and $PSCmdlet.ShouldProcess($archivoLocal, "Escribir Actualizaciones:Canal = $Canal (se conserva el resto del archivo)"))
{
    $existente = Get-Content -LiteralPath $archivoLocal -Raw -Encoding UTF8
    $contenido = [ordered]@{}
    if (-not [string]::IsNullOrWhiteSpace($existente))
    {
        $contenido = ConvertFrom-JsonAHashtable ($existente | ConvertFrom-Json)
    }

    $seccion = Set-Seccion $contenido "Actualizaciones"
    $seccion["Canal"] = $Canal

    # UTF-8 sin BOM, como lo escribe configurar-terminal.ps1. Al sobrescribir se conserva la lista de acceso del archivo
    # (Usuarios solo lectura): no se vuelve a escribir.
    [System.IO.File]::WriteAllText($archivoLocal, (ConvertTo-JsonLegible $contenido) + [Environment]::NewLine, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "Canal '$Canal' escrito en $archivoLocal."
}

# --- 5. Permisos de SQL Server (solo en el servidor, AU-13) --------------------------------------------------------------------------

if ($esServidor)
{
    if ($PSCmdlet.ShouldProcess("$instancia (master)", "Crear el login $CuentaSistema si falta"))
    {
        Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "IF SUSER_ID(N'$CuentaSistema') IS NULL CREATE LOGIN $CuentaSql FROM WINDOWS;"
    }

    if ($PSCmdlet.ShouldProcess("$instancia ($baseDeDatos)", "Crear el usuario $CuentaSistema si falta"))
    {
        Invoke-ConsultaSql -Instancia $instancia -Base $baseDeDatos -Sql "IF DATABASE_PRINCIPAL_ID(N'$CuentaSistema') IS NULL CREATE USER $CuentaSql FOR LOGIN $CuentaSql;"
    }

    # AU-13: db_owner SOLO sobre la base de Retail (no sysadmin). Cubre migrar (cambios de esquema) y las tablas
    # REGISTROS_ACTUALIZACION y REGISTROS_BACKUP, sin una lista de permisos que haya que mantener en cada migracion.
    if ($PSCmdlet.ShouldProcess("$instancia ($baseDeDatos)", "ALTER ROLE db_owner ADD MEMBER $CuentaSql  -- la tarea del servidor migra la base; sysadmin sigue negado"))
    {
        Invoke-ConsultaSql -Instancia $instancia -Base $baseDeDatos -Sql "ALTER ROLE db_owner ADD MEMBER $CuentaSql;"
        Write-Host "$CuentaSistema es db_owner de '$baseDeDatos' (solo esa base)."
    }

    # AU-22: restaurar exige crear una base nueva y renombrar la vigente en modo exclusivo; para lo segundo db_owner no
    # alcanza (error 5011). No permite leer las demas bases.
    if ($PSCmdlet.ShouldProcess("$instancia (master)", "GRANT ALTER ANY DATABASE TO $CuentaSql  -- volver atras si una actualizacion falla"))
    {
        Invoke-ConsultaSql -Instancia $instancia -Base "master" -Sql "GRANT ALTER ANY DATABASE TO $CuentaSql;"
        Write-Host "$CuentaSistema puede restaurar la copia previa si una actualizacion falla."
    }
}

# --- 6. Tarea programada ------------------------------------------------------------------------------------------------------------------

if ($PSCmdlet.ShouldProcess($NombreTarea, "Registrar (o actualizar) la tarea: '$CliActual actualizar' como $CuentaSistema al iniciar el equipo y cada $minutos minutos"))
{
    $accion = New-ScheduledTaskAction -Execute $CliActual -Argument "actualizar" -WorkingDirectory $Actual

    # Disparador de arranque con 2 minutos de demora (da tiempo a que SQL Server y la red esten listos). Un disparador de
    # arranque no admite repeticion por parametros en Windows PowerShell 5.1: se toma el patron de repeticion de un
    # disparador "una vez" y se copia. La duracion es de 10 anos (el valor "indefinida" no lo aceptan todas las
    # versiones de Windows) y vuelve a empezar en cada arranque.
    $disparador = New-ScheduledTaskTrigger -AtStartup
    $disparador.Delay = "PT2M"
    $patron = New-ScheduledTaskTrigger -Once -At (Get-Date) -RepetitionInterval (New-TimeSpan -Minutes $minutos) -RepetitionDuration (New-TimeSpan -Days 3650)
    $disparador.Repetition = $patron.Repetition

    $principal = New-ScheduledTaskPrincipal -UserId $CuentaSistema -LogonType ServiceAccount -RunLevel Highest
    $ajustes = New-ScheduledTaskSettingsSet `
        -StartWhenAvailable `
        -MultipleInstances IgnoreNew `
        -ExecutionTimeLimit (New-TimeSpan -Hours 2) `
        -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries

    [void](Register-ScheduledTask `
        -TaskName $NombreTarea `
        -Description "Actualizacion automatica de Retail POS (Retail.Cli actualizar): descarga, verifica e instala la version nueva en versiones\<version>. Rol: ${rol}." `
        -Action $accion `
        -Trigger $disparador `
        -Principal $principal `
        -Settings $ajustes `
        -Force)

    # AU-21: Usuarios (BU) puede leer e iniciar la tarea (GRGX), no cambiarla. 7 = propietario + grupo + DACL: el Programador
    # de tareas rechaza un descriptor sin propietario ni grupo. Si falla, la tarea sigue funcionando con su ciclo periodico.
    try
    {
        $servicio = New-Object -ComObject "Schedule.Service"
        $servicio.Connect()
        $tareaCom = $servicio.GetFolder("\").GetTask($NombreTarea)
        $permisos = $tareaCom.GetSecurityDescriptor(7)
        $permisoUsuarios = "(A;;GRGX;;;BU)"
        if (-not $permisos.Contains($permisoUsuarios))
        {
            $tareaCom.SetSecurityDescriptor($permisos + $permisoUsuarios, 0)
        }
    }
    catch
    {
        Write-Warning "No se pudo dar a los usuarios permiso para iniciar la tarea: $($_.Exception.Message) La actualizacion esperara al ciclo de $minutos minutos."
    }

    # Comprobacion: si esta version de Windows ignorara la repeticion, la tarea correria solo al arrancar.
    $registrada = Get-ScheduledTask -TaskName $NombreTarea
    $intervalo = $registrada.Triggers[0].Repetition.Interval
    $esperado = "PT${minutos}M"
    if ($intervalo -ne $esperado)
    {
        Write-Warning "La tarea se registro, pero la repeticion quedo en '$intervalo' en lugar de '$esperado'. Revise el disparador en el Programador de tareas."
    }

    Write-Host "Tarea '$NombreTarea' registrada."
}

# --- Resumen ----------------------------------------------------------------------------------------------------------------------------------

if ($vistaPrevia)
{
    Write-Host ""
    Write-Host "Vista previa (-WhatIf): no se cambio nada."
    return
}

Write-Host ""
Write-Host "Resumen"
Write-Host "  - Esta PC es ${rol}: la tarea corre como $CuentaSistema al iniciar el equipo (2 minutos de demora) y cada $minutos minutos."
Write-Host "  - Ejecuta $CliActual actualizar: la tarea siempre usa la version vigente (junction 'actual')."
if ($esServidor)
{
    Write-Host "  - Cuando hay una version nueva en el canal, un Gerente la aprueba en Ajustes > Actualizaciones; a la hora elegida Retail se cierra solo en todas las PC y el servidor la aplica."
}
else
{
    Write-Host "  - Esta terminal espera a que el servidor aplique la version (y migre la base) antes de actualizarse."
}

if (-not $Canal)
{
    Write-Host "  - No se toco el canal: sigue el de la configuracion de esta PC (estable por defecto). Use -Canal piloto|estable para cambiarlo."
}

Write-Host ""
Write-Host "Para probarla ahora:"
Write-Host "  Start-ScheduledTask -TaskName `"$NombreTarea`""
Write-Host "  Get-ScheduledTaskInfo -TaskName `"$NombreTarea`"   (LastTaskResult 0 = exito o sin novedades; 3 = postergada)"
Write-Host ""
Write-Host "Donde mirar el resultado:"
Write-Host "  - Historial de actualizaciones: Retail POS > Ajustes > Actualizaciones."
Write-Host "  - Registros de la tarea (como SYSTEM, legibles por administradores): $(Join-Path $env:SystemRoot 'System32\config\systemprofile\AppData\Local\Retail POS\logs')"
Write-Host ""
Write-Host "Para quitarla: .\registrar-tarea-actualizacion.ps1 -Quitar   (no revierte los permisos de SQL Server)"
