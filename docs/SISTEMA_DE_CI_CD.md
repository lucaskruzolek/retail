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
        CHK --> SDK["actions/setup-dotnet@v4 (.NET 8.0.x)"]
        SDK --> RESTORE["dotnet restore Retail.sln"]
        RESTORE --> BUILD["dotnet build -c Release --no-restore\n(TreatWarningsAsErrors)"]
        BUILD --> SQL["Instalar SQL Server Express\n(choco, instancia SQLEXPRESS)"]
        SQL --> TEST["dotnet test -c Release --no-build\n(4 Suites xUnit / TRX Logger)"]
        TEST --> FORMAT["dotnet format --verify-no-changes\n(Linter .editorconfig)"]
        FORMAT --> GATE["✅ Merge Autorizado"]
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

  - name: Instalar SDK .NET 8
    uses: actions/setup-dotnet@v4
    with:
      dotnet-version: '8.0.x'

  - name: Restaurar Dependencias
    run: dotnet restore Retail.sln

  - name: Compilar Solución en Release
    run: dotnet build Retail.sln --configuration Release --no-restore

  - name: Ejecutar Pruebas Automatizadas
    run: dotnet test Retail.sln --configuration Release --no-build --verbosity normal --logger "trx;LogFileName=test_results.trx"

  - name: Validar Formato y Estilo (.editorconfig)
    run: dotnet format Retail.sln --verify-no-changes
  ```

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

---

## 🛠️ Comandos Canónicos de CLI para Agentes

### Bucle de Verificación Local (*Inner Loop*)
Validación integral, para el cierre de una etapa o de un módulo completo. Antes de un PR alcanza con la verificación selectiva por rutas del diff descrita en `AGENTS.md` (§ Bucle de Verificación, "Previo a un PR"): la suite completa la corre `ci.yml` en cada PR.

```powershell
# 1. Compilación estricta en Release
dotnet build Retail.sln --configuration Release

# 2. Pruebas completas sobre binarios Release
dotnet test Retail.sln --configuration Release --no-build

# 3. Verificación de reglas de estilo (.editorconfig)
dotnet format Retail.sln --verify-no-changes
```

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
| `dotnet format --verify-no-changes failed` | Discrepancia de llaves Allman o espacios frente a `.editorconfig`. | Ejecutar `dotnet format Retail.sln` localmente y commitear los ajustes de estilo. |
| Fallo en tests de `Retail.App.UnitTests` | Pruebas de UI invocadas fuera del hilo STA. | Asegurarse de usar decoradores de hilo STA en xUnit o aislar la lógica del Dispatcher. |
| Tests de integración fallan con `A network-related or instance-specific error` | El paso de instalación de SQL Server Express no corrió o la instancia no se llama `SQLEXPRESS`. | Verificar el paso "Instalar SQL Server Express" y que `RETAIL_TEST_SQLSERVER` apunte a la instancia real. |
| Runner Linux falla con error de SDK WPF | El workflow especifica `runs-on: ubuntu-latest`. | Cambiar inmediatamente a `runs-on: windows-latest` en el archivo `.yml`. |
