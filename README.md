# Retail

Sistema de escritorio para administrar una librería: ventas de mostrador, presupuestos, listas, stock, pedidos y compras a distribuidores, clientes con cuenta corriente, caja y gastos, facturación electrónica ARCA, seguimiento del monotributo, reportes, importación de listas de precios en Excel y copias de seguridad de la base. Funciona en una o varias cajas, se actualiza solo y puede mantener una copia de la base en la nube. Está pensado para el personal de mostrador y para el gerente del comercio.

Es un proyecto académico de cátedra. El código sigue Clean Architecture, DDD y MVVM, y está escrito para poder explicarse y defenderse.

## Stack

| Componente | Tecnología |
| :--- | :--- |
| Lenguaje y runtime | C# 12, .NET 8 LTS |
| Interfaz | WPF, MVVM con CommunityToolkit.Mvvm 8.3.2, WPF-UI 4.0.0 |
| Persistencia | Entity Framework Core 8.0.11, SQL Server Express |
| Validación | FluentValidation 11.11.0 |
| Planillas de proveedores | MiniExcel 1.34.2 |
| Reportes, PDF y QR | LiveChartsCore 2.0.5, QuestPDF 2026.9.1, QRCoder 1.6.0 |
| Facturación electrónica | Servicio fiscal local en Node.js 22 con `@arcasdk/core` |
| Copia en la nube | Supabase (PostgreSQL) |
| Contraseñas | BCrypt.Net-Next 4.0.3 |
| Logs | Serilog 4.2.0 |
| Pruebas | xUnit, FluentAssertions, NSubstitute |

## Puesta en marcha

Requisitos: Windows 10 u 11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) y SQL Server Express.

```powershell
winget install Microsoft.SQLServer.2022.Express
```

**1. Clonar el repositorio.**

```bash
git clone https://github.com/lucaskruzolek/retail.git
cd retail
```

**2. Revisar la cadena de conexión.** `src/Retail.App/appsettings.json` apunta a `Server=.;Database=RetailDb;Trusted_Connection=True;...`, es decir, a la instancia por defecto de SQL Server de tu equipo. El instalador de SQL Server Express, en cambio, crea por defecto una instancia con nombre, `.\SQLEXPRESS`. En ese caso no hace falta editar el archivo: la configuración también lee variables de entorno, y `ConnectionStrings__DefaultConnection` tiene prioridad sobre la del archivo. Para dejarla fija en tu usuario de Windows (y abrir una consola nueva después):

```powershell
[Environment]::SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Server=.\SQLEXPRESS;Database=RetailDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true", "User")
```

Para una sola sesión alcanza con `$env:ConnectionStrings__DefaultConnection = "..."`.

**3. Crear la base.** La aplicación no crea ni modifica la base al arrancar: eso lo hace `Retail.Cli`.

```bash
dotnet run --project src/Retail.Cli -- migrar        # crea la base y aplica las migraciones
dotnet run --project src/Retail.Cli -- inicializar   # crea el primer Gerente (pide usuario, email y contraseña)
dotnet run --project src/Retail.Cli -- cargar-diccionarios   # taxonomía y diccionarios de clasificación
dotnet run --project src/Retail.Cli -- datos-demo    # opcional: proveedor, categorías y marcas de ejemplo
```

`dotnet run --project src/Retail.Cli -- estado` informa si la base está al día. Repetí `migrar` después de cada `git pull` que traiga migraciones nuevas.

**4. Ejecutar la aplicación.**

```bash
dotnet run --project src/Retail.App/Retail.App.csproj
```

No hay usuarios ni contraseñas por defecto. Ingresá con el Gerente que creaste en el paso 3; las demás cuentas se crean desde el módulo Usuarios.

Para el desarrollo, `appsettings.json` ya trae `"UseMockArca": true`: no hacen falta certificados fiscales ni Node.js. Para emitir contra ARCA, ver la [guía de facturación](docs/guia-facturacion-arca.md). Los tickets todavía no salen por impresora térmica: se escriben como texto en la carpeta `debug-tickets`.

### Tests

```bash
dotnet test Retail.sln
```

La suite completa corre en el CI de cada Pull Request. En local alcanza con correr las suites que toca tu cambio: la tabla está en [AGENTS.md](AGENTS.md), sección «Bucle de Verificación». Los tests de integración usan SQL Server Express (`.\SQLEXPRESS`, u otra instancia indicada en la variable `RETAIL_TEST_SQLSERVER`).

### Scripts útiles

Se ejecutan desde la raíz del repositorio con `powershell -ExecutionPolicy Bypass -File scripts\<nombre>.ps1`.

| Script | Para qué sirve |
| :--- | :--- |
| `probar.ps1` | Compila y corre las suites que toca tu cambio, con un resumen breve. |
| `iniciar-demo.ps1` | Abre la aplicación contra la base `RetailDemo`, sin tocar `RetailDb`. Con `-Preparar` la crea con 6 meses de operación simulada; con `-Migrar` le aplica las migraciones pendientes sin tocar sus datos. |
| `registrar-tarea-backup.ps1` | Registra la tarea programada diaria de copia de seguridad (`Retail.Cli backup`). Requiere administrador y la instalación publicada. |
| `configurar-terminal.ps1` | Conecta una PC a la base en red (servidor o terminal). |
| `convertir-instalacion.ps1` y `registrar-tarea-actualizacion.ps1` | Preparan las actualizaciones automáticas en una instalación publicada. |
| `registrar-tarea-sincronizacion.ps1` | Programa la copia en la nube cada 5 minutos, solo en la PC servidor. |
| `restore-retail.ps1` | Restaura la base desde una copia `.bak` (envoltorio de `Retail.Cli restaurar`). |
| `audit-xaml.ps1` | Verifica que los recursos `{StaticResource}` y `{DynamicResource}` de las vistas existan. Hay que correrlo al tocar XAML. |
| `generar-manual-pdf.ps1` | Regenera el PDF del manual de usuario a partir de `docs/MANUAL_DE_USUARIO.md` (requiere Node.js y Edge). |

## Estructura de la solución

```mermaid
graph LR
    App[Retail.App] --> Application[Retail.Application]
    Cli[Retail.Cli] --> Application
    Infra[Retail.Infrastructure] --> Application
    App --> Infra
    Cli --> Infra
    Application --> Domain[Retail.Domain]
```

| Proyecto | Responsabilidad |
| :--- | :--- |
| `src/Retail.Domain` | Entidades, raíces de agregado y reglas de negocio. Sin dependencias externas. |
| `src/Retail.Application` | Casos de uso, DTOs, contratos (interfaces) y validadores. |
| `src/Retail.Infrastructure` | EF Core, repositorios, migraciones, importación de Excel, respaldos y seguridad. |
| `src/Retail.App` | Interfaz WPF: vistas, ViewModels, estilos y arranque. Nunca toca el `DbContext`. |
| `src/Retail.Cli` | Línea de comandos para migrar, inicializar, respaldar, restaurar, actualizar y sincronizar (`Retail.Cli ayuda`). |
| `src/Retail.Sidecar` | Servicio fiscal en Node.js que la aplicación lanza sola para facturar con ARCA. No forma parte de `Retail.sln`. |
| `supabase/` | Esquema, permisos y pruebas de la copia en la nube. |
| `ml/` | Scripts de exploración para la clasificación del catálogo. No van a producción. |
| `tests/` | Pruebas de Dominio, Aplicación, Infraestructura (integración) y App (humo y capturas). Ver [tests/README.md](tests/README.md). |

La dependencia siempre apunta hacia el Dominio, y el compilador lo hace cumplir.

## Documentación

Toda la documentación técnica (arquitectura, persistencia, diseño de interfaz, logging, CI/CD, flujos y guía de defensa) está reunida en el portal para desarrolladores: abrí [`wiki/index.html`](wiki/index.html) con doble clic en el navegador. Accesos directos:

* [Especificación de requisitos (ERS)](<docs/ERS - Libreria POS.md>)
* [Mapa del proyecto](docs/MAPA_DEL_PROYECTO.md)
* [Manual de usuario](docs/MANUAL_DE_USUARIO.md)
* [Instalación en red (varias cajas)](docs/INSTALACION_MULTITERMINAL.md)
* [Facturación electrónica con ARCA](docs/guia-facturacion-arca.md)
* [Sincronización con la nube](docs/SINCRONIZACION_NUBE.md)
* [Roadmap de implementación](<docs/Roadmap de Implementacion.md>)
* [AGENTS.md](AGENTS.md): reglas de arquitectura y convenciones de código

## Cómo contribuir

* Trabajá en una rama propia y abrí un Pull Request a `main`. El otro autor lo revisa antes del merge.
* El CI corre en cada Pull Request: compilación en Release y tests.
* Las advertencias del compilador son errores (`TreatWarningsAsErrors`). Antes de subir, corré `dotnet format whitespace Retail.sln` para dejar el espaciado conforme a `.editorconfig`.
* Estilo Allman (llaves en línea nueva), 4 espacios en C# y XAML, 2 en JSON y YAML. Los archivos usan finales de línea CRLF.
* Si agregás, renombrás o borrás archivos estructurales, actualizá `docs/MAPA_DEL_PROYECTO.md`.

## Autores

* Lucas Kruzolek ([@lucaskruzolek](https://github.com/lucaskruzolek))
* Pablo Fernandez ([@PabloCF2001](https://github.com/PabloCF2001))

Repositorio: <https://github.com/lucaskruzolek/retail>. Para reportar un problema: [issues](https://github.com/lucaskruzolek/retail/issues).
