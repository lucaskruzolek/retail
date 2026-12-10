<#
.SYNOPSIS
    Genera y firma el manifiesto de actualizacion (Track 6.8, AU-4) de un paquete ZIP de Retail POS.

.DESCRIPTION
    Lo invoca release.yml en cada etiqueta v*, y se puede probar igual en una PC local con una clave temporal.
    Produce dos archivos en -Salida:
      manifiesto.json      JSON UTF-8 SIN BOM, camelCase, con version, publicado, paquete, sha256, tamanoBytes,
                           ultimaMigracion y notas.
      manifiesto.json.sig  Firma ECDSA P-256 / SHA-256, formato IEEE P1363 (r||s, 64 bytes), sobre los BYTES EXACTOS
                           de manifiesto.json. Por eso el archivo se escribe una sola vez y se firma tal cual.
    Antes de terminar verifica la firma con la clave publica derivada de la misma clave privada: si algo estuviera
    mal (clave truncada, formato equivocado) el workflow falla aca y no despues de subir nada al bucket.

    La clave privada (PEM PKCS#8) llega por la variable de entorno FIRMA_ACTUALIZACIONES_PEM (el secreto de GitHub):
    asi nunca aparece en la linea de comandos ni en el log.

.PARAMETER Version
    Version sin la "v" (1.3.0).
.PARAMETER Zip
    Ruta del Retail-POS-win-x64.zip ya generado.
.PARAMETER Repositorio
    "usuario/repositorio" de GitHub, para el enlace de las notas.
.PARAMETER CarpetaMigraciones
    Carpeta con las migraciones de EF (para leer cual es la ultima compilada en esta version).
.PARAMETER Salida
    Carpeta donde se escriben manifiesto.json y manifiesto.json.sig.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Zip,
    [Parameter(Mandatory)][string]$Repositorio,
    [string]$CarpetaMigraciones = 'src/Retail.Infrastructure/Persistence/Migrations',
    [Parameter(Mandatory)][string]$Salida
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Zip)) { throw "No existe el paquete: $Zip" }
if ([string]::IsNullOrWhiteSpace($env:FIRMA_ACTUALIZACIONES_PEM)) { throw 'Falta la variable de entorno FIRMA_ACTUALIZACIONES_PEM.' }
if ($Version -notmatch '^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$') { throw "Version invalida (se esperaba 1.3.0, sin la 'v'): $Version" }

# Ultima migracion compilada: nombre sin extension del ultimo archivo "<14 digitos>_<Nombre>.cs", sin los
# *.Designer.cs ni el snapshot. El orden por nombre es el cronologico (el prefijo es la marca de tiempo).
$migracion = Get-ChildItem -LiteralPath $CarpetaMigraciones -Filter '*.cs' |
    Where-Object { $_.Name -match '^\d{14}_.+\.cs$' -and $_.Name -notlike '*.Designer.cs' } |
    Sort-Object Name |
    Select-Object -Last 1
if ($null -eq $migracion) { throw "No se encontro ninguna migracion en $CarpetaMigraciones" }

$archivoZip = Get-Item -LiteralPath $Zip
$sha256 = (Get-FileHash -LiteralPath $Zip -Algorithm SHA256).Hash.ToLowerInvariant()

$manifiesto = [ordered]@{
    version         = $Version
    publicado       = [DateTime]::UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
    paquete         = "paquetes/$Version/Retail-POS-win-x64.zip"
    sha256          = $sha256
    tamanoBytes     = [long]$archivoZip.Length
    ultimaMigracion = [IO.Path]::GetFileNameWithoutExtension($migracion.Name)
    notas           = "Version $Version. Novedades: https://github.com/$Repositorio/releases/tag/v$Version"
}

New-Item -ItemType Directory -Force -Path $Salida | Out-Null
$rutaManifiesto = Join-Path (Resolve-Path -LiteralPath $Salida) 'manifiesto.json'
$rutaFirma = "$rutaManifiesto.sig"

# UTF-8 sin BOM (el constructor con $false). Set-Content/Out-File de Windows PowerShell 5.1 agregarian BOM.
$bytesManifiesto = (New-Object System.Text.UTF8Encoding($false)).GetBytes(($manifiesto | ConvertTo-Json))
[IO.File]::WriteAllBytes($rutaManifiesto, $bytesManifiesto)

# Clave privada: PEM PKCS#8. ImportFromPem existe desde .NET 5 (pwsh 7 del runner). El respaldo por CNG es solo para
# poder probar el script en Windows PowerShell 5.1 y tambien firma en formato P1363.
$ecdsa = [System.Security.Cryptography.ECDsa]::Create()
if ($ecdsa.GetType().GetMethod('ImportFromPem')) {
    $ecdsa.ImportFromPem($env:FIRMA_ACTUALIZACIONES_PEM)
}
else {
    $base64 = ($env:FIRMA_ACTUALIZACIONES_PEM -replace '-----[^-]+-----', '') -replace '\s', ''
    $cng = [System.Security.Cryptography.CngKey]::Import([Convert]::FromBase64String($base64), [System.Security.Cryptography.CngKeyBlobFormat]::Pkcs8PrivateBlob)
    $ecdsa = New-Object System.Security.Cryptography.ECDsaCng($cng)
}
if ($ecdsa.KeySize -ne 256) { throw "La clave de firma debe ser ECDSA P-256 (256 bits); la recibida tiene $($ecdsa.KeySize)." }

$firma = $ecdsa.SignData($bytesManifiesto, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
if ($firma.Length -ne 64) { throw "La firma P1363 de P-256 debe medir 64 bytes y mide $($firma.Length)." }
[IO.File]::WriteAllBytes($rutaFirma, $firma)

# Verificacion temprana con la clave publica derivada de la misma clave privada, sobre los bytes que quedaron en disco.
$publica = [System.Security.Cryptography.ECDsa]::Create($ecdsa.ExportParameters($false))
$valida = $publica.VerifyData([IO.File]::ReadAllBytes($rutaManifiesto), [IO.File]::ReadAllBytes($rutaFirma), [System.Security.Cryptography.HashAlgorithmName]::SHA256)
if (-not $valida) { throw 'La firma generada no verifica con la clave publica derivada. No se publica nada.' }

Write-Host "Manifiesto firmado: version $Version, migracion $($manifiesto.ultimaMigracion), sha256 $sha256."
