# Instrucciones y Barandillas para Agentes de Código (AGENTS.md)

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Plataforma:** .NET 8 LTS | C# 12 | WPF (Windows) | Entity Framework Core 8 | SQL Server Express (desarrollo, pruebas y producción)  
**Arquitectura:** Clean Desktop Monolith con DDD (Domain-Driven Design) y MVVM  
**Criterio general:** código riguroso, fuertemente tipado y sin atajos técnicos.

---

## 🎯 Carga de Contexto Bajo Demanda

Leer solo lo que la tarea necesita:

* **Ubicar código:** [`docs/MAPA_DEL_PROYECTO.md`](docs/MAPA_DEL_PROYECTO.md) es un índice muy grande: **no leerlo completo**. Buscar en él el término o el requisito (`RF-xx`) con grep y leer solo las líneas que correspondan, o buscar directamente en el código.
* **Etapa o módulo del Roadmap:** leer solo su archivo en `docs/roadmap/` (`etapa-N-*.md`), no el Roadmap maestro.
* **Requisitos:** consultar solo la sección pertinente de [`docs/ERS - Libreria POS.md`](docs/ERS%20-%20Libreria%20POS.md).
* **Manuales técnicos según la capa afectada** (buscar la sección pertinente):

| Si la tarea toca... | Consultar |
| :--- | :--- |
| Vistas, estilos, teclas F1-F12 o controles en `Retail.App` | [`docs/SISTEMA_DE_DISENO.md`](docs/SISTEMA_DE_DISENO.md) y [`StyleGalleryView.xaml`](src/Retail.App/Views/Dev/StyleGalleryView.xaml) |
| Entidades, repositorios, Fluent API o transacciones | [`docs/SISTEMA_DE_PERSISTENCIA.md`](docs/SISTEMA_DE_PERSISTENCIA.md); [`docs/DER.mmd`](docs/DER.mmd) solo si cambian tablas o claves foráneas |
| Logs o captura de excepciones no controladas | [`docs/SISTEMA_DE_LOGGING.md`](docs/SISTEMA_DE_LOGGING.md) |
| Workflows, empaquetado o publicación de versiones | [`docs/SISTEMA_DE_CI_CD.md`](docs/SISTEMA_DE_CI_CD.md) |

---

## ⚖️ Las 10 Leyes Inviolables de la Arquitectura

### 1. Regla de Dependencia Estricta (Clean Architecture)
* La jerarquía de dependencias es unidireccional y está forzada por el compilador:
  $$\text{Retail.App} \longrightarrow \text{Retail.Application} \longleftarrow \text{Retail.Infrastructure}$$
  $$\text{Retail.Application} \longrightarrow \text{Retail.Domain}$$
* `Retail.Domain` **no tiene dependencias externas** (ni NuGet, ni EF Core, ni WPF).
* `Retail.Application` solo depende de `Domain`, `FluentValidation` y abstracciones de DI.
* `Retail.App` (UI) jamás interactúa con `RetailDbContext` ni ejecuta consultas a la base de datos. Toda operación pasa por ViewModels que invocan servicios de `Retail.Application`.

### 2. Patrones Tácticos DDD y Raíces de Agregado
* **Solo las Raíces de Agregado (`IAggregateRoot`) tienen Repositorio:**  
  La persistencia se restringe a `IRepository<T> where T : BaseEntity, IAggregateRoot`.
* **Prohibición de Repositorios para Entidades Internas:**  
  Está estrictamente prohibido crear repositorios como `DetalleVentaRepository` o `PagoVentaRepository`. Las entidades secundarias se manipulan exclusivamente a través de los métodos de su raíz (`Venta.AgregarItem(...)`, `Venta.ImputarPago(...)`).

### 3. Borrado Lógico Obligatorio (*Soft Delete*)
* En sistemas comerciales y de facturación fiscal, el borrado físico (`DELETE FROM ...`) está prohibido.
* Toda entidad hereda de [`BaseEntity`](src/Retail.Domain/Common/BaseEntity.cs). Para dar de baja, se invoca `entity.MarkAsDeleted()`. Entity Framework Core filtra automáticamente estos registros mediante *Global Query Filters* (`HasQueryFilter(e => !e.IsDeleted)`).

### 4. Responsividad de UI y Dispatcher de WPF
* Ninguna operación de base de datos, lectura de archivos Excel o comunicación HTTP con `arcasdk` debe ejecutarse en el hilo principal de la interfaz (`UI Dispatcher`).
* Utilizar siempre llamadas asíncronas (`async/await`) y delegar tareas pesadas a `Task.Run` para garantizar la fluidez de mostrador ($< 15\text{ ms}$).

### 5. Cero Tolerancia a Advertencias (`TreatWarningsAsErrors`)
* El archivo [`Directory.Build.props`](Directory.Build.props) impone `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` y `<Nullable>enable</Nullable>`.
* Código con variables nulas no gestionadas, advertencias del compilador o `using` innecesarios provocará el fallo inmediato de la compilación.

### 6. Aislamiento de Hardware y Facturación Fiscal (Mocks)
* Para pruebas y desarrollo local, no asumas la existencia física de una impresora térmica ni certificados fiscales de AFIP/ARCA:
  * Utilizar `FileDebugTicketPrinterService` para verificar la salida de tickets de texto.
  * Mantener `"UseMockArca": true` en [`appsettings.json`](src/Retail.App/appsettings.json) para simular la obtención de CAE.

### 7. Estilo y Convenciones de Código (.editorconfig)
* Estilo de llaves **Allman** (llaves en nueva línea).
* Indentación de **4 espacios** en C# y XAML; **2 espacios** en JSON y YAML.
* Nomenclatura BDD para pruebas unitarias: `Metodo_Condicion_ResultadoEsperado` (permitido mediante exención en `Directory.Build.props`).

### 8. Optimización de Persistencia y Delegación al Motor Relacional (Push-down to SQL)
* **Evaluación en Servidor:** Las consultas de búsqueda, filtrado, ordenamiento y agregación deben componerse sobre `IQueryable` para ejecutarse en SQL Server. Queda estrictamente prohibido materializar tablas en memoria con `.ToList()` prematuro para luego filtrar con LINQ to Objects en el cliente.
* **Proyecciones y No-Tracking:** Para consultas de solo lectura en grillas y catálogos, utilizar siempre `.AsNoTracking()` y proyectar directamente a DTOs (`.Select(x => new ...)`), evitando el overhead del Change Tracker de EF Core y manteniendo la RAM $\le 300\text{ MB}$ (`RNF-03`).
* **Traducción Nativa de Funciones:** Utilizar funciones traducibles de EF Core (`EF.Functions.Like`, cotejos de intercalación *collation* insensibles a tildes/mayúsculas) y agregaciones nativas (`SumAsync`, `CountAsync`) antes que implementar comparaciones de texto o cálculos de balance en C#.
* **Frontera Inviolable con el Dominio (CQRS / DDD):** Esta optimización aplica exclusivamente a la capa de persistencia y consultas (lado Lectura). La lógica mutacional de negocio, recálculo de precios por markup, descuento de stock e invariantes de estado pertenecen con exclusividad a las Raíces de Agregado en `Retail.Domain`. Queda prohibido trasladar reglas de negocio a *Stored Procedures*, *Triggers* o funciones escalares de base de datos.

### 9. Fidelidad Estética y Sistema de Diseño (Windows 11 Fluent + Retail)
* Antes de crear, modificar o maquetar cualquier vista, ventana o diálogo XAML en `Retail.App`, el agente debe consultar obligatoriamente [`docs/SISTEMA_DE_DISENO.md`](docs/SISTEMA_DE_DISENO.md) y [`StyleGalleryView.xaml`](src/Retail.App/Views/Dev/StyleGalleryView.xaml) como living styleguide de referencia.
* Queda terminantemente prohibido implementar interfaces sin respetar los contratos visuales, tokens semánticos, tipografía dual (`Segoe UI Variable` para la interfaz general y para importes con números tabulares —`FontFamilyNumeric` + `Typography.NumeralAlignment="Tabular"`—, y `Cascadia Code` para códigos) y componentes de mostrador allí especificados.
* **Aduana de Recursos XAML Obligatoria:** Ante cualquier creación o modificación de archivos `.xaml`, el agente debe ejecutar `powershell -ExecutionPolicy Bypass -File scripts/audit-xaml.ps1`. Queda terminantemente prohibido entregar vistas con claves `{StaticResource}` o `{DynamicResource}` inexistentes en [`src/Retail.App/Styles/`](src/Retail.App/Styles/).
* **Pruebas de Humo STA para Vistas y Modales:** Todo nuevo `UserControl` o `FluentWindow` debe contar obligatoriamente con una prueba de instanciación en hilo STA dentro de [`tests/Retail.App.UnitTests/AppSmokeTests.cs`](tests/Retail.App.UnitTests/AppSmokeTests.cs) que invoque `Measure()`, `Arrange()` y `UpdateLayout()` para garantizar que el motor BAML de WPF resuelva el 100% de los recursos visuales antes del tiempo de ejecución.
* **Bucle de capturas obligatorio:** Tras crear o modificar vistas, diálogos o estilos XAML, el agente debe regenerar las capturas con `dotnet test tests/Retail.App.UnitTests --filter "Category=Snapshot"` y revisar los PNG resultantes en `artifacts/snapshots/Light/` y `artifacts/snapshots/Dark/` antes de entregar. Toda nueva página de listado o diálogo suma además su prueba de captura en [`VistaSnapshotTests.cs`](tests/Retail.App.UnitTests/Snapshots/VistaSnapshotTests.cs), con datos de ejemplo en [`DatosDeMuestra.cs`](tests/Retail.App.UnitTests/Snapshots/DatosDeMuestra.cs).

### 10. Shell, Ciclos de Vida DI y Archivos Compartidos
* [`MainWindow`](src/Retail.App/MainWindow.xaml.cs) y los orquestadores globales se registran como `Singleton`. Prohibido pasarlos a `Transient` o `Scoped` para resolver dependencias secundarias o eludir validaciones de inyección.
* Las páginas se conectan mediante `INavigationService`: prohibido agregar dependencias de un submódulo al constructor de `MainWindow`.
* [`App.xaml.cs`](src/Retail.App/App.xaml.cs), [`MainWindow.xaml`](src/Retail.App/MainWindow.xaml) y la configuración de DI son zonas compartidas: hacer cambios mínimos y compatibles con las demás ramas.

---

## 🧘 Principio de Simplicidad Pragmática y Código Esencial (Adaptación Ponytail)

Para evitar la sobreingeniería, el código muerto y las alucinaciones de boilerplate, todo agente debe regirse por la siguiente disciplina de desarrollo:

### 1. La Escalera de Decisión (Detente en el primer peldaño que resuelva el problema)
1. **¿Es necesario construirlo? (YAGNI):** No implementes requerimientos futuros ni features no solicitadas en la ERS o el Roadmap actual.
2. **¿Ya existe en este codebase?:** Reutiliza helpers, diccionarios XAML, contratos, validadores y excepciones existentes. No dupliques lógica.
3. **¿La biblioteca estándar de .NET 8 / C# 12 ya lo resuelve?:** Usa capacidades nativas del lenguaje y runtime (records, pattern matching, collection expressions, LINQ optimizado) antes de inventar utilidades custom.
4. **¿Una dependencia ya instalada lo cubre?:** Aprovecha al máximo `CommunityToolkit.Mvvm` (source generators), `FluentValidation`, `MiniExcel` y `BCrypt.Net-Next`. Prohibido escribir boilerplate que estas librerías resuelven automáticamente.
5. **Solo entonces:** Escribe el mínimo código limpio, robusto y fuertemente tipado que resuelva la tarea.

### 2. Corrección en la Causa Raíz (*Root Cause, Not Symptom*)
* Un reporte de bug describe un síntoma. Rastrea todos los llamadores de la función o método afectado y corrige la causa compartida en la raíz (en la entidad de dominio o en el servicio de aplicación).
* Colocar un parche superficial en un único ViewModel o manejador de evento deja a los demás llamadores con el bug latente e introduce inconsistencias en el sistema.

### 3. Reglas Antiproliferación de Código
* **Cero abstracciones no solicitadas:** No crees interfaces, fábricas o capas intermedias no requeridas explícitamente por la arquitectura.
* **Cero dependencias nuevas:** Prohibido agregar paquetes NuGet sin justificación y aprobación previa.
* **Cero boilerplate innecesario:** Prefiere soluciones directas y predecibles (*Boring over clever*).
* **Menor diff funcional posible:** La solución más concisa y correcta que resuelva el problema de raíz. Un cambio apresurado en el lugar incorrecto es un segundo bug.

### 4. Lo No Negociable
* **Entendimiento previo:** Lee la tarea y recorre el flujo completo de punta a punta antes de escribir código.
* **Validación en fronteras:** Validación estricta en la capa de aplicación con `FluentValidation`.
* **Cero atajos técnicos:** Queda prohibido recortar esquinas con soluciones precarias (como bloqueos globales, escaneos $O(n^2)$ o heurísticas frágiles).
* **Integridad de Capas y Archivos:** "Menor diff" jamás significa colapsar las capas de Clean Architecture o amontonar clases en un solo archivo. Cada responsabilidad se ubica en su propio archivo conforme a [`docs/MAPA_DEL_PROYECTO.md`](docs/MAPA_DEL_PROYECTO.md).
* **Testing Formal con xUnit:** Todo código no trivial debe estar respaldado por pruebas unitarias o de integración en xUnit (`Retail.*.UnitTests`), con FluentAssertions y nomenclatura BDD (`Metodo_Condicion_ResultadoEsperado`). No se admiten scripts ad-hoc ni asserts informales.
* **Claridad:** Código legible, auto-documentado y respetando el estilo Allman de `.editorconfig`. No sacrifiques legibilidad por compactar código en líneas únicas (*one-liners*) incomprensibles.

---

## 🔄 Bucle de Verificación Inteligente (*Inner Loop* del Agente)

El bucle de verificación técnica no debe ejecutarse a ciegas. Su aplicación queda sujeta al siguiente criterio de **discreción inteligente**:

### 1. Condiciones de Disparo y Excepciones
* **Aplica Exclusivamente a Código Compilable:** Se ejecuta únicamente cuando la tarea involucre modificaciones en archivos de código fuente C# (`.cs`), interfaces XAML (`.xaml`), configuraciones de proyecto (`.csproj`) o directivas de compilación (`Directory.Build.props`, `.editorconfig`).
* **Exención Estricta (No ejecutar bucle):** Quedan **estrictamente exceptuados** cambios que solo involucren archivos de documentación (`.md`), diagramas Mermaid (`.mmd`), control de versiones (`.gitignore`) o tareas meramente analíticas, explicativas y de planificación. En estos casos, **está prohibido disparar compilaciones y suites de tests innecesarias**.

### 2. Discreción de Alcance (Ciclo Focalizado vs. Verificación Completa)
* **Durante el desarrollo iterativo (Ciclo Rápido):** Si se modifica un componente aislado (por ejemplo, una entidad en `Retail.Domain` o un servicio en `Retail.Application`), el agente tiene discreción para ejecutar únicamente la suite de tests correspondiente (ej. `dotnet test tests/Retail.Domain.UnitTests/`) para obtener feedback inmediato sin demoras.
* **Previo a un PR (Verificación Selectiva Local):** La suite completa corre siempre en CI (`ci.yml`) en cada PR a `main`, así que localmente se corre solo lo que el cambio puede romper. Las suites se eligen por las rutas del diff (`git diff --name-only origin/main...HEAD`), sin leer los tests: la carpeta y el namespace de cada test reflejan la capa y el área que prueba.

**Cómo correrlas:** `powershell -ExecutionPolicy Bypass -File scripts/probar.ps1` aplica esta tabla sola (lee el diff contra `origin/main` más los cambios sin commitear), compila una vez, corre los proyectos en paralelo y muestra **solo un resumen**: una línea por proyecto y, por cada fallo, el nombre, las primeras líneas del mensaje y la línea del test. Con `-Suites Dominio,Aplicacion` (o `App`, `Snapshots`, `Integracion`, `Backups`, `Rendimiento`, `Todo`) se eligen a mano. El detalle queda en `artifacts/test-results/<fecha-hora>/` (`.log` y `.trx` por proyecto).

| Si el diff toca... | Suite de `probar.ps1` (equivale a ejecutar además de compilar) | Tiempo aprox. |
| :--- | :--- | :--- |
| Cualquier `.cs`/`.xaml`/`.csproj` | `Dominio` y `Aplicacion`: `dotnet test tests/Retail.Domain.UnitTests` y `tests/Retail.Application.UnitTests` | < 30 s |
| `src/Retail.App/` | `App`: `dotnet test tests/Retail.App.UnitTests --filter "Category!=Snapshot"` (+ `audit-xaml.ps1` si hay `.xaml`) | ≈ 1 min |
| Un `.xaml`, `src/Retail.App/Styles/` o las pruebas de `Snapshots/` | `Snapshots`: `dotnet test tests/Retail.App.UnitTests --filter "Category=Snapshot"` (Ley 9) | ≈ 1 min |
| `src/Retail.Domain/`, `src/Retail.Application/` o `src/Retail.Infrastructure/` | `Integracion`: `dotnet test tests/Retail.Infrastructure.IntegrationTests --filter "FullyQualifiedName!~IntegrationTests.Backups&Category!=Rendimiento"` | ≈ 2 min |
| Cualquier carpeta `Backups/`, `Persistence/Migrations/` o `scripts/registrar-tarea-backup.ps1` | `Backups`: `dotnet test tests/Retail.Infrastructure.IntegrationTests --filter "FullyQualifiedName~IntegrationTests.Backups"` | ≈ 3 min |
| El importador de planillas (`Importacion*`, `ExcelCatalogParser`) | `Rendimiento`: `dotnet test tests/Retail.Infrastructure.IntegrationTests --filter "Category=Rendimiento"` | ≈ 1 min |

* **Lectura de resultados (cuidar la ventana de contexto):** nunca correr pruebas con `--verbosity normal` ni volcar logs completos: listan una línea por prueba (≈ 270 KB solo la suite de Aplicación; 1,5 MB el log de CI). Usar `probar.ps1`, o `scripts/resumir-pruebas.ps1 -Directorio <carpeta con .trx>` sobre una corrida propia con `--logger trx`. Para un fallo en CI, `gh run view <id> --log-failed` ya es breve, y el resumen y los `.trx` están en la página de la ejecución (artefacto `resultados-pruebas`).

* **Cierre de Etapa o Hito Completo (Verificación Release):** Al dar por concluida una etapa del Roadmap (ej. Etapa 0.6, Etapa 1.1) o implementar un módulo completo, el agente debe ejecutar la validación integral:

```powershell
# 0. Auditoría estática de recursos XAML (si se crearon o modificaron vistas/modales/estilos)
powershell -ExecutionPolicy Bypass -File scripts/audit-xaml.ps1

# 1. Compilación en Release con cero advertencias
dotnet build Retail.sln --configuration Release

# 2. Ejecución de la suite completa de pruebas unitarias e integración (incluye tests de humo STA y capturas), con resumen
powershell -ExecutionPolicy Bypass -File scripts/probar.ps1 -Suites Todo -Configuracion Release -SinCompilar
```

> [!NOTE]
> `dotnet format --verify-no-changes` ya no es una compuerta (ni local ni en CI): sus verificaciones de estilo (`style`) y de analizadores (`analyzers`) las repite la compilación con `EnforceCodeStyleInBuild` y `TreatWarningsAsErrors`, y la de espaciado (`whitespace`) costaba una segunda compilación (80–120 s en CI) para algo que no cambia el comportamiento. La Ley 7 se sigue respetando: los archivos nuevos o generados (por ejemplo, migraciones de EF Core) se formatean con `dotnet format whitespace Retail.sln` antes del commit.

### 3. Cambios de Tablas y Copia en la Nube
Toda migración de EF Core que cambie tablas o columnas lleva, en el mismo PR, una **nueva** migración en `supabase/migrations/` (falla `TablaDeLaCopiaTests` si falta). Al hacer merge se aplica sobre la base real, mientras las PC siguen con la versión anterior; por eso:
* **Solo cambios compatibles:** columnas nuevas opcionales o con valor por defecto. Borrar, renombrar o volver obligatoria una columna se hace en una versión posterior, cuando todas las PC ya no usen la anterior.
* **Nunca editar una migración que ya llegó a `main`:** Supabase no la vuelve a aplicar. Se corrige con otra.
* **Tablas nuevas:** RLS y permisos explícitos para `agente` (sin datos personales) y `retail_sync`, con su caso en `supabase/tests/permisos_y_reportes.sql`.

### 4. Sincronización Obligatoria del Mapa Semántico
Si la tarea agregó, renombró o eliminó archivos estructurales (entidades, enumeraciones, excepciones de dominio, contratos de interfaz, DTOs, vistas XAML o flujos de CI/CD), el agente **debe actualizar [`docs/MAPA_DEL_PROYECTO.md`](docs/MAPA_DEL_PROYECTO.md)** antes de responder al usuario. Cada entrada nueva es **una sola línea corta** (enlace y responsabilidad, máximo 200 caracteres); el detalle va en el código o en el documento del módulo. Al tocar una entrada existente, no alargarla.

> [!CAUTION]
> En verificaciones de código compilable, si cualquiera de los comandos devuelve un código de salida distinto de `0`, o si se omitió la actualización de [`docs/MAPA_DEL_PROYECTO.md`](docs/MAPA_DEL_PROYECTO.md) ante cambios estructurales, la tarea **no está terminada**. El agente debe corregir los errores antes de notificar al usuario.
