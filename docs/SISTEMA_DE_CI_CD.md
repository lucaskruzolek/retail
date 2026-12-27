# Sistema de Integración y Entrega Continua CI/CD (Retail POS)

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Plataforma:** .NET 8 LTS | C# 12 | WPF (Windows) | GitHub Actions | Windows Runner  
**Propósito:** Manual técnico normativo y protocolo de contextualización rápida para **agentes de código (IA)** y desarrolladores. Define los pipelines automatizados de calidad, las directivas de compilación Release, el empaquetado de ejecutables auto-contenidos para mostrador y las compuertas de seguridad para la integración de código.

---

## 🏛️ Topología de Automatización y Pipelines

El sistema implementa dos pipelines desacoplados en **GitHub Actions** optimizados para operar con un monolito de escritorio en **WPF .NET 8**:

```mermaid
graph TD
    subgraph "1. Pipeline de Integración Continua (CI Rápido - ci.yml)"
        PR["Pull Request / Push a main"] --> CHK["actions/checkout@v4"]
        CHK --> SQLI["ci-sqlexpress.ps1 -Accion Iniciar\n(choco en segundo plano)"]
        SQLI --> SDK["actions/setup-dotnet@v4 (.NET 8.0.x)"]
        SDK --> CACHE["actions/cache@v4\n(~/.nuget/packages)"]
        CACHE --> RESTORE["dotnet restore Retail.sln"]
        RESTORE --> BUILD["dotnet build -c Release --no-restore\n(TreatWarningsAsErrors)"]
        BUILD --> SQLE["ci-sqlexpress.ps1 -Accion Esperar\n(instancia SQLEXPRESS)"]
        SQLE --> TEST["dotnet test -c Release --no-build\n(4 Suites xUnit / TRX Logger)"]
        TEST --> RES["resumir-pruebas.ps1\n(resumen + artefacto .trx)"]
        RES --> GATE["✅ Merge Autorizado"]
    end

    subgraph "2. Pipeline de Entrega Continua (CD / Release - release.yml)"
        TAG["Push Git Tag (v*)\n(ej: v1.0.0, v0.1.0-preview)"] --> SQLR["Instalar SQL Server Express\n(choco, instancia SQLEXPRESS)"]
        SQLR --> VAL["dotnet test -c Release"]
        VAL --> PUB["dotnet publish src/Retail.App/Retail.App.csproj\n(-r win-x64 --self-contained -p:PublishSingleFile=true)"]
        PUB --> PUBCLI["dotnet publish src/Retail.Cli/Retail.Cli.csproj\n(misma carpeta: administración de la base, RF-23)"]
        PUBCLI --> ZIP["Comprimir Retail-POS-win-x64.zip\n(Retail.App.exe + Retail.Cli.exe + appsettings.json\n+ restore-retail.ps1 + registrar-tarea-backup.ps1\n+ crear-login-aplicacion.ps1 + configurar-terminal.ps1\n+ RetailPermisos.psm1)"]
        ZIP --> GH["softprops/action-gh-release@v2\n(Publicar Release Oficial con Binario)"]
    end
```

---

## ⚖️ Las 5 Leyes Inviolables de CI/CD para Agentes de Código

### 1. Runner Obligatorio `windows-latest`
* **Directiva:** Todo workflow de GitHub Actions (`ci.yml` y `release.yml`) debe ejecutarse con `runs-on: windows-latest`.
* **Fundamento:** [`Retail.App`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Retail.App.csproj) utiliza WPF (`<UseWPF>true</UseWPF>` y target `net8.0-windows`). Un runner Linux (`ubuntu-latest`) carece de las APIs nativas de Windows Presentation Foundation y fallará la compilación.
* **Excepción:** `supabase.yml` corre en `ubuntu-latest`: solo ejecuta SQL y usa un contenedor de PostgreSQL, que los runners de Windows no admiten.

### 2. Cero Tolerancia a Advertencias (`TreatWarningsAsErrors`)
* **Directiva:** [`Directory.Build.props`](file:///c:/Users/lucas/Proyectos/retail/Directory.Build.props) impone `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` y `<Nullable>enable</Nullable>`.
* **Regla Agéntica:** Queda estrictamente prohibido suprimir advertencias mediante `#pragma warning disable` sin justificación documental y autorización explícita. Un solo warning aborta el pipeline y bloquea el merge.

### 3. Distribución Auto-Contenida para Mostrador (*Self-Contained Single-File*)
* **Directiva:** El entregable final debe ser un binario único auto-contenido para Windows x64 (`win-x64`).
* **Fundamento:** La máquina física de la librería no debe requerir la instalación previa del SDK ni del runtime de .NET 8. El binario debe incluir el runtime, bibliotecas WPF y dependencias en un único archivo ejecutable (`Retail.App.exe`).

### 4. Inviolabilidad de la Rama `main` y Revisión Cruzada
* **Directiva:** Está prohibido realizar `git push` directo a `main`.
* **Regla:** Todo cambio se integra mediante Pull Request desde una rama temática (`feat/`, `fix/`, `refactor/`), requiriendo:
  1. El check de CI en verde (`build-and-test`).
  2. Aprobación obligatoria del compañero (100% Peer Review entre Lucas y Pablo).

### 5. Ejecución Previa del *Inner Loop* Local
* **Directiva:** Antes de solicitar revisión de código o considerar finalizada una tarea, el agente o desarrollador debe ejecutar localmente el bucle de verificación estricto.

---

## ⚙️ Especificación Técnica de los Workflows

### 0. SQL Server Express en los runners (ci.yml y release.yml)
Las pruebas de integración de `Retail.Infrastructure.IntegrationTests` necesitan un SQL Server real. Ambos workflows incluyen, antes de `dotnet test`, el paso **"Instalar SQL Server Express (instancia SQLEXPRESS)"** (`shell: powershell`):
1. Si el servicio `MSSQL$SQLEXPRESS` no existe en la imagen del runner, lo instala con `choco install sql-server-express -y --no-progress` (instancia por defecto `SQLEXPRESS`; el usuario del runner es administrador local y, por tanto, `sysadmin`).
2. Inicia el servicio y espera a que quede `Running`.
3. Reintenta hasta 12 veces (10 s entre intentos) abrir una conexión a `master`; si no lo logra, el job falla.

El paso de tests declara explícitamente `env: RETAIL_TEST_SQLSERVER: .\SQLEXPRESS`, la variable que lee `ServidorDePruebas` (ver `docs/SISTEMA_DE_PERSISTENCIA.md`). **Costo esperado:** la instalación suma aproximadamente de 3 a 8 minutos por corrida a la primera ejecución del runner (la descarga y el setup dominan); por eso el objetivo de "< 2 min" del pipeline rápido pasa a ser una meta del build+tests sin contar la instalación del motor.

### 0.1 Empaquetado del sidecar fiscal (ci.yml y release.yml)
El sidecar fiscal ([`src/Retail.Sidecar/`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Sidecar/), `@tonisoft/sidecar`, Node + `@arcasdk/core`) es un microservicio propio cuya copia adaptada vive en este repositorio (PA-01, que revisa FE-01) y que la aplicación lanza sola (FE-24). Para que el ZIP lo traiga listo, ambos workflows hacen lo siguiente:
1. **`actions/setup-node@v4` con Node `22.21.1`** (versión exacta, con caché de npm sobre `package-lock.json`). Es la versión del `target` `node22` del script `bundle`.
2. **`npm ci` + `npm run bundle`** en `src/Retail.Sidecar`. `npm ci` instala exactamente lo que fija el `package-lock.json` (versiones y hashes) y falla si el lockfile y el `package.json` no coinciden; `bundle` (esbuild) genera un único `dist/sidecar.bundle.js` con todas las dependencias adentro, por lo que el equipo del comercio **no necesita `node_modules` ni instalar Node**. En `ci.yml` este paso solo verifica que compila; en `release.yml` su resultado se empaqueta.
3. **Solo en `release.yml`**, el paso "Incluir el sidecar fiscal" arma la carpeta `sidecar/` del paquete: `sidecar.bundle.js`, `node.exe` y `LICENSE-node.txt` (la licencia de Node.js, si el runner la trae). `node.exe` se toma del propio runner (`(Get-Command node).Source`), que `setup-node` acaba de fijar en `22.21.1`: es un ejecutable portable de un solo archivo, de la misma versión con la que se compiló el bundle, y evita descargar y verificar aparte un zip de nodejs.org.

* **Contenido adicional del ZIP:** `sidecar\node.exe`, `sidecar\sidecar.bundle.js`. Coinciden con los valores por defecto de `ArcaSettings:RutaNode` y `ArcaSettings:RutaSidecar` (rutas relativas a la carpeta de la aplicación).
* **El `.gitignore` de `src/Retail.Sidecar/`** excluye `node_modules/` y `dist/`: ni las dependencias ni el bundle se versionan, siempre se generan en el workflow. Sí se versiona `package-lock.json`.
* **Actualizar `@arcasdk/core` u otra dependencia** exige regenerar el lockfile (`npm install` en `src/Retail.Sidecar`) y versionarlo. El sidecar se modifica en este repositorio (PA-01): al cambiarlo se sube la versión en `package.json`, se regenera `package-lock.json` con `npm install` y se verifica `npm run bundle` (CI ya lo hace).
* **Prueba local:** `cd src/Retail.Sidecar; npm ci; npm run bundle` y verificar con `PORT=8099 node dist/sidecar.bundle.js` que `GET http://127.0.0.1:8099/health` responde `200`.
* **Qué hace la App con el paquete:** al iniciar, si `UseMockArca` es `false` y `/health` no responde, lanza `sidecar\node.exe sidecar\sidecar.bundle.js` oculto en el puerto de `ArcaSettings:BaseUrl`, y lo detiene al salir (solo si lo lanzó ella). Detalle del uso: [`guia-facturacion-arca.md`](file:///c:/Users/lucas/Proyectos/retail/docs/guia-facturacion-arca.md).

### 1. Workflow de CI: `.github/workflows/ci.yml`
* **Ubicación:** [`.github/workflows/ci.yml`](file:///c:/Users/lucas/Proyectos/retail/.github/workflows/ci.yml)
* **Disparadores:**
  * `pull_request` sobre `main`.
  * `push` sobre `main`.
  * `workflow_dispatch` (manual).
* **Pasos Canónicos:**
  ```yaml
  - name: Checkout del Repositorio
    uses: actions/checkout@v4

  - name: Iniciar la instalacion de SQL Server Express en segundo plano
    shell: powershell
    run: ./scripts/ci-sqlexpress.ps1 -Accion Iniciar

  - name: Instalar SDK .NET 8
    uses: actions/setup-dotnet@v4
    with:
      dotnet-version: '8.0.x'

  - name: Cache de paquetes NuGet
    uses: actions/cache@v4
    with:
      path: ~/.nuget/packages
      key: nuget-${{ runner.os }}-${{ hashFiles('**/*.csproj', 'Directory.Build.props') }}

  - name: Restaurar Dependencias
    run: dotnet restore Retail.sln

  - name: Compilar Solución en Release
    run: dotnet build Retail.sln --configuration Release --no-restore --nologo

  - name: Esperar a SQL Server Express
    shell: powershell
    run: ./scripts/ci-sqlexpress.ps1 -Accion Esperar

  - name: Ejecutar Pruebas Automatizadas
    run: dotnet test Retail.sln --configuration Release --no-build --nologo --logger trx --results-directory ./artifacts/test-results

  - name: Resumir resultados (y subir los .trx como artefacto "resultados-pruebas")
    if: ${{ !cancelled() }}
    shell: powershell
    run: ./scripts/resumir-pruebas.ps1 -Directorio ./artifacts/test-results
  ```

> **Por qué así:** la instalación de SQL Server Express (2–3 min) no depende de la compilación y ahora corre en paralelo con ella. La caché de NuGet evita descargar los paquetes en cada ejecución. Las pruebas ya no usan `--verbosity normal`, que listaba una línea por prueba (1,5 MB de log): la consola muestra solo los fallos, el resumen queda en la página de la ejecución y los `.trx` se adjuntan como artefacto.

> **Sin compuerta de formato:** `dotnet format --verify-no-changes` se quitó del CI. Sus verificaciones `style` y `analyzers` ya las hace `dotnet build` (`EnforceCodeStyleInBuild` + `TreatWarningsAsErrors`), y la de espaciado no justificaba una segunda compilación de 80–120 s. Antes del commit, `dotnet format whitespace Retail.sln` deja el espaciado conforme a `.editorconfig` (Ley 7).

### 1.1 Migraciones de Supabase: `.github/workflows/supabase.yml`
En cada PR que toca `supabase/`, aplica todas las migraciones sobre un PostgreSQL 17 vacío y corre `supabase/tests/permisos_y_reportes.sql`. No usa secretos ni se conecta al proyecto real; la aplicación en `main` la hace la integración de Supabase con GitHub (ver [`SINCRONIZACION_NUBE.md`](SINCRONIZACION_NUBE.md)).

### 2. Workflow de CD y Publicación: `.github/workflows/release.yml`
* **Ubicación:** [`.github/workflows/release.yml`](file:///c:/Users/lucas/Proyectos/retail/.github/workflows/release.yml)
* **Disparadores:**
  * `push` de etiquetas Git que cumplan el patrón `v*` (ej. `v1.0.0`, `v0.1.0-preview`).
  * `workflow_dispatch` (manual).
* **Permisos:** `contents: write` (para publicar releases y assets descargables).
* **Comando Canónico de Publicación:**
  ```powershell
  dotnet publish src/Retail.App/Retail.App.csproj `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    --output ./publish/Retail-POS
  ```
  El paso siguiente publica `src/Retail.Cli/Retail.Cli.csproj` con los mismos parámetros y la **misma carpeta de salida**.
* **Contenido del Paquete ZIP (`Retail-POS-win-x64.zip`):**
  * `Retail.App.exe` (Binario compilado auto-contenido).
  * `Retail.Cli.exe` (Herramienta de administración de la base: `migrar`, `inicializar`, `datos-demo`, `historial-demo`, `backup`, `restaurar`, `estado`, `cifrar-password`). La aplicación ya no migra al arrancar, así que sin este ejecutable una instalación nueva no podría crear su base.
  * `appsettings.json` (Configuración de base de datos local y endpoint fiscal). Es un único archivo: `Retail.Cli` lo enlaza desde `Retail.App` en su `.csproj`.
  * **La configuración propia de cada PC nunca viaja en el ZIP (Track 6.7, MT-7):** lo que es de una PC (cadena de conexión a la red, contraseña cifrada del login SQL, conexión de mantenimiento) vive en `%ProgramData%\Retail\appsettings.local.json` (o en `RETAIL_CONFIG_DIR`), fuera de la carpeta de la aplicación. El `appsettings.json` del ZIP solo trae valores por defecto y se pisa en cada actualización; el archivo local se carga después de él y antes de las variables de entorno. El workflow no debe empaquetar ni generar nunca un `appsettings.local.json`. Detalle en [`SISTEMA_DE_PERSISTENCIA.md`](file:///c:/Users/lucas/Proyectos/retail/docs/SISTEMA_DE_PERSISTENCIA.md).
  * `restore-retail.ps1` (Recuperación ante desastres, R-2): envoltorio de `Retail.Cli restaurar <ruta.bak>`. Busca `Retail.Cli.exe` en su misma carpeta, por eso el workflow lo copia junto a los ejecutables.
  * `registrar-tarea-backup.ps1` (Copia automática, Fase 7): se ejecuta una vez como administrador en la PC de la librería; registra la tarea programada diaria de `Retail.Cli.exe backup`. También busca `Retail.Cli.exe` en su misma carpeta, e importa `RetailPermisos.psm1` (funciones de permisos y de lectura de configuración), que el workflow copia junto a él. Registra la tarea (que corre como `SYSTEM`) contra el `Retail.Cli.exe` de la carpeta donde se descomprimió el ZIP como administrador (por defecto `C:\Program Files\Retail POS`), sin copias aparte, y se niega a continuar si esa carpeta o alguna superior es modificable por usuarios sin privilegios. **Solo corre en la PC servidor** (Track 6.7): lo primero que hace es comparar el equipo del motor con la PC actual y se detiene en una terminal.
  * `crear-login-aplicacion.ps1` (Track 6.7, MT-10): se ejecuta **una vez, en la PC servidor**, como administrador. Activa la autenticación mixta de SQL Server si hace falta y crea el login `retail_app` con permisos mínimos (`db_datareader`, `db_datawriter` y `EXECUTE` sobre `dbo`; nada de `db_owner`, `db_ddladmin` ni copias). Pide la contraseña sin mostrarla. Importa `RetailPermisos.psm1`.
  * `configurar-terminal.ps1` (Track 6.7, MT-7): se ejecuta **en cada PC** (terminales y servidor), como administrador. Escribe `%ProgramData%\Retail\appsettings.local.json` (conexión al servidor con `retail_app`, contraseña cifrada con DPAPI de equipo, URL fiscal y, en el servidor con `-ConexionMantenimiento`, la conexión de mantenimiento) y da *Modificar* a *Usuarios* solo sobre esa carpeta. No registra tareas. El archivo local lo crea cada instalación: el ZIP nunca lo trae. Importa `RetailPermisos.psm1`. Guía para quien instala: [`INSTALACION_MULTITERMINAL.md`](file:///c:/Users/lucas/Proyectos/retail/docs/INSTALACION_MULTITERMINAL.md).
  * `registrar-tarea-actualizacion.ps1` (Track 6.8): se ejecuta una vez en cada PC, como administrador; registra la tarea programada `SYSTEM` que ejecuta `Retail.Cli actualizar` (en el servidor, además, le da `db_owner` solo sobre la base Retail, AU-13, y `ALTER ANY DATABASE`, AU-22).
  * `convertir-instalacion.ps1` (Track 6.8): se ejecuta una vez por PC para pasar una instalación de carpeta plana a la estructura `versiones\<n>` + enlace `actual` (AU-3).

---

## 📡 Publicación de actualizaciones (Track 6.8)

Cada etiqueta `v*` no solo crea la release de GitHub: también publica la versión en un bucket de Cloudflare R2 desde el cual las PC del comercio se actualizan solas (AU-1, AU-4). Toda la criptografía vive en [`scripts/generar-manifiesto-actualizacion.ps1`](file:///c:/Users/lucas/Proyectos/retail/scripts/generar-manifiesto-actualizacion.ps1), que el workflow invoca y que también se puede correr en una PC local con una clave temporal (es herramienta del workflow: **no viaja en el ZIP**).

### Qué sube cada workflow y en qué orden

| Workflow | Disparador | Qué sube | Dónde |
| :--- | :--- | :--- | :--- |
| `release.yml` | Etiqueta `v*` | 1) `Retail-POS-win-x64.zip` 2) `manifiesto.json.sig` 3) `manifiesto.json` | `paquetes/<version>/…` y `canales/piloto/…` |
| `promover-version.yml` | Manual (`version`) | Copia, byte a byte, la firma y el manifiesto del canal piloto | `canales/estable/…` |

* **Versión:** `release.yml` toma la versión de la etiqueta (`v1.3.0` → `-p:Version=1.3.0` en los dos `dotnet publish`, AU-14). Con `workflow_dispatch` no hay etiqueta: se conserva la de `Directory.Build.props` y no se publica nada en el bucket.
* **Manifiesto:** JSON UTF-8 sin BOM con `version`, `publicado`, `paquete`, `sha256`, `tamanoBytes`, `ultimaMigracion` (la última migración EF compilada, leída de `src/Retail.Infrastructure/Persistence/Migrations`) y `notas`. Se firma con ECDSA P-256 / SHA-256 sobre los bytes exactos del archivo (formato IEEE P1363, 64 bytes) y el workflow verifica la firma con la clave pública derivada de la misma clave privada **antes** de subir nada.
* **Por qué ZIP, firma y manifiesto, en ese orden:** el manifiesto es lo que las PC miran para decidir si hay una versión nueva; subirlo último garantiza que cuando aparece, el ZIP que referencia ya está completo. Entre subir la firma y subir el manifiesto hay una ventana de segundos en la que no coinciden: la PC verifica la firma, la rechaza y reintenta en su próxima ejecución (cada hora), ya con ambos al día. El ZIP lleva `Cache-Control: public, max-age=31536000, immutable`; firma y manifiesto, `public, max-age=3600`.
* **Caché de Cloudflare y purga (AU-17):** el dominio `retail.nostos.com.ar` tiene una regla de caché propia ("Retail - canales de actualización") que guarda `/canales/*` en el borde **1 h**, ignora el `Cache-Control` del objeto y **no guarda errores** (4xx y 5xx con TTL 0). Así, a R2 solo llegan unas pocas lecturas por hora, sin importar cuántas PC consulten (el plan gratuito limita las lecturas). Para que una versión nueva se vea al instante, cada workflow **purga en una sola llamada** las dos URL del canal (manifiesto y firma) con `POST /zones/{zone_id}/purge_cache` y `files`. **Nunca** `purge_everything`: la zona `nostos.com.ar` la comparten otras apps en producción. Si faltan los datos de la purga o la llamada falla, el workflow emite un `::warning::` y sigue: la versión aparece igual al vencer la hora, y un par manifiesto/firma desfasado lo rechaza la verificación de firma.
* **Cliente:** el agente (`FuenteActualizacionesR2`) no fuerza `no-cache` y envía `User-Agent: Retail-Actualizador/<versión>`, porque la zona tiene activos Browser Integrity Check y Bot Fight Mode.
* **Inmutabilidad:** antes de subir, el workflow consulta `aws s3api head-object` y **falla si `paquetes/<version>/` ya existe**: una versión publicada nunca se reescribe (para corregir algo se publica una versión nueva).
* **La release de GitHub nunca depende de R2:** si falta algún secreto o la variable, los pasos de publicación se omiten con un `::notice::`. El paso de R2 corre después de crear la release; `manifiesto.json` se adjunta también a la release para auditar qué se publicó.

### Secretos y variable (Settings → Secrets and variables → Actions)

| Nombre | Tipo | Contenido |
| :--- | :--- | :--- |
| `R2_ACCOUNT_ID` | Secreto | Id de cuenta de Cloudflare (arma el endpoint `https://<id>.r2.cloudflarestorage.com`). |
| `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY` | Secretos | Token de R2 con escritura **acotado a ese único bucket** (AU-12). |
| `FIRMA_ACTUALIZACIONES_PEM` | Secreto | Clave **privada** ECDSA P-256 en PEM PKCS#8. |
| `R2_BUCKET` | Variable del repositorio | Nombre del bucket. |
| `CLOUDFLARE_PURGE_TOKEN` | Secreto | Token de API **propio**, con un único permiso: *Zone › Cache Purge › Purge* sobre `nostos.com.ar`. No es el acceso del MCP. Cloudflare no limita un token a un subdominio, por eso los workflows purgan por URL. |
| `CLOUDFLARE_ZONE_ID` | Secreto | Id de la zona `nostos.com.ar`. |
| `ACTUALIZACIONES_URL_BASE` | Variable del repositorio | `https://retail.nostos.com.ar/`, el mismo valor que `Actualizaciones:UrlBase` de las PC. |

### Generar el par de claves (una sola vez, con PowerShell 7)

```powershell
$k = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$k.ExportPkcs8PrivateKeyPem()        # -> secreto FIRMA_ACTUALIZACIONES_PEM
$k.ExportSubjectPublicKeyInfoPem()   # -> src/Retail.Infrastructure/Actualizaciones/clave-publica-actualizaciones.pem
```

* La **privada** se pega como secreto de GitHub y **nunca se versiona** ni se deja en un archivo del repositorio; después de cargarla se borra de la terminal y del portapapeles.
* La **pública** se versiona en `src/Retail.Infrastructure/Actualizaciones/clave-publica-actualizaciones.pem` y se compila dentro de `Retail.Cli`: las PC verifican con ella cada manifiesto.

### Promover a estable

1. Probar la versión en el canal `piloto` (PC de desarrollo).
2. Actions → **Promover version a estable** → *Run workflow* → `version` (ej. `1.3.0`, sin la `v`).
3. El workflow descarga el manifiesto y la firma de `piloto`, **falla si la versión no coincide con la pedida**, y los copia sin modificarlos a `canales/estable/`. No recompila ni vuelve a firmar (AU-6). Solo necesita `contents: read`.

### Rotación de clave (plan §5)

Se documenta, no se automatiza: ante el robo de la clave privada se genera un par nuevo, se publica una versión que incluye la clave pública nueva y acepta las dos durante una transición, y recién entonces se reemplaza el secreto `FIRMA_ACTUALIZACIONES_PEM`. Mientras tanto no se publican versiones firmadas con la clave comprometida.

---

## 🛠️ Comandos Canónicos de CLI para Agentes

### Bucle de Verificación Local (*Inner Loop*)
Validación integral, para el cierre de una etapa o de un módulo completo. Antes de un PR alcanza con la verificación selectiva por rutas del diff descrita en `AGENTS.md` (§ Bucle de Verificación, "Previo a un PR"): la suite completa la corre `ci.yml` en cada PR.

```powershell
# 1. Compilación estricta en Release
dotnet build Retail.sln --configuration Release

# 2. Pruebas completas sobre binarios Release, con resumen breve (detalle en artifacts/test-results/)
powershell -ExecutionPolicy Bypass -File scripts/probar.ps1 -Suites Todo -Configuracion Release -SinCompilar
```

Durante el desarrollo, `powershell -ExecutionPolicy Bypass -File scripts/probar.ps1` (sin parámetros) elige las suites según el diff, con la tabla de `AGENTS.md`.

### Prueba de Publicación Local (Simulación de Empaquetado Release)
Para verificar que el binario auto-contenido empaqueta correctamente sin errores de enlace:

```powershell
dotnet publish src/Retail.App/Retail.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o ./publish/test
dotnet publish src/Retail.Cli/Retail.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish/test
./publish/test/Retail.Cli.exe estado
```

### Publicación de una Nueva Versión (Git Tagging)
Cuando se concluye una etapa del Roadmap y se aprueba el merge a `main`:

```powershell
git checkout main
git pull origin main
git tag -a v0.1.0-preview -m "Release v0.1.0-preview: Cimientos, Scaffolding y Pipeline CI/CD"
git push origin v0.1.0-preview
```

---

## 🔍 Diagnóstico y Resolución de Fallos Comunes en CI

| Síntoma en CI | Causa Raíz | Solución para el Agente |
| :--- | :--- | :--- |
| `error CS8618: Non-nullable property...` | Advertencia de nulabilidad tratada como error por `Directory.Build.props`. | Inicializar con valor por defecto, marcar con `?` o usar `= null!;` si es inicializado por EF Core. |
| Fallo en tests de `Retail.App.UnitTests` | Pruebas de UI invocadas fuera del hilo STA. | Asegurarse de usar decoradores de hilo STA en xUnit o aislar la lógica del Dispatcher. |
| Tests de integración fallan con `A network-related or instance-specific error` | El paso de instalación de SQL Server Express no corrió o la instancia no se llama `SQLEXPRESS`. | Verificar el paso "Instalar SQL Server Express" y que `RETAIL_TEST_SQLSERVER` apunte a la instancia real. |
| Runner Linux falla con error de SDK WPF | El workflow especifica `runs-on: ubuntu-latest`. | Cambiar inmediatamente a `runs-on: windows-latest` en el archivo `.yml`. |
| `release.yml` avisa "Publicacion de actualizaciones omitida" | Falta algún secreto de R2, `FIRMA_ACTUALIZACIONES_PEM` o la variable `R2_BUCKET`. La release de GitHub sale igual. | Cargarlos en Settings → Secrets and variables → Actions y volver a publicar con una versión nueva (o relanzar el job de la etiqueta). |
| `release.yml` o la promoción avisan "No se purgo la cache de Cloudflare" o "Fallo la purga" | Falta `CLOUDFLARE_PURGE_TOKEN`, `CLOUDFLARE_ZONE_ID` o `ACTUALIZACIONES_URL_BASE`, o el token no tiene *Cache Purge*. La versión ya está en R2. | Las PC la ven en ≤ 1 h. Corregir el secreto para la próxima publicación. |
| `curl -sI https://retail.nostos.com.ar/canales/estable/manifiesto.json` devuelve `cf-cache-status: DYNAMIC` | La regla de caché de Retail no se aplica (desactivada, borrada o con otra expresión). | Revisar Caching → Cache Rules en la zona; cada consulta llega a R2 mientras tanto. |
| El agente registra 403 al consultar el manifiesto | Browser Integrity Check o Bot Fight Mode de la zona desafiaron al cliente. | Confirmar que la versión envía `User-Agent: Retail-Actualizador/…`; si persiste, regla de configuración que apague Browser Integrity Check **solo** para `retail.nostos.com.ar` (plan §12.5). |
| `El paquete paquetes/<version>/… ya existe` | La versión ya está en el bucket y es inmutable. | Publicar una versión nueva; nunca borrar ni pisar la del bucket. |
| `La firma generada no verifica` o `ImportFromPem` falla | `FIRMA_ACTUALIZACIONES_PEM` truncada, con otro formato (no PKCS#8) o no es P-256. | Regenerar el par con los comandos de la sección de actualizaciones y recargar el secreto. |
| `promover-version.yml`: "El canal piloto tiene la version X" | Se pidió promover una versión que ya no es la de piloto. | Promover la que figura en piloto o publicar de nuevo en piloto primero. |
