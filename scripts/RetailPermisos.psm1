<#
.SYNOPSIS
    Funciones de permisos y de configuracion de registrar-tarea-backup.ps1, separadas del script para poder probarlas.

.DESCRIPTION
    Las usa registrar-tarea-backup.ps1 (Fase 7) y las ejercita la prueba de integracion
    ScriptsDePermisosIntegracionTests, que las importa en un powershell.exe real y lee despues la lista de acceso
    (ACL) resultante. Las cuentas conocidas se nombran por SID (no por nombre) para que funcionen igual en Windows en
    espanol que en ingles.
#>

Set-StrictMode -Version Latest
# Un error en cualquier funcion debe detener el script que las importa, no seguir con valores vacios.
$ErrorActionPreference = "Stop"

$script:SidAdministradores = "S-1-5-32-544"
$script:SidSistema = "S-1-5-18"
# Grupos amplios: "Todos", "Usuarios autenticados" y "Usuarios". Ninguno debe poder escribir donde corre SYSTEM ni leer respaldos.
$script:SidsAmplios = @("S-1-1-0", "S-1-5-11", "S-1-5-32-545")

# Derechos que permiten cambiar, reemplazar o borrar lo que hay en una carpeta (se ignoran los de solo lectura y ejecucion).
$script:DerechosDeEscritura =
    [System.Security.AccessControl.FileSystemRights]::WriteData -bor
    [System.Security.AccessControl.FileSystemRights]::AppendData -bor
    [System.Security.AccessControl.FileSystemRights]::WriteExtendedAttributes -bor
    [System.Security.AccessControl.FileSystemRights]::WriteAttributes -bor
    [System.Security.AccessControl.FileSystemRights]::DeleteSubdirectoriesAndFiles -bor
    [System.Security.AccessControl.FileSystemRights]::Delete -bor
    [System.Security.AccessControl.FileSystemRights]::ChangePermissions -bor
    [System.Security.AccessControl.FileSystemRights]::TakeOwnership

function Get-SidDeCuenta
{
    <#
    .SYNOPSIS
        Devuelve el SID de una cuenta (nombre de Windows o SID en texto). Lanza un error claro si no existe.
    #>
    [CmdletBinding()]
    [OutputType([System.Security.Principal.SecurityIdentifier])]
    param([Parameter(Mandatory = $true)][string]$Cuenta)

    try
    {
        if ($Cuenta -match '^S-\d-\d+(-\d+)+$')
        {
            return New-Object System.Security.Principal.SecurityIdentifier $Cuenta
        }

        return (New-Object System.Security.Principal.NTAccount($Cuenta)).Translate([System.Security.Principal.SecurityIdentifier])
    }
    catch
    {
        throw "La cuenta de Windows '$Cuenta' no existe en este equipo."
    }
}

function New-ReglaDeCarpeta
{
    param(
        [Parameter(Mandatory = $true)][System.Security.Principal.SecurityIdentifier]$Sid,
        [Parameter(Mandatory = $true)][System.Security.AccessControl.FileSystemRights]$Derechos
    )

    return New-Object System.Security.AccessControl.FileSystemAccessRule(
        $Sid,
        $Derechos,
        ([System.Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [System.Security.AccessControl.InheritanceFlags]::ObjectInherit),
        [System.Security.AccessControl.PropagationFlags]::None,
        [System.Security.AccessControl.AccessControlType]::Allow)
}

function Set-PermisoDeCarpeta
{
    <#
    .SYNOPSIS
        Deja la carpeta accesible SOLO para Administradores y SYSTEM (control total) y para las cuentas indicadas (modificar).

    .DESCRIPTION
        Corta la herencia SIN copiar las reglas heredadas (SetAccessRuleProtection($true, $false)): copiarlas las deja en
        la lista como reglas explicitas que ya no se pueden distinguir de las propias, y quitarlas con RemoveAccessRule
        no funciona porque Windows las sigue marcando como heredadas en memoria. Despues agrega de forma explicita las
        cuentas permitidas y purga cualquier regla explicita de los grupos amplios (Todos, Usuarios autenticados,
        Usuarios) que haya dejado una ejecucion anterior. Es idempotente.

        Solo se lee y se escribe la lista de acceso (DACL): Set-Acl intenta reescribir tambien el propietario y la
        auditoria, y eso exige privilegios que no hacen falta.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Ruta,
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][string[]]$CuentasModificar
    )

    $carpeta = New-Object System.IO.DirectoryInfo $Ruta
    $acl = $carpeta.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access)

    $acl.SetAccessRuleProtection($true, $false)

    foreach ($sidAmplio in $script:SidsAmplios)
    {
        $acl.PurgeAccessRules((New-Object System.Security.Principal.SecurityIdentifier $sidAmplio))
    }

    $control = [System.Security.AccessControl.FileSystemRights]::FullControl
    $modificar = [System.Security.AccessControl.FileSystemRights]::Modify

    $acl.AddAccessRule((New-ReglaDeCarpeta (New-Object System.Security.Principal.SecurityIdentifier $script:SidAdministradores) $control))
    $acl.AddAccessRule((New-ReglaDeCarpeta (New-Object System.Security.Principal.SecurityIdentifier $script:SidSistema) $control))

    foreach ($cuenta in $CuentasModificar)
    {
        $acl.AddAccessRule((New-ReglaDeCarpeta (Get-SidDeCuenta $cuenta) $modificar))
    }

    $carpeta.SetAccessControl($acl)
}

function Get-EscrituraDeNoAdministradores
{
    <#
    .SYNOPSIS
        Lista los permisos de escritura de cuentas que no son administradores sobre una carpeta y todo lo que contiene.

    .DESCRIPTION
        Se usa para negarse a registrar como SYSTEM un ejecutable que un usuario comun podria reemplazar. Cuentan como
        "no administradores" los grupos amplios (Todos, Usuarios autenticados, Usuarios) y las cuentas indicadas en
        -CuentasExtra (por ejemplo, la cuenta con la que se usa Retail POS). Devuelve texto legible, uno por hallazgo;
        una lista vacia significa que nadie sin privilegios puede modificar el contenido.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory = $true)][string]$Ruta,
        [string[]]$CuentasExtra = @()
    )

    $sospechosos = @($script:SidsAmplios)
    foreach ($cuenta in $CuentasExtra)
    {
        $sospechosos += (Get-SidDeCuenta $cuenta).Value
    }

    $elementos = @(Get-Item -LiteralPath $Ruta -Force) + @(Get-ChildItem -LiteralPath $Ruta -Recurse -Force)
    foreach ($elemento in $elementos)
    {
        $acl = $elemento.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access)
        foreach ($regla in $acl.GetAccessRules($true, $true, [System.Security.Principal.SecurityIdentifier]))
        {
            if ($regla.AccessControlType -ne [System.Security.AccessControl.AccessControlType]::Allow)
            {
                continue
            }

            if ($sospechosos -notcontains $regla.IdentityReference.Value)
            {
                continue
            }

            $derechos = [int]$regla.FileSystemRights -band [int]$script:DerechosDeEscritura
            if ($derechos -ne 0)
            {
                "$($elemento.FullName): $($regla.IdentityReference.Value) tiene $($regla.FileSystemRights)"
            }
        }
    }
}

function Get-EscrituraEnInstalacion
{
    <#
    .SYNOPSIS
        Lista quien sin privilegios podria reemplazar el ejecutable de la tarea: la carpeta de instalacion, su contenido
        y TODAS las carpetas que la contienen hasta la raiz del disco.

    .DESCRIPTION
        La tarea programada corre Retail.Cli.exe como SYSTEM directamente desde la carpeta donde esta instalada la
        aplicacion (no hay una copia aparte). Para que eso no sea una escalada de privilegios:

          1. Nadie sin privilegios debe poder escribir en la carpeta, ni en su contenido (se revisa todo lo que contiene).
          2. Tampoco en NINGUNA carpeta superior: quien pueda borrar, renombrar o cambiar los permisos de "Retail POS"
             (o de "Program Files", o del disco) puede mover la carpeta original y poner otra con su propio
             ejecutable. En las carpetas superiores solo cuentan los derechos que lo permiten (Eliminar, Eliminar
             subcarpetas y archivos, Cambiar permisos, Tomar posesion) y solo las reglas que se aplican a ESA carpeta:
             "crear carpetas" en la raiz del disco, que Windows da a "Usuarios" por defecto, no permite reemplazar nada
             que ya exista, y las reglas "solo subcarpetas y archivos" de la raiz no alcanzan a "Program Files", que
             no hereda de ella.

        No hay excepciones: ninguna subcarpeta de la instalacion (tampoco "logs") debe ser escribible por no
        administradores, porque los registros de la aplicacion y de la herramienta van a %LOCALAPPDATA%\Retail POS\logs
        de cada cuenta, no a la instalacion. Cuentan como "no administradores" los grupos amplios (Todos, Usuarios
        autenticados, Usuarios) y las cuentas de -CuentasExtra (por ejemplo, la cuenta con la que se usa Retail POS).
        Devuelve texto legible, uno por hallazgo; una lista vacia significa que la cadena completa esta protegida.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory = $true)][string]$Ruta,
        [string[]]$CuentasExtra = @()
    )

    $carpeta = [System.IO.Path]::GetFullPath($Ruta).TrimEnd('\')

    $sospechosos = @($script:SidsAmplios)
    foreach ($cuenta in $CuentasExtra)
    {
        $sospechosos += (Get-SidDeCuenta $cuenta).Value
    }

    # 1. La carpeta y todo lo que contiene, sin excepciones.
    $elementos = @(Get-Item -LiteralPath $carpeta -Force) + @(Get-ChildItem -LiteralPath $carpeta -Recurse -Force)
    foreach ($elemento in $elementos)
    {
        Get-ReglasDeEscrituraAjena $elemento $sospechosos $script:DerechosDeEscritura $false
    }

    # 2. Cada carpeta superior, hasta la raiz del disco.
    $derechosSobreSuperiores =
        [System.Security.AccessControl.FileSystemRights]::Delete -bor
        [System.Security.AccessControl.FileSystemRights]::DeleteSubdirectoriesAndFiles -bor
        [System.Security.AccessControl.FileSystemRights]::ChangePermissions -bor
        [System.Security.AccessControl.FileSystemRights]::TakeOwnership

    for ($superior = [System.IO.Path]::GetDirectoryName($carpeta); $superior; $superior = [System.IO.Path]::GetDirectoryName($superior))
    {
        Get-ReglasDeEscrituraAjena (Get-Item -LiteralPath $superior -Force) $sospechosos $derechosSobreSuperiores $true
    }
}

function Get-ReglasDeEscrituraAjena
{
    # Auxiliar de Get-EscrituraEnInstalacion: una linea por cada regla "Permitir" de un sospechoso que incluya alguno de los derechos.
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory = $true)]$Elemento,
        [Parameter(Mandatory = $true)][string[]]$Sospechosos,
        [Parameter(Mandatory = $true)][System.Security.AccessControl.FileSystemRights]$Derechos,
        [Parameter(Mandatory = $true)][bool]$SoloLasQueAplicanAlElemento
    )

    $acl = $Elemento.GetAccessControl([System.Security.AccessControl.AccessControlSections]::Access)
    foreach ($regla in $acl.GetAccessRules($true, $true, [System.Security.Principal.SecurityIdentifier]))
    {
        if ($regla.AccessControlType -ne [System.Security.AccessControl.AccessControlType]::Allow)
        {
            continue
        }

        if ($Sospechosos -notcontains $regla.IdentityReference.Value)
        {
            continue
        }

        # Una regla "InheritOnly" afecta a lo que hay debajo, no a la propia carpeta (esas carpetas se revisan por separado).
        if ($SoloLasQueAplicanAlElemento -and ($regla.PropagationFlags -band [System.Security.AccessControl.PropagationFlags]::InheritOnly))
        {
            continue
        }

        if (([int]$regla.FileSystemRights -band [int]$Derechos) -ne 0)
        {
            "$($Elemento.FullName): $($regla.IdentityReference.Value) tiene $($regla.FileSystemRights)"
        }
    }
}

function Get-CarpetaConfiguracionLocal
{
    <#
    .SYNOPSIS
        Carpeta de la configuracion propia de esta PC: RETAIL_CONFIG_DIR si esta definida; si no, %ProgramData%\Retail.

    .DESCRIPTION
        Es la misma regla que ConfiguracionLocal.ObtenerCarpeta de la aplicacion (Retail.Infrastructure): si se cambia
        una, hay que cambiar la otra.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param()

    if (-not [string]::IsNullOrWhiteSpace($env:RETAIL_CONFIG_DIR))
    {
        return $env:RETAIL_CONFIG_DIR
    }

    return (Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) "Retail")
}

function Read-JsonSiExiste([string]$Archivo)
{
    if (-not (Test-Path -LiteralPath $Archivo -PathType Leaf))
    {
        return $null
    }

    return (Get-Content -LiteralPath $Archivo -Raw -Encoding UTF8 | ConvertFrom-Json)
}

function Read-ConfiguracionDeCli
{
    <#
    .SYNOPSIS
        Lee Instancia, BaseDeDatos, Directorio y Mantenimiento de la configuracion de la aplicacion instalada.

    .DESCRIPTION
        Combina, con la misma precedencia que la aplicacion (la ultima gana), el appsettings.json que acompana a
        Retail.Cli.exe y el appsettings.local.json de esta PC (%ProgramData%\Retail o RETAIL_CONFIG_DIR; ver
        Get-CarpetaConfiguracionLocal). Devuelve un objeto con esas cuatro propiedades; las que no figuran quedan en $null.
        El directorio sale con las variables de entorno expandidas, igual que en la aplicacion.

        Mantenimiento es ConnectionStrings:Mantenimiento (la conexion local con autenticacion de Windows de la PC servidor):
        si figura, la Instancia sale de ella, porque es la que tiene los permisos de administracion que usan los scripts.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$CarpetaCli,
        [string]$CarpetaLocal
    )

    if (-not $CarpetaLocal)
    {
        $CarpetaLocal = Get-CarpetaConfiguracionLocal
    }

    $configuracion = [pscustomobject]@{ Instancia = $null; BaseDeDatos = $null; Directorio = $null; Mantenimiento = $null }

    $instanciaPrincipal = $null
    $catalogoPrincipal = $null

    $archivos = @((Join-Path $CarpetaCli "appsettings.json"), (Join-Path $CarpetaLocal "appsettings.local.json"))
    foreach ($archivo in $archivos)
    {
        $json = Read-JsonSiExiste $archivo
        if ($null -eq $json)
        {
            continue
        }

        $conexiones = $json.PSObject.Properties["ConnectionStrings"]
        if ($conexiones -and $conexiones.Value)
        {
            if ($conexiones.Value.PSObject.Properties["DefaultConnection"])
            {
                $constructor = New-Object System.Data.SqlClient.SqlConnectionStringBuilder ([string]$conexiones.Value.DefaultConnection)
                if ($constructor.DataSource) { $instanciaPrincipal = $constructor.DataSource }
                if ($constructor.InitialCatalog) { $catalogoPrincipal = $constructor.InitialCatalog }
            }

            if ($conexiones.Value.PSObject.Properties["Mantenimiento"] -and $conexiones.Value.Mantenimiento)
            {
                $configuracion.Mantenimiento = [string]$conexiones.Value.Mantenimiento
            }
        }

        $respaldos = $json.PSObject.Properties["BackupSettings"]
        if ($respaldos -and $respaldos.Value.PSObject.Properties["Directorio"] -and $respaldos.Value.Directorio)
        {
            $configuracion.Directorio = [Environment]::ExpandEnvironmentVariables([string]$respaldos.Value.Directorio)
        }
    }

    $configuracion.Instancia = $instanciaPrincipal
    $configuracion.BaseDeDatos = $catalogoPrincipal

    if ($configuracion.Mantenimiento)
    {
        $mantenimiento = New-Object System.Data.SqlClient.SqlConnectionStringBuilder $configuracion.Mantenimiento
        if ($mantenimiento.DataSource) { $configuracion.Instancia = $mantenimiento.DataSource }
        if (-not $configuracion.BaseDeDatos -and $mantenimiento.InitialCatalog) { $configuracion.BaseDeDatos = $mantenimiento.InitialCatalog }
    }

    return $configuracion
}

function ConvertTo-TextoPlano
{
    <#
    .SYNOPSIS
        Convierte un SecureString en texto. Usar solo para pasarlo al instante a SQL Server o a DPAPI; nunca se imprime.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param([Parameter(Mandatory = $true)][System.Security.SecureString]$Segura)

    $puntero = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($Segura)
    try
    {
        return [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($puntero)
    }
    finally
    {
        [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($puntero)
    }
}

function Protect-PasswordSql
{
    <#
    .SYNOPSIS
        Cifra la contrasena del login de SQL Server con DPAPI (alcance de equipo) y la devuelve en base64.

    .DESCRIPTION
        CONTRATO CON LA APLICACION: usa exactamente los parametros de ProtectorCredencialSql (Retail.Infrastructure):
        ProtectedData.Protect(bytes UTF-8 de la contrasena, bytes UTF-8 de la entropia "Retail.POS.Sql", LocalMachine).
        Cualquier cuenta de ESTA PC la descifra; copiada a otra PC no sirve. Si se cambia algo aca, hay que cambiarlo alla.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param([Parameter(Mandatory = $true)][string]$Password)

    Add-Type -AssemblyName System.Security

    return [Convert]::ToBase64String([System.Security.Cryptography.ProtectedData]::Protect(
        [Text.Encoding]::UTF8.GetBytes($Password),
        [Text.Encoding]::UTF8.GetBytes("Retail.POS.Sql"),
        [System.Security.Cryptography.DataProtectionScope]::LocalMachine))
}

function ConvertFrom-JsonAHashtable
{
    <#
    .SYNOPSIS
        Convierte el resultado de ConvertFrom-Json (objetos y arreglos) en tablas hash ordenadas anidadas, que se pueden
        modificar y volver a serializar con ConvertTo-JsonLegible. Windows PowerShell 5.1 no tiene -AsHashtable.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][AllowNull()]$Objeto)

    if ($null -eq $Objeto)
    {
        return $null
    }

    if ($Objeto -is [System.Management.Automation.PSCustomObject])
    {
        $tabla = [ordered]@{}
        foreach ($propiedad in $Objeto.PSObject.Properties)
        {
            $tabla[$propiedad.Name] = ConvertFrom-JsonAHashtable $propiedad.Value
        }

        return $tabla
    }

    if ($Objeto -is [System.Collections.IEnumerable] -and $Objeto -isnot [string])
    {
        $lista = @()
        foreach ($elemento in $Objeto)
        {
            $lista += , (ConvertFrom-JsonAHashtable $elemento)
        }

        return , $lista
    }

    return $Objeto
}

function ConvertTo-JsonLegible
{
    <#
    .SYNOPSIS
        Serializa tablas hash anidadas, arreglos y valores simples a JSON con sangria de 2 espacios.

    .DESCRIPTION
        ConvertTo-Json de Windows PowerShell 5.1 sangra con 4 espacios, escapa comillas simples y signos como \u0027, y
        no se puede configurar. Los appsettings del proyecto usan 2 espacios y texto sin escapes innecesarios.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory = $true)][AllowNull()]$Valor,
        [int]$Nivel = 0
    )

    $sangria = "  " * $Nivel
    $sangriaHija = "  " * ($Nivel + 1)

    if ($null -eq $Valor)
    {
        return "null"
    }

    if ($Valor -is [System.Collections.IDictionary])
    {
        if ($Valor.Count -eq 0)
        {
            return "{}"
        }

        $lineas = foreach ($clave in $Valor.Keys)
        {
            "$sangriaHija$(ConvertTo-JsonLegible ([string]$clave) 0): $(ConvertTo-JsonLegible $Valor[$clave] ($Nivel + 1))"
        }

        return "{" + [Environment]::NewLine + ($lineas -join ("," + [Environment]::NewLine)) + [Environment]::NewLine + $sangria + "}"
    }

    if ($Valor -is [System.Collections.IEnumerable] -and $Valor -isnot [string])
    {
        $elementos = @($Valor)
        if ($elementos.Count -eq 0)
        {
            return "[]"
        }

        $lineas = foreach ($elemento in $elementos)
        {
            "$sangriaHija$(ConvertTo-JsonLegible $elemento ($Nivel + 1))"
        }

        return "[" + [Environment]::NewLine + ($lineas -join ("," + [Environment]::NewLine)) + [Environment]::NewLine + $sangria + "]"
    }

    if ($Valor -is [bool])
    {
        return $(if ($Valor) { "true" } else { "false" })
    }

    if ($Valor -is [string])
    {
        $texto = New-Object System.Text.StringBuilder
        [void]$texto.Append('"')
        foreach ($caracter in $Valor.ToCharArray())
        {
            switch ($caracter)
            {
                '"' { [void]$texto.Append('\"') }
                '\' { [void]$texto.Append('\\') }
                "`n" { [void]$texto.Append('\n') }
                "`r" { [void]$texto.Append('\r') }
                "`t" { [void]$texto.Append('\t') }
                default
                {
                    if ([int]$caracter -lt 32)
                    {
                        [void]$texto.Append(('\u{0:x4}' -f [int]$caracter))
                    }
                    else
                    {
                        [void]$texto.Append($caracter)
                    }
                }
            }
        }

        [void]$texto.Append('"')
        return $texto.ToString()
    }

    # Numeros: siempre con cultura invariante (sin coma decimal).
    return [string]::Format([System.Globalization.CultureInfo]::InvariantCulture, "{0}", $Valor)
}

function Test-InstanciaValida
{
    <#
    .SYNOPSIS
        Acepta solo nombres de instancia con letras, numeros y . _ - \ , : ( ): rechaza ; = comillas y espacios.

    .DESCRIPTION
        El valor se inserta en una cadena de conexion; sin esta validacion, "x;Initial Catalog=otra" cambiaria la
        conexion que usa el script (que corre como administrador).
    #>
    [CmdletBinding()]
    [OutputType([bool])]
    param([string]$Instancia)

    return [bool]($Instancia -match '^[A-Za-z0-9_.\-\\,:()]+$')
}

function Test-Administrador
{
    <#
    .SYNOPSIS
        Indica si la sesion actual de PowerShell se ejecuta como administrador de Windows.
    #>
    [CmdletBinding()]
    [OutputType([bool])]
    param()

    $identidad = [Security.Principal.WindowsIdentity]::GetCurrent()
    return ([Security.Principal.WindowsPrincipal]$identidad).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-DestinoDeActual
{
    <#
    .SYNOPSIS
        Devuelve la carpeta real a la que apunta el junction "actual" de la instalacion, o $null si no existe o no es un
        junction (instalacion sin convertir).

    .DESCRIPTION
        Formato de la instalacion convertida (Track 6.8, AU-3): <Raiz>\versiones\<version>\ (contenido completo del ZIP),
        <Raiz>\descargas\ y el junction <Raiz>\actual que apunta a la version vigente. Solo se acepta un destino que
        este dentro de <Raiz>\versiones: un junction que apuntara a otro lugar no es el formato de Retail POS.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param([Parameter(Mandatory = $true)][string]$Raiz)

    $actual = Join-Path $Raiz "actual"
    $elemento = Get-Item -LiteralPath $actual -Force -ErrorAction SilentlyContinue
    if (-not $elemento -or -not $elemento.PSIsContainer)
    {
        return $null
    }

    if (-not ($elemento.Attributes -band [System.IO.FileAttributes]::ReparsePoint))
    {
        return $null
    }

    $destino = @($elemento.Target) | Select-Object -First 1
    if ([string]::IsNullOrWhiteSpace($destino))
    {
        return $null
    }

    $destino = [System.IO.Path]::GetFullPath($destino).TrimEnd('\')
    $versiones = [System.IO.Path]::GetFullPath((Join-Path $Raiz "versiones")).TrimEnd('\') + "\"
    if (-not $destino.StartsWith($versiones, [StringComparison]::OrdinalIgnoreCase))
    {
        return $null
    }

    return $destino
}

function Get-EscrituraEnInstalacionConvertida
{
    <#
    .SYNOPSIS
        Igual que Get-EscrituraEnInstalacion, pero para el formato convertido: revisa la version vigente (el destino de
        "actual"), la carpeta "descargas" y todas las carpetas superiores (versiones, la raiz, Program Files, el disco).

    .DESCRIPTION
        No se revisa <Raiz> con -Recurse porque recorreria dos veces la version vigente (por su carpeta real y por el
        junction "actual"). Las carpetas superiores de la version cubren a "versiones" y a la raiz: quien pudiera
        renombrar "actual" o "versiones" necesita Eliminar o Eliminar subcarpetas y archivos sobre ellas, y eso se detecta.
        Las versiones anteriores y "descargas" las escribe solo la tarea SYSTEM; "descargas" se revisa porque ahi se guarda
        el ZIP antes de verificarlo.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory = $true)][string]$Raiz,
        [string[]]$CuentasExtra = @()
    )

    $destino = Get-DestinoDeActual $Raiz
    if (-not $destino)
    {
        throw "La instalacion '$Raiz' no esta convertida (falta el junction 'actual' dentro de 'versiones')."
    }

    Get-EscrituraEnInstalacion -Ruta $destino -CuentasExtra $CuentasExtra

    $descargas = Join-Path $Raiz "descargas"
    if (Test-Path -LiteralPath $descargas)
    {
        Get-EscrituraEnInstalacion -Ruta $descargas -CuentasExtra $CuentasExtra
    }
}

function Test-InstanciaLocal
{
    <#
    .SYNOPSIS
        Indica si el servidor SQL de una cadena de conexion es esta misma PC (".", "(local)", "localhost", 127.0.0.1 o el
        nombre del equipo, con o sin instancia o puerto).
    #>
    [CmdletBinding()]
    [OutputType([bool])]
    param([string]$Instancia)

    if ([string]::IsNullOrWhiteSpace($Instancia))
    {
        return $false
    }

    $equipo = $Instancia.Split('\')[0].Split(',')[0].Trim()
    return [bool]($equipo -in @(".", "(local)", "localhost", "127.0.0.1", $env:COMPUTERNAME))
}

function Invoke-ConsultaSql
{
    <#
    .SYNOPSIS
        Ejecuta una sentencia SQL con la autenticacion de Windows de quien corre el script (sin guardar contrasenas).
        Con -Escalar devuelve la primera columna de la primera fila.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Instancia,
        [Parameter(Mandatory = $true)][string]$Base,
        [Parameter(Mandatory = $true)][string]$Sql,
        [switch]$Escalar
    )

    $cadena = "Server=$Instancia;Database=$Base;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=15"
    $conexion = New-Object System.Data.SqlClient.SqlConnection $cadena
    try
    {
        $conexion.Open()
        $comando = $conexion.CreateCommand()
        $comando.CommandText = $Sql
        if ($Escalar)
        {
            return $comando.ExecuteScalar()
        }

        [void]$comando.ExecuteNonQuery()
    }
    finally
    {
        $conexion.Dispose()
    }
}

Export-ModuleMember -Function Test-Administrador, Get-DestinoDeActual, Get-EscrituraEnInstalacionConvertida, Test-InstanciaLocal, Invoke-ConsultaSql, Get-SidDeCuenta, Set-PermisoDeCarpeta, Get-EscrituraDeNoAdministradores, Get-EscrituraEnInstalacion, Get-CarpetaConfiguracionLocal, Read-ConfiguracionDeCli, Test-InstanciaValida, ConvertTo-TextoPlano, Protect-PasswordSql, ConvertFrom-JsonAHashtable, ConvertTo-JsonLegible
