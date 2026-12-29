# Sistema de Persistencia e Infraestructura de Base de Datos (Retail POS)

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Plataforma:** .NET 8 LTS | C# 12 | Entity Framework Core 8.0.11 | SQL Server Express  
**Propósito:** Guía técnica normativa y protocolo de contextualización rápida para **agentes de código (IA)** y desarrolladores. Define cómo se modelan las entidades bajo DDD, cómo se configuran las migraciones relacionales, cómo se ejecutan transacciones atómicas seguras y cómo se optimizan las consultas para no degradar la operación de mostrador.

---

## 🏛️ Topología y Separación de Responsabilidades

El sistema implementa una arquitectura desacoplada de persistencia basada en **Clean Architecture**, **Domain-Driven Design (DDD)** y **segregación pragmática de lecturas/escrituras (CQRS-lite)**:

```mermaid
graph TD
    subgraph "Capa de Presentación (Retail.App)"
        VM["ViewModels (MVVM)\n(PosViewModel, ArticulosViewModel)"]
    end

    subgraph "Capa de Aplicación (Retail.Application - Contratos)"
        IREPO["IRepository<T>\nwhere T : BaseEntity, IAggregateRoot"]
        IUOW["IUnitOfWork\n(Transacciones Atómicas ACID)"]
        IDBCONTEXT["IRetailDbContext\n(Abstracción de Persistencia)"]
        DTOS["DTOs Planos\n(CrearVentaDto, ArticuloListadoDto)"]
        
        VM -->|"Invoca servicios con"| DTOS
    end

    subgraph "Capa de Dominio (Retail.Domain - Pureza Absoluta)"
        BASE_ENT["BaseEntity\n(Id, Auditoría, MarkAsDeleted)"]
        AGG_ROOT["IAggregateRoot\n(Límite de Consistencia)"]
        ENTITIES["Entidades del Negocio (19)\n(Venta, Articulo, TurnoCaja, etc.)"]
        
        ENTITIES --> BASE_ENT
        ENTITIES -.->|"Implementan"| AGG_ROOT
    end

    subgraph "Capa de Infraestructura (Retail.Infrastructure)"
        DBCONTEXT["RetailDbContext\n(Change Tracker + Soft Delete Filter)"]
        REPO_IMPL["Repository<T>\n(Implementación Genérica EF Core 8)"]
        UOW_IMPL["UnitOfWork\n(Control Transaccional)"]
        FLUENT["19 Configuraciones Fluent API\n(Indexes, Precision, Column Names)"]
        SEED["DbInitializer\n(Semillero Idempotente)"]
        MIGRATIONS["EF Core Migrations\n(InitialCreate + Snapshot)"]
        
        REPO_IMPL --> DBCONTEXT
        UOW_IMPL --> DBCONTEXT
        DBCONTEXT --> FLUENT
    end

    subgraph "Motor de Base de Datos"
        SQLEXPRESS["SQL Server Express\n(Server=.\\SQLEXPRESS;Database=RetailDb)"]
        DBCONTEXT -->|"TCP / Memoria compartida"| SQLEXPRESS
    end

    IREPO -.->|"Implementado por"| REPO_IMPL
    IUOW -.->|"Implementado por"| UOW_IMPL
    IDBCONTEXT -.->|"Implementado por"| DBCONTEXT
    VM -.->|"PROHIBIDO acceder a"| DBCONTEXT
```

> [!IMPORTANT]
> **Regla de Oro para Agentes de Código:**  
> 1. `Retail.App` (UI) **jamás inyecta ni interactúa directamente con `RetailDbContext`**. Toda operación pasa por servicios de `Retail.Application`.
> 2. `Retail.Domain` no contiene ninguna referencia a Entity Framework Core, SQL Server ni paquetes NuGet externos.

---

## ⚖️ Las 9 Leyes Inviolables de Persistencia para Agentes

### 1. Persistencia Restringida a Raíces de Agregado (`IAggregateRoot`)
* **Queda estrictamente prohibido** crear interfaces o clases de repositorio para entidades internas o secundarias (ejemplo: `IDetalleVentaRepository`, `PagoVentaRepository`, `MovimientoCajaRepository`).
* **Regla:** Solo las entidades marcadas formalmente con [`IAggregateRoot`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Common/IAggregateRoot.cs) tienen repositorio:
  ```csharp
  public interface IRepository<T> where T : BaseEntity, IAggregateRoot
  ```
* Las entidades hijas se manipulan **exclusivamente a través de los métodos de negocio de su raíz** (`Venta.AgregarItem(...)`, `TurnoCaja.RegistrarMovimiento(...)`) y se persisten automáticamente en cascada dentro del mismo grafo.
* **Agregado incompleto en memoria:** si una invariante de la raíz recorre sus hijos (por ejemplo, una baja en cascada), cargar la raíz sin ellos la deja sin efecto **sin ningún error**: la colección está vacía. Hay dos formas de evitarlo: `Include` explícito en cada llamador (`Marca` con sus alias y prefijos) o `Navigation(...).AutoInclude()` en la configuración, que trae los hijos en toda carga con tracking e ignoran las proyecciones a DTO. `TerminoClasificacion.Pares` usa `AutoInclude` (Track 6.6, M-57), porque `AsignarCategoria` y `MarkAsDeleted` dan de baja los pares (P-3) y sus llamadores cargaban el término sin `Include`. Lo verifica `ParesClasificacionPersistenciaTests`.
* **Hijos que se cuentan por miles: referencia por id, sin colección en la raíz (Track 6.6, M-83).** Una colección de navegación tiene sentido si la raíz necesita sus hijos para proteger una invariante. Si los hijos pueden ser decenas de miles y se consultan aparte, como los ítems de `CatalogoProveedor`, la colección no se lee nunca pero tiene costo: al cargar los hijos con la raíz ya en el contexto, EF Core agrega cada uno a la colección, y en una `List` cada alta recorre la lista con `Contains` (O(n²): 4,6 s para 30.000 ítems), además de que `Update(raíz)` recorre esa colección. Esos hijos referencian a la raíz por id y la relación se configura con `WithMany()`. Quitar una navegación no cambia el esquema: se regenera el snapshot de migraciones, sin crear una migración, que obligaría a migrar todas las bases por una operación vacía (RF-23).

### 2. Borrado Lógico Obligatorio (*Soft Delete*) e Invariante Fiscal
* En sistemas de facturación fiscal y trazabilidad comercial, el borrado físico (`DELETE FROM ...`) está terminantemente prohibido.
* **Mecanismo del Dominio:** Para dar de baja un registro, se invoca `entity.MarkAsDeleted()`.
* **Intercepción en Persistencia:** [`RetailDbContext`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Context/RetailDbContext.cs) sobreescribe `SaveChangesAsync` para interceptar cualquier llamada accidental a `DbSet.Remove()` y transformarla en una llamada a `MarkAsDeleted()`.
* **Filtros Globales:** Todas las entidades heredan de [`BaseEntity`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Common/BaseEntity.cs) y tienen activo el filtro global `HasQueryFilter(e => !e.IsDeleted)`. Jamás agregues filtros manuales `where !e.IsDeleted` en las consultas de aplicación; EF Core lo resuelve de forma nativa e invisible.
* **Única excepción: reportes históricos (Track 6.4, D-8).** Las ventas de un artículo dado de baja deben seguir contando en los reportes (RF-06), pero el filtro global de `Articulo` las elimina: EF Core aplica el filtro también a la navegación obligatoria `DetalleVenta.Articulo`. [`ReporteQueryService`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Services/ReporteQueryService.cs) usa `IgnoreQueryFilters()` y filtra **a mano** `DeletedAt == null` en las ventas y los ítems.
  * **Cuidado:** `IgnoreQueryFilters()` desactiva los filtros globales de **toda la consulta**, no solo los de la tabla donde se escribe. Si una consulta sobre `Articulos` incluye una subconsulta o un `join` con `IgnoreQueryFilters()`, los artículos dados de baja vuelven a aparecer, y el filtro de `Articulos` también hay que escribirlo a mano. Lo cubre un test de integración (`ReporteQueryServiceTests`, R-1).

### 3. Segregación de Lectura y Proyecciones sin Tracking (`.AsNoTracking()`)
* **Para Grillas, Combos y Reportes (Read Side):**
  * Deshabilitar siempre el Change Tracker utilizando `.AsNoTracking()`.
  * Proyectar directamente a DTOs planos (`.Select(x => new ArticuloListadoDto { ... })`).
  * **Causa:** Evita instanciar grafos pesados de dominio en memoria, garantizando el cumplimiento del requisito no funcional de memoria RAM $\le 300\text{ MB}$ (`RNF-03`).
* **Para Comandos y Mutaciones (Write Side):**
  * Cargar la raíz del agregado mediante `IRepository<T>.GetByIdAsync(id)` manteniendo el Change Tracker activo para registrar las mutaciones del grafo.

### 4. Evaluación en el Motor Relacional (*Push-Down to SQL*)
* **Queda terminantemente prohibido** materializar tablas en memoria con `.ToList()` prematuro para luego filtrar, ordenar o calcular con LINQ to Objects en C#.
* **Regla:** Las operaciones deben componerse sobre `IQueryable` para que SQL Server Express resuelva la consulta en servidor:
  * Utilizar `EF.Functions.Like` para búsquedas parciales (`%termino%`).
  * Utilizar `Skip()` y `Take()` para paginación nativa (`OFFSET ... ROWS FETCH NEXT ... ROWS ONLY`).
  * Delegar agregaciones numéricas al motor relacional (`CountAsync()`, `SumAsync()`).
* **Listas en memoria dentro de un filtro (`lista.Contains(columna)`):** EF Core 8 las envía como **un único parámetro JSON** que SQL Server desarma con `OPENJSON`, por lo que el límite de 2.100 parámetros por consulta no aplica. Está verificado contra LocalDB con 3.000 códigos en [`CatalogoProveedorQueryServiceTests.cs`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Infrastructure.IntegrationTests/Services/CatalogoProveedorQueryServiceTests.cs), que además protege ante un cambio de versión de EF Core que modifique esa traducción.
  * **Supuesto de despliegue:** `OPENJSON` requiere que la base tenga **nivel de compatibilidad ≥ 130** (SQL Server 2016+). Una base restaurada desde una versión anterior con un nivel inferior hace fallar estas consultas, y el test contra la base recién creada no lo detecta. Verificar con `SELECT compatibility_level FROM sys.databases WHERE name = DB_NAME();`.
* **Excepción acotada: pares propuestos (Track 6.6, Fase 5, P-5).** `TerminoClasificacionService.ListarParesPropuestosAsync` cuenta en memoria. SQL aplica un **pre-filtro amplio** (`ClasificacionQueryService.ListarArticulosConTerminosAsync`): artículos activos con categoría activa cuya descripción contiene un término ambiguo, comparada con `COLLATE Latin1_General_CI_AI` (`Cotejamientos.FormaDeComparacion`) para que la ñ coincida con la forma del motor, y la lista de términos como un parámetro JSON (`terminos.Any(t => EF.Functions.Like(...))` → `EXISTS ... OPENJSON`). Trae de más ("CASETE" para "SET") pero nunca de menos, y proyecta 3 columnas sin tracking. C# decide con `ReglasClasificacion.TerminoDeDescripcion` y `SegundaPalabra`, que no pueden ir a SQL sin romper la paridad con Python ni la Ley 6. Es aceptable porque corre **a pedido** y nunca al sugerir; con 3.000 artículos tarda unos 150 ms (`ClasificacionQueryServiceTests`).
* **Búsqueda insensible a acentos (collation por columna):** la collation por defecto del servidor (`SQL_Latin1_General_CP1_CI_AS`) **distingue acentos**: "lapiz" no encuentra "Lápiz". Las columnas que el usuario busca por texto (`ARTICULOS.descripcion`, `CLIENTES.razon_social_o_nombre`, `CATALOGOS_PROVEEDORES.descripcion_proveedor`, `USUARIOS.nombre` y `USUARIOS.apellido`) declaran `UseCollation(Cotejamientos.BusquedaEnCastellano)` = **`Modern_Spanish_CI_AI`**: ignora mayúsculas y acentos pero **respeta la ñ** ("ano" no encuentra "año"; `Latin1_General_CI_AI` se descartó porque los iguala). Al estar en la columna, `LIKE`, `Contains` y `ORDER BY` la aplican solos, sin `EF.Functions.Collate` en cada consulta. Una columna nueva que se busque por texto debe declarar la misma collation. Cambiar la collation de una columna con índice obliga a recrear el índice en la migración.

* **Escrituras masivas: lotes con texto estable (Track 6.6, M-82).** EF Core agrupa los `UPDATE` de un `SaveChanges` en lotes de 42 y en cada uno manda **solo las columnas modificadas**. SQL Server busca el plan en caché por el **texto exacto** del lote: si las sentencias tienen formas distintas (por ejemplo, una columna que a veces queda en nulo y entonces no "cambia"), cada lote es un texto nuevo y se compila de cero aunque esté parametrizado. Al clasificar 30.000 ítems eso eran 731 compilaciones y 146 s; ejecutar los lotes tardaba 12 ms. [`RetailDbContext`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Context/RetailDbContext.cs) envía siempre juntas las tres columnas de la clasificación sugerida de `CatalogoProveedor` cuando cambia alguna, y el guardado bajó a unos 6 s (total de la clasificación: 154 s → 14 s). Ante otra escritura masiva lenta, medir primero con [`ClasificacionCatalogoRendimientoTests`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Infrastructure.IntegrationTests/Services/ClasificacionCatalogoRendimientoTests.cs) como modelo (interceptores `MedidorDeComandosSql` y `MedidorDeGuardado`, contador `SQL Compilations/sec`) antes de suponer la causa.
* **`Update()` sobre una entidad en seguimiento (Track 6.6, M-84).** `DbSet.Update` es para entidades **desconectadas**: marca **todas** las columnas como modificadas y recorre el grafo. Sobre una entidad que el contexto ya sigue, descarta la detección de cambios precisa y escribe columnas que no cambiaron, con sus claves foráneas e índices. La importación reescribía así las 15 columnas de cada ítem en cada reimportación. Enviar **solo lo modificado** tampoco sirve en escrituras masivas: la forma del `UPDATE` pasaría a depender de los datos (qué ítems cambiaron de precio o de descripción) y se volvería a compilar un plan por lote, como antes de M-82. La regla es enviar un **conjunto fijo**, el de las columnas que la operación *puede* cambiar, que se suma a lo que EF detecte y nunca lo excluye: la forma no depende de los datos y no se pierde ningún cambio real. Lo aplica `CatalogoProveedorQueryService.ActualizarAsync` (10 de 15 columnas, sin `id_proveedor`, `codigo_proveedor`, `id_articulo`, `created_at` ni `deleted_at`): la reimportación semanal de 30.000 filas bajó de unos 24 s a unos 15 s. El conjunto vive en ese método y no en `SaveChanges`, porque otras operaciones sobre la misma tabla (la clasificación, M-82) usan otro.

### 5. Tipado Estricto de Moneda y Precisión Decimal Fiscal
* Todo importe monetario (`precio_venta`, `costo_reposicion`, `subtotal`, `total`, `monto`) debe representarse en C# obligatoriamente como tipo de datos `decimal` (nunca `float` ni `double` debido a errores de redondeo en aritmética de punto flotante IEEE).
* En las configuraciones de Fluent API, toda columna monetaria debe declarar explícitamente su precisión y escala:
  ```csharp
  builder.Property(a => a.PrecioVenta)
      .HasPrecision(18, 2)
      .HasColumnName("precio_venta");
  ```

### 6. Cero Lógica de Negocio en la Base de Datos
* La base de datos es un almacén relacional transaccional, no un motor de reglas de negocio.
* **Queda estrictamente prohibido** escribir *Stored Procedures*, *Triggers* o funciones escalares en SQL que calculen márgenes de ganancia (markup), validen límites de crédito o descuenten stock.
* Esas invariantes pertenecen con exclusividad a las entidades y servicios de dominio en [`Retail.Domain`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain) y son testeadas en la suite [`Retail.Domain.UnitTests`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Domain.UnitTests).

### 7. Defensa en Profundidad Declarativa (CHECK Constraints)
* Para prevenir corrupción física de datos ante accesos fuera de la aplicación (scripts de soporte, mantenimientos o herramientas ETL), el motor relacional implementa restricciones declarativas `CHECK` que custodian los límites físicos del estado:
  * Precios, subtotales, totales y costos no negativos ($\ge 0$).
  * Cantidades y montos de imputación transaccional estrictamente positivos ($> 0$).
  * Existencias físicas no negativas (`[stock_actual] >= 0 OR [es_servicio] = 1`).
  * Límites y deudas de cuenta corriente no negativas ($\ge 0$).
* **Cuidado con `NULL` (lógica de tres valores):** un `CHECK` solo rechaza la fila cuando la condición da `FALSE`; si da `UNKNOWN`, la acepta. Una comparación contra una columna nula (`[unidades_por_origen] >= 1` con `NULL`) da `UNKNOWN`, así que **toda columna nullable que deba tener valor necesita un `IS NOT NULL` explícito**. Lo detectó el test `Presentacion_OrigenSinUnidades_LaRechazaElCheck` en la Fase 3: la fórmula sin `IS NOT NULL` aceptaba un derivado sin unidades. **Lo mismo vale para `IN`:** `NULL IN ('a', 'b')` también da `UNKNOWN`. Sin el `IS NOT NULL` previo, `CK_ARTICULOS_OrigenCategoria` aceptaba una categoría sin origen; lo detectó `ModificarArticulo_FueraDelDominio_RompiendoElOrigen_LoRechazaElCheck` (Track 6.6, Fase 3).
* **Alcance de un `CHECK`:** solo ve la fila que se guarda. Las reglas entre filas se cubren con índices únicos filtrados (unicidad) o quedan en Dominio/Aplicación (por ejemplo, "un derivado no puede ser origen de otro"), porque expresarlas en la base requeriría funciones escalares, prohibidas por la Ley 6.

### 8. Un `DbContext` por Pantalla y Accesos Serializados (H-19)
* El `RetailDbContext` es una *Unit of Work* **no segura para hilos**: EF Core no admite dos operaciones simultáneas sobre la misma instancia. Verificado contra SQL Server: la segunda consulta lanza `InvalidOperationException` aunque la primera ya esté cancelada, y una consulta cancelada termina en `SqlException` ("Operation cancelled by user"), no en `OperationCanceledException`.
* **Ciclo de vida:** el contexto y los servicios de Application son `Scoped`. [`NavigationService`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Services/NavigationService.cs) crea **un scope de DI por pantalla** y descarta el de la anterior; los `*DialogService` son `Scoped`, así que un modal comparte el contexto de la pantalla que lo abre; el login tiene su propio scope. Es el equivalente de escritorio de "un contexto por request" en la web.
* **Red de seguridad:** el Host activa `ValidateScopes` y `ValidateOnBuild`. **Queda prohibido** resolver servicios `Scoped` desde el proveedor raíz (por ejemplo, con `App.Services`): la app falla al arrancar y `InyeccionDependenciasTests` lo detecta.
* **Dentro de una pantalla**, todo acceso a datos que pueda solaparse (búsquedas por tecla, filtros, paginación, cargas iniciales) pasa por [`CargaSerializada`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Helpers/CargaSerializada.cs): espera a que el acceso anterior libere el contexto, descarta respuestas obsoletas y cancela lo pendiente al salir de la pantalla (el ViewModel implementa `IDisposable` y el scope lo invoca).

### 9. Concurrencia Optimista y Contexto Limpio Tras un Fallo (D-12, Módulo 4.1)
* **`rowversion` en `ARTICULOS`:** la columna `row_version` se mapea como *shadow property* (`builder.Property<byte[]>("RowVersion").IsRowVersion()`), sin propiedad en la entidad: es un mecanismo de la base, no un concepto del Dominio. EF Core la agrega al `WHERE` de cada `UPDATE`; si otra terminal modificó la fila entre la lectura y el guardado, el `UPDATE` no afecta filas y SQL Server revierte **toda** la transacción. Evita el *lost update* (dos terminales leen stock 1 y ambas escriben 0).
* **`rowversion` también en `TURNOS_CAJA` y `CLIENTES` (Track 6.7, Paquete 1):** el mismo mecanismo protege el cierre de caja (un encargado puede cerrar el turno desde otra terminal mientras el cajero cobra, MT-11/H3) y la cuenta corriente (dos ventas a crédito al mismo cliente, o una edición del límite concurrente con una venta, H2: la regla `límite >= deuda` vincula dos columnas de la misma fila, así que solo un token a nivel de fila la protege).
* **Materializar el conflicto con `TurnoCaja.CantidadVentas` (H18):** una venta 100 % a cuenta corriente o de total $0 llama a `turno.ImputarVenta(0, 0)`, que no cambia ninguna columna del turno; sin ningún cambio EF Core no emite el `UPDATE` y el `rowversion` jamás se verifica, así que la venta podría confirmarse sobre un turno cerrado en otra terminal. `ImputarVenta` incrementa **siempre** `CantidadVentas` (columna `cantidad_ventas`, `CK_TURNOS_CAJA_CantidadVentas`): toda venta modifica la fila y el token se comprueba. `VentaService` traduce ese conflicto a `CajaCerradaException` releyendo el turno, porque la Unit of Work solo sabe que "algo" cambió. La migración `ConcurrenciaCajaYClientes` recalcula el contador de los turnos históricos con sus ventas vigentes.
* **Terminales y turno por terminal (Track 6.7, Paquete 3):** `TERMINALES` (raíz `Terminal`, con borrado lógico y `UX_TERMINALES_nombre` filtrado) identifica cada puesto del local y `TURNOS_CAJA.id_terminal` (FK `Restrict`, NOT NULL) ata cada turno a una terminal. `VENTAS` **no** guarda terminal: se deriva venta, turno, terminal (3FN). El **archivo local** `%ProgramData%\Retail\terminal.json` (ruta configurable con `Terminal:RutaArchivo`, [`TerminalLocalArchivo`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Terminales/TerminalLocalArchivo.cs)) dice cuál de ellas es "esta" PC: no puede vivir en la base porque la comparten todas. La "pausa" de un turno (MT-9) y el turno de una PC caída (MT-13) no se almacenan: son un turno `Abierto` cuyo dueño no está trabajando en él. El cierre por un Gerente usa un control optimista "fuera de línea" (`TurnoCaja.ExigirSinCambiosDesde`: saldo teórico, total electrónico y cantidad de ventas leídos). La migración `TerminalesYTurnoPorTerminal` atribuye los turnos históricos a una terminal `Terminal 1` (equipo vacío, que la primera activación por reemplazo completa); en una base sin turnos no inserta ninguna.
* **Sesiones activas y mantenimiento: excepción a la Ley 3 (Track 6.7, Paquete 4).** `SESIONES_ACTIVAS` (una fila por usuario con sesión abierta, MT-3) y `MANTENIMIENTO_PROGRAMADO` (fila única con el aviso de mantenimiento, MT-12) son **estado técnico efímero**, no registros de negocio: **no son entidades del Dominio, no heredan de `BaseEntity`, no están en el modelo de EF Core** (ni `DbSet` ni configuración, por eso la migración `SesionesActivasYMantenimiento` se escribió a mano y el snapshot no cambió) y **sus filas se borran físicamente** (`DELETE`). La Ley 3 protege registros comerciales y fiscales que deben conservarse; una sesión existe solo mientras alguien está conectado, y con borrado lógico el índice único sobre `id_usuario` necesitaría un filtro y la tabla crecería sin límite. El historial de quién ingresó y desde dónde ya vive en el registro de accesos (`AUDITORIA_ACCESOS`). Se accede con SQL explícito y parametrizado desde [`SesionesActivasSqlServer`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Services/SesionesActivasSqlServer.cs), igual que `RegistroAccesosService`. Reglas: (1) **todos los tiempos los pone el servidor** (`SYSUTCDATETIME()`), nunca el reloj de la terminal (H10); (2) el vencimiento (3 min sin latido, latido cada 60 s, `ParametrosSesion`) se evalúa en SQL; (3) iniciar sesión corre en **una transacción `SERIALIZABLE`** con `UPDLOCK, HOLDLOCK` al leer la fila del usuario, para que dos logins simultáneos se encolen en lugar de ganar ambos; tomar una sesión vencida es un `UPDATE ... WHERE ultimo_latido < DATEADD(...)` condicional (0 filas = alguien la renovó); y una violación de PK o del índice único de terminal se traduce en «rechazada»; (4) una restauración reemplaza toda la base, así que el aviso de mantenimiento y las sesiones desaparecen con la base anterior: es lo buscado. Restricciones: PK `id_usuario`, índice único `UX_SESIONES_ACTIVAS_id_terminal` y `CK_MANTENIMIENTO_PROGRAMADO_FilaUnica` (`[id] = 1`, fila sembrada por la migración); ver el catálogo de `CHECK` más abajo.
* **Traducción en la frontera:** [`UnitOfWork.SaveChangesAsync`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Repositories/UnitOfWork.cs) convierte `DbUpdateConcurrencyException` (tipo de EF Core) en [`ConflictoDeConcurrenciaException`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Exceptions/ConflictoDeConcurrenciaException.cs) (tipo de Application), porque Application no referencia EF Core (Ley 1 de `AGENTS.md`).
* **`READ_COMMITTED_SNAPSHOT` (RCSI) y deadlocks (Track 6.7, Paquete 6, H11).** Con el aislamiento `READ COMMITTED` por defecto, un lector espera a que el escritor confirme y viceversa: un reporte largo frenaba los cobros de otra terminal (`RNF-01`) y buena parte de los *deadlocks* eran de tipo lector contra escritor. La migración `ActivarReadCommittedSnapshot` ejecuta `ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE` con `suppressTransaction: true` (`ALTER DATABASE` no corre dentro de una transacción); el `Down` lo apaga. Con RCSI el lector ve la última versión **confirmada** de la fila sin esperar (versiones de fila en `tempdb`: costo despreciable para una librería). Es seguro con los controles existentes porque ninguno depende de que una lectura bloquee una escritura: los `rowversion` se comprueban en el `UPDATE` (que sigue tomando bloqueos de escritura), los índices únicos los valida el motor, `sp_getapplock` es un bloqueo de aplicación y la transacción `SERIALIZABLE` con `UPDLOCK, HOLDLOCK` de `SesionesActivasSqlServer` pide nivel y bloqueos explícitos que RCSI no altera (solo cambia `READ COMMITTED`). No se encontró ningún punto que dependa de una lectura bloqueante. **El creador de bases de EF Core ya activa RCSI al crear una base nueva** (fuera de Azure), así que las instalaciones nacidas de `MigrateAsync` lo tenían; la migración lo garantiza en las demás y lo deja explícito (es idempotente). **Restauración:** las opciones de la base viajan dentro del `.bak`; una copia anterior a la migración la trae pendiente y el `MigrateAsync` que corre sobre la base restaurada ([`BaseRestauradaSqlServer`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Backups/BaseRestauradaSqlServer.cs)) la vuelve a aplicar; una tomada después ya la trae. `WITH ROLLBACK IMMEDIATE` corta las demás conexiones: la migración se aplica con la base en mantenimiento o recién restaurada.
* **Deadlocks (error 1205) traducidos a conflicto (H11):** aun con RCSI pueden quedar *deadlocks* entre escritores. **No se activa `EnableRetryOnFailure`**: es incompatible con las transacciones iniciadas por el usuario (`UnitOfWork.BeginTransactionAsync`, `SesionesActivasSqlServer`). En su lugar, `UnitOfWork.SaveChangesAsync` (y por lo tanto `CommitTransactionAsync`) detecta el error 1205 recorriendo la cadena de excepciones (EF Core lo trata como transitorio y lo envuelve en una `InvalidOperationException` que contiene la `DbUpdateException` y la `SqlException`), descarta los cambios y lanza `ConflictoDeConcurrenciaException` con «La operación chocó con otra que se hacía al mismo tiempo en otra terminal. Vuelva a intentarlo.», que la UI ya sabe mostrar. Lo prueba `MotorDeBaseDeDatosMultiterminalTests` con un deadlock real y determinista (dos contextos con transacciones cruzadas, sin hilos).
* **Reloj de la PC y esquema vivo, detectados por el latido (Track 6.7, Paquete 6, H10/H12):** el dominio sigue usando `DateTime.UtcNow` de cada PC (las fechas de las ventas son las de la terminal), pero [`LatidoSesion`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Services/LatidoSesion.cs) compara en cada latido `AhoraServidorUtc` con el reloj local: si la diferencia supera `ParametrosSesion.UmbralDesfaseReloj` (2 min) avisa **una vez** (de nuevo solo si se corrigió y volvió a desviarse) que se corrija la hora de Windows. Cada `ParametrosSesion.LatidosEntreControlesDeEsquema` latidos (5, unos 5 min) consulta `IEsquemaBaseDatos.ObtenerEstadoAsync` en un scope propio y, si hay `MigracionesDesconocidas` (la base se migró a una versión más nueva que la app mientras estaba abierta), avisa una vez que cierre y actualice la aplicación. Ambos avisos son no bloqueantes (`IAvisosSesion.AvisarAdvertencia`) y un fallo del chequeo se registra y se ignora, como el del resto del latido.
* **El ChangeTracker no se limpia solo:** si un caso de uso falla después de modificar entidades, o falla el `SaveChanges`, los cambios quedan en memoria y, como el contexto vive mientras dura la pantalla (Ley 8), **se guardarían con la próxima operación exitosa**. Defensas:
  1. **Validar todo antes de modificar cualquier agregado:** primero las verificaciones que pueden fallar (`Articulo.VerificarStockDisponible`, `Venta.ValidarCierre`, límite de crédito); recién después las mutaciones (`DescontarStock`, `ImputarVenta`). Ver [`VentaService.RegistrarVentaAsync`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Services/VentaService.cs) y `Articulo.ActualizarDatos` (H-08).
  2. **La Unit of Work descarta ante un guardado fallido, para todos los servicios:** [`UnitOfWork.SaveChangesAsync`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Repositories/UnitOfWork.cs) invoca `DescartarCambios()` (`ChangeTracker.Clear()`) ante **cualquier** excepción (conflicto de concurrencia, `CHECK`, índice único, timeout o cancelación) y relanza; `CommitTransactionAsync` guarda a través de ese mismo método. Los servicios no repiten el `try/catch`. Es seguro desde H-19: limpia solo el contexto de esa pantalla. Lo verifica [`UnitOfWorkIntegrationTests`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Infrastructure.IntegrationTests/UnitOfWorkIntegrationTests.cs) contra LocalDB.
  3. **Mutaciones que el Dominio rechaza antes de guardar:** si un caso de uso modifica un agregado y otra regla falla después, sin llegar al `SaveChanges`, el servicio invoca `DescartarCambios()` en un `catch` que envuelve solo ese tramo. Casos actuales en [`ClienteService`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Services/ClienteService.cs): `ActualizarClienteAsync` (el límite nuevo es menor a la deuda después de que `ActualizarDatos` ya modificó el cliente) y `RegistrarCobranzaAsync` (la caja rechaza la imputación después de que la cobranza redujo la deuda). También [`ProveedorService.ImportarPlanillaProveedorAsync`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Services/ProveedorService.cs): si el lote se corta a mitad de camino (cancelación del usuario o una excepción que no es un error de fila), descarta las filas ya procesadas.
  4. **Una unidad de trabajo por operación (D-15):** `RegistrarVentaAsync` llama a `DescartarCambios()` también después de un guardado **exitoso**, para que la próxima venta lea stock y `rowversion` frescos en lugar de reutilizar entidades en memoria que otra terminal pudo modificar.
  5. **Lecturas sin tracking en el mostrador:** las búsquedas del POS y la verificación del ticket (`IArticuloQueryService`) proyectan a DTO con `AsNoTracking()`: no dejan entidades en el contexto que después provoquen conflictos falsos.
* **Identidad de EF Core:** una consulta con tracking devuelve la instancia que ya está en memoria y **no la actualiza** con los valores de la base. Sin `DescartarCambios`, un reintento tras un conflicto reutilizaría el `rowversion` viejo y volvería a fallar. Lo verifica `RegistrarVentaIntegrationTests` con dos contextos.
* **El descarte tras un guardado exitoso no se generaliza:** D-15 es una decisión del mostrador. Llevarlo a la Unit of Work rompería los flujos que guardan más de una vez sobre las mismas entidades (por ejemplo, `RegistrarCobranzaAsync`, que guarda a través de `CajaService` y después vuelve a guardar) y las transacciones explícitas con varios `SaveChanges`.
* **Write skew y bloqueos de aplicación (Track 6.7, Paquete 2):** una regla que abarca un **conjunto** de filas, como "siempre queda al menos un Gerente", no la protege un `rowversion`: dos terminales que dan de baja a Gerentes distintos modifican filas distintas, ninguna choca con la otra, ambas cuentan dos Gerentes y guardan, y queda cero. Se resuelve serializando con un `sp_getapplock` de SQL Server: el puerto `IBloqueoGerentes` (implementado por `SqlServerBloqueoGerentes`) se toma **antes** de contar los Gerentes y se libera **después** de guardar, en `UsuarioService.BajaUsuarioAsync` y `ModificarUsuarioAsync` (solo cuando un Gerente se da de baja o pierde el rol). El bloqueo es de sesión (`LockOwner = 'Session'`), usa una conexión propia a `master` sin pool (así se libera al cerrarla y no contamina al pool) y el recurso lleva el nombre de la base (`Retail.Gerentes.<base>`), de modo que bases distintas no se bloquean entre sí. Si no se obtiene en 10 s se lanza `ConflictoDeConcurrenciaException`. Como vive en el motor, vale entre procesos y PCs. El mecanismo común está en `BloqueoDeAplicacionSqlServer`, compartido con el bloqueo de restauración.
* **Unicidad: el índice es la garantía real, el servicio también debe traducirla:** una comprobación previa de unicidad en C# (`FindAsync` y luego `AddAsync`) es *check-then-act*: dos terminales pueden pasarla a la vez. El índice único filtrado rechaza al segundo guardado y `UnitOfWork` lo convierte en `RestriccionDeUnicidadException`. Todo servicio que haga esa comprobación previa debe capturar también esa excepción alrededor de `SaveChangesAsync` y relanzar el **mismo tipo y mensaje** que su comprobación (`DomainException` o `InvalidOperationException`, con la original como `InnerException`), para que la UI muestre "ya existe" en lugar del mensaje genérico. Cuando un guardado protege más de un índice (`UX_COMPRAS_Comprobante` y `UX_COMPRAS_PedidoOrigen`), `RestriccionDeUnicidadException.CorrespondeAIndice` distingue cuál se violó.
* **Atomicidad por fila del importador:** `ImportarPlanillaProveedorAsync` captura los errores fila por fila a propósito (un dato inválido no aborta el lote). Una fila con error no queda a medias porque cada paso valida antes de asignar: `CatalogoProveedor.ActualizarPrecio` rechaza un costo `<= 0` sin modificar nada y, si lo acepta, ni `Articulo.ActualizarCostoYRecalcularPrecio` (H-08) ni `RecalcularCostoDesdeOrigen` (la consulta solo trae derivados y el `CHECK` garantiza unidades `>= 1`) pueden fallar después. Es una garantía implícita: si el Dominio agrega una regla que pueda fallar en el artículo o en sus presentaciones, hay que validar la fila completa antes de modificar el catálogo.

---

## 🛡️ Catálogo de Restricciones CHECK en Motor Relacional

| Entidad / Tabla | Nombre de Constraint | Expresión SQL Server | Propósito de Defensa en Profundidad |
| :--- | :--- | :--- | :--- |
| **`ARTICULOS`** | `CK_ARTICULOS_Precios` | `[precio_venta] >= 0 AND [costo_reposicion] >= 0 AND [porcentaje_ganancia] >= 0` | Precios, costos y márgenes de ganancia no negativos. |
| **`ARTICULOS`** | `CK_ARTICULOS_StockMinimo` | `[stock_minimo] >= 0` | Umbral de reposición de catálogo no negativo. |
| **`ARTICULOS`** | `CK_ARTICULOS_StockActual` | `([stock_actual] >= 0) OR ([es_servicio] = 1)` | Prohibición de stock negativo en mostrador (excepto servicios `RF-04`). |
| **`ARTICULOS`** | `CK_ARTICULOS_Presentacion` | `([id_articulo_origen] IS NULL AND [unidades_por_origen] IS NULL) OR ([id_articulo_origen] IS NOT NULL AND [unidades_por_origen] IS NOT NULL AND [unidades_por_origen] >= 1 AND [id_catalogo_proveedor] IS NULL AND [es_servicio] = 0 AND [id_articulo_origen] <> [id_articulo])` | Presentación derivada (`RF-21`): origen y unidades van juntos, al menos 1 unidad, sin catálogo propio, no servicio y sin autorreferencia. Complementada por la FK autorreferencial `Restrict` y el índice único filtrado `IX_ARTICULOS_id_catalogo_proveedor` (un artículo activo por ítem del proveedor, `RF-05`). |
| **`ARTICULOS`** | `CK_ARTICULOS_OrigenCategoria` | `([id_categoria] IS NULL AND [origen_categoria] IS NULL) OR ([id_categoria] IS NOT NULL AND [origen_categoria] IS NOT NULL AND [origen_categoria] IN ('Manual', 'SugerenciaAceptada', 'SugerenciaCorregida'))` | Origen de la clasificación (Track 6.6, M-30): la categoría y su origen van juntos. Los artículos anteriores a la migración `AgregarDiccionariosYOrigenClasificacion` quedan con `Manual`. |
| **`ARTICULOS`** | `CK_ARTICULOS_OrigenMarca` | `([id_marca] IS NULL AND [origen_marca] IS NULL) OR ([origen_marca] IS NOT NULL AND [origen_marca] IN ('Manual', 'SugerenciaAceptada', 'SugerenciaCorregida'))` | Una marca asignada tiene origen; `id_marca` nulo con origen es "Sin marca" confirmada por una persona (Track 6.5, D-18). |
| **`PREFIJOS_EAN_MARCAS`** | `CK_PREFIJOS_EAN_MARCAS_Prefijo` | `LEN([prefijo]) = 7 AND [prefijo] NOT LIKE '%[^0-9]%' AND [prefijo] NOT LIKE '2%'` | Prefijo del titular en forma canónica (Track 6.6, M-28), como `CK_PROVEEDORES_Cuit`. La regla vive en `ReglasCodigoBarras`. Complementado por los índices únicos filtrados de `PREFIJOS_EAN_MARCAS.prefijo`, `ALIAS_MARCAS.alias` y `TERMINOS_CLASIFICACION.termino`, que garantizan que cada uno pertenezca a una sola marca o categoría (unicidad entre agregados). |
| **`EQUIVALENCIAS_CLASIFICACION`** | `CK_EQUIVALENCIAS_CLASIFICACION_Destino` | `([tipo] = 'Categoria' AND [id_marca] IS NULL) OR ([tipo] = 'Marca' AND [id_categoria] IS NULL AND [texto_rubro] IS NULL)` | El destino corresponde al tipo (Track 6.6, M-31): una equivalencia de categoría no apunta a una marca y una de marca no tiene rubro ni categoría; sin destino es "ignorada" (M-32). `tipo` es `NOT NULL` y el resto son `IS NULL`, así que ninguna rama da `UNKNOWN`. Complementado por el índice único filtrado (`id_proveedor`, `tipo`, `texto_rubro`, `texto`), donde dos `NULL` en `texto_rubro` cuentan como iguales. |
| **`PARES_CLASIFICACION`** | `CK_PARES_CLASIFICACION_SegundaPalabra` | `LEN([segunda_palabra]) >= 2 AND CHARINDEX(' ', [segunda_palabra]) = 0` | Forma física de la segunda palabra (Track 6.6, Fase 5): una sola palabra de al menos 2 caracteres. Las 2 letras y la lista de relleno son reglas de `ReglasClasificacion` (Ley 6), y "solo pares de términos ambiguos" (P-3) relaciona dos filas, así que queda en el Dominio. Complementado por el índice único filtrado (`id_termino`, `segunda_palabra`). |
| **`CONFIGURACION_COMERCIAL`** | `CK_CONFIGURACION_COMERCIAL_RedondeoPrecio` | `[redondeo_precio] IN ('EnteroMasCercano', 'MultiploDe5Superior', 'MultiploDe5Inferior', 'MultiploDe10Superior', 'MultiploDe10Inferior', 'MultiploDe100Superior', 'MultiploDe100Inferior', 'MultiploDe50Superior', 'MultiploDe50Inferior')` | Solo las políticas de redondeo que conoce el Dominio (D-38). La tabla tiene una única fila con id fijo 1, sembrada por la migración. |
| **`CATALOGOS_PROVEEDORES`** | `CK_CATALOGOS_PROVEEDORES_PrecioCosto` | `[precio_costo] >= 0` | Precios de lista mayorista no negativos. |
| **`CLIENTES`** | `CK_CLIENTES_LimiteCredito` | `[limite_credito] >= 0` | Límite crediticio asignado no negativo. |
| **`CLIENTES`** | `CK_CLIENTES_SaldoCuentaCorriente` | `[saldo_cuenta_corriente] >= 0` | Deuda del cliente no negativa (no admite saldo acreedor `RF-20`). |
| **`PROVEEDORES`** | `CK_PROVEEDORES_Cuit` | `LEN([cuit]) = 11 AND [cuit] NOT LIKE '%[^0-9]%'` | CUIT en forma canónica: 11 dígitos sin guiones, que es lo que permite al índice único filtrado detectar duplicados. El dígito verificador lo valida el Dominio (`ReglasDocumento`): calcularlo en SQL sería lógica de negocio en la base (Ley 6). Se creó `WITH NOCHECK` para no impedir el arranque si quedara una fila histórica sin normalizar; valida todo INSERT y UPDATE nuevo. |
| **`COBRANZAS_CLIENTES`** | `CK_COBRANZAS_CLIENTES_Monto` | `[monto] > 0` | Cancelación de deuda mayor a cero. |
| **`VENTAS`** | `CK_VENTAS_Totales` | `[subtotal] >= 0 AND [descuento] >= 0 AND [total] >= 0` | Totales consolidados de mostrador no negativos. |
| **`DETALLE_VENTAS`** | `CK_DETALLE_VENTAS_Valores` | `[cantidad] > 0 AND [precio_unitario] >= 0 AND [costo_unitario] >= 0 AND [subtotal_item] >= 0` | Cantidad vendida mayor a cero; precio y costo histórico (RF-25) no negativos. |
| **`VENTAS`** | `CK_VENTAS_Descuento` | `(tipo y valor ambos NULL) OR (ambos presentes AND [valor_descuento] > 0 AND (tipo = 'Monto' OR (tipo = 'Porcentaje' AND valor <= 100)))` | Descuento coherente (RF-38, DC-06). Espeja `DescuentoComercial`; la regla compartida vive en `CheckDescuento`. |
| **`DETALLE_VENTAS`** | `CK_DETALLE_VENTAS_Descuento` | `(tipo y valor ambos NULL) OR (ambos presentes AND [valor_descuento] > 0 AND (tipo = 'Monto' OR (tipo = 'Porcentaje' AND valor <= 100)))` | Descuento coherente (RF-38, DC-06). Espeja `DescuentoComercial`; la regla compartida vive en `CheckDescuento`. |
| **`PRESUPUESTOS`** | `CK_PRESUPUESTOS_Descuento` | `(tipo y valor ambos NULL) OR (ambos presentes AND [valor_descuento] > 0 AND (tipo = 'Monto' OR (tipo = 'Porcentaje' AND valor <= 100)))` | Descuento coherente (RF-38, DC-06). Espeja `DescuentoComercial`; la regla compartida vive en `CheckDescuento`. |
| **`DETALLE_PRESUPUESTOS`** | `CK_DETALLE_PRESUPUESTOS_Descuento` | `(tipo y valor ambos NULL) OR (ambos presentes AND [valor_descuento] > 0 AND (tipo = 'Monto' OR (tipo = 'Porcentaje' AND valor <= 100)))` | Descuento coherente (RF-38, DC-06). Espeja `DescuentoComercial`; la regla compartida vive en `CheckDescuento`. |
| **`LISTAS_ARTICULOS`** | `CK_LISTAS_ARTICULOS_Descuento` | `(tipo y valor ambos NULL) OR (ambos presentes AND [valor_descuento] > 0 AND (tipo = 'Monto' OR (tipo = 'Porcentaje' AND valor <= 100)))` | Descuento coherente (RF-38, DC-06). Espeja `DescuentoComercial`; la regla compartida vive en `CheckDescuento`. |
| **`RENGLONES_LISTA`** | `CK_RENGLONES_LISTA_Descuento` | `(tipo y valor ambos NULL) OR (ambos presentes AND [valor_descuento] > 0 AND (tipo = 'Monto' OR (tipo = 'Porcentaje' AND valor <= 100)))` | Descuento coherente (RF-38, DC-06). Espeja `DescuentoComercial`; la regla compartida vive en `CheckDescuento`. |
| **`VENTAS`** | `CK_VENTAS_ImporteDescuento` | `[descuento_items] >= 0` | Importe descontado no negativo (RF-38). |
| **`DETALLE_VENTAS`** | `CK_DETALLE_VENTAS_ImporteDescuento` | `[monto_descuento] >= 0` | Importe descontado no negativo (RF-38). |
| **`PRESUPUESTOS`** | `CK_PRESUPUESTOS_ImporteDescuento` | `[descuento_items] >= 0` | Importe descontado no negativo (RF-38). |
| **`DETALLE_PRESUPUESTOS`** | `CK_DETALLE_PRESUPUESTOS_ImporteDescuento` | `[monto_descuento] >= 0` | Importe descontado no negativo (RF-38). |
| **`LIQUIDACIONES_CC`** | `CK_LIQUIDACIONES_CC_Importes` | `[total_original] >= 0 AND [total] >= 0 AND [total_facturable] BETWEEN 0 AND [total] AND [a_cuenta_aplicado] BETWEEN 0 AND [total]` | Lo facturado y lo aplicado a cuenta no superan el total (RF-39). |
| **`LIQUIDACIONES_CC`** | `CK_LIQUIDACIONES_CC_ModoPrecio` | `[modo_precio] <> 'Original' OR [total] = [total_original]` | A precio original no hay ajuste (RF-39). |
| **`LIQUIDACIONES_CC_VENTAS`** | `CK_LIQUIDACIONES_CC_VENTAS_Importes` | `[importe_original] >= 0 AND [importe_liquidado] >= 0` | Importes no negativos (RF-39). |
| **`LIQUIDACIONES_CC_RENGLONES`** | `CK_LIQUIDACIONES_CC_RENGLONES_Valores` | `[cantidad] > 0 AND [precio_original] >= 0 AND [precio_aplicado] >= 0 AND [bonificacion] >= 0 AND [importe] >= 0` | Renglones con cantidad e importes válidos (RF-39). |
| **`COMPROBANTES_FISCALES`** | `CK_COMPROBANTES_FISCALES_Origen` | `([id_venta] IS NULL AND [id_liquidacion] IS NOT NULL) OR ([id_venta] IS NOT NULL AND [id_liquidacion] IS NULL)` | Un comprobante es de una venta o de una liquidación, nunca de ambas (LQ-17). |
| **`PAGOS_VENTA`** | `CK_PAGOS_VENTA_Monto` | `[monto] > 0` | Medios de pago imputados mayores a cero. |
| **`PRESUPUESTOS`** | `CK_PRESUPUESTOS_Totales` | `[subtotal] >= 0 AND [descuento] >= 0 AND [total] >= 0` | Totales de cotización no negativos. |
| **`DETALLE_PRESUPUESTOS`**| `CK_DETALLE_PRESUPUESTOS_Valores`| `[cantidad] > 0 AND [precio_unitario_pactado] >= 0 AND [subtotal_item] >= 0` | Cantidad presupuestada mayor a cero y precios pactados válidos. |
| **`COMPRAS`** | `CK_COMPRAS_Totales` | `[subtotal] >= 0 AND [total] >= 0` | Facturas de compra con totales válidos. |
| **`DETALLE_COMPRAS`** | `CK_DETALLE_COMPRAS_Valores` | `[cantidad] > 0 AND [costo_unitario] >= 0 AND [subtotal_item] >= 0` | Cantidad de mercadería recibida mayor a cero. |
| **`TURNOS_CAJA`** | `CK_TURNOS_CAJA_Saldos` | `[saldo_inicial] >= 0 AND [total_ventas_efectivo] >= 0 AND [total_ingresos_efectivo] >= 0 AND [total_egresos_efectivo] >= 0 AND [total_ventas_electronicas] >= 0 AND [monto_retenido_en_caja] >= 0` | Totales acumulativos no negativos en gaveta de efectivo. |
| **`TURNOS_CAJA`** | `CK_TURNOS_CAJA_CantidadVentas` | `[cantidad_ventas] >= 0` | El contador de ventas del turno nunca es negativo (Track 6.7, H18). Lo incrementa siempre `TurnoCaja.ImputarVenta`, incluso en ventas sin movimiento de dinero, para que el `rowversion` del turno se verifique. |
| **`TURNOS_CAJA`** | `UX_TURNOS_CAJA_AbiertoPorTerminal` / `UX_TURNOS_CAJA_AbiertoPorUsuario` (índices únicos filtrados, no `CHECK`) | `[estado] = 'Abierto' AND [deleted_at] IS NULL` sobre `id_terminal` y sobre `id_usuario` | Un turno abierto por terminal (MT-1) y uno por cajero (MT-9). Reemplazan al viejo `IX_TURNOS_CAJA_TurnoAbierto` (un único turno abierto en toda la base). Son la garantía final cuando dos PC abren a la vez; `CajaService` traduce la `RestriccionDeUnicidadException` con `CorrespondeAIndice`. |
| **`MANTENIMIENTO_PROGRAMADO`** | `CK_MANTENIMIENTO_PROGRAMADO_FilaUnica` | `[id] = 1` | Tabla de una única fila (Track 6.7, Paquete 4): la base impide una segunda. Tabla técnica fuera del modelo de EF Core, con borrado físico (excepción a la Ley 3, ver el Paquete 4 más arriba). Complementa `SESIONES_ACTIVAS` (PK `id_usuario` e índice único `UX_SESIONES_ACTIVAS_id_terminal`, sin `CHECK`). |
| **`MOVIMIENTOS_CAJA`** | `CK_MOVIMIENTOS_CAJA_Monto` | `[monto] > 0` | Ingresos y retiros de efectivo estrictamente mayores a cero. |
| **`COMPROBANTES_FISCALES`**| `CK_COMPROBANTES_FISCALES_Numeracion`| `[punto_venta] > 0 AND [numero_comprobante] >= 0` | Punto de venta mayor a cero y número de comprobante fiscal válido. |
| **`REGISTROS_BACKUP`** | `CK_REGISTROS_BACKUP_Tamano` | `[tamano_bytes] IS NULL OR [tamano_bytes] > 0` | Una copia terminada nunca tiene tamaño cero (RF-22). |
| **`REGISTROS_BACKUP`** | `CK_REGISTROS_BACKUP_Operador` | `([tipo] IN ('Manual','PreRestauracion') AND [id_usuario] IS NOT NULL AND [nombre_usuario] IS NOT NULL) OR ([tipo] IN ('Automatico','PreMigracion') AND [id_usuario] IS NULL AND [nombre_usuario] IS NULL)` | Un registro no miente sobre su origen: las copias pedidas por una persona tienen operador y las del sistema no. Complementado por el índice único filtrado `IX_REGISTROS_BACKUP_EnCurso` (un único backup en curso, R-12). |

---

## 💻 Entorno SQL Server Express, Conexión y Semillero

### Cadena de Conexión por Defecto
Ubicada en [`src/Retail.App/appsettings.json`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/appsettings.json) (el mismo valor es el *fallback* de `AddInfrastructureServices` en `DependencyInjection.cs`):
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=RetailDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
  }
}
```

* **Instancia:** `.\SQLEXPRESS` (SQL Server Express instalado como servicio de Windows `MSSQL$SQLEXPRESS`). Desarrollo, pruebas de integración y CI usan el mismo motor que producción, sin diferencias de comportamiento respecto de LocalDB.
* **Instalación para desarrollo:** `winget install Microsoft.SQLServer.2022.Express` (o el instalador oficial) con el nombre de instancia por defecto `SQLEXPRESS`. El usuario de Windows que ejecuta la app necesita permisos para crear bases (por ejemplo, ser `sysadmin`, que es lo habitual al instalar con ese usuario).
* **`TrustServerCertificate=True`:** `Microsoft.Data.SqlClient` cifra la conexión por defecto y el certificado de una instancia local es autofirmado; sin este parámetro la conexión falla con un error de cadena de confianza.
* **Archivos Físicos:** el servicio los guarda de forma permanente en su carpeta de datos (`...\MSSQL\DATA\RetailDb.mdf` y `RetailDb_log.ldf`). A diferencia de LocalDB, las bases no desaparecen solas: hay que borrarlas explícitamente.
* **Venir desde LocalDB:** la base `(localdb)\mssqllocaldb` anterior **no se migra automáticamente**. La app ya no crea ni migra la base al arrancar (RF-23): contra Express se crea con `Retail.Cli migrar` y el primer Gerente con `Retail.Cli inicializar` (ver "Ciclo de Arranque"). Los datos de prueba de LocalDB no se trasladan (si se necesitan, hacer un *backup* en LocalDB y restaurarlo en Express).

#### Configuración en capas, `appsettings.local.json` y contraseña cifrada (Track 6.7, Paquete 5: MT-7, MT-10, H17)
La configuración se arma en capas; **la última gana**:

| Capa (de menor a mayor precedencia) | Qué es |
| :--- | :--- |
| 1. `appsettings.json` (y `appsettings.{entorno}.json`) | Valores por defecto que viajan en el ZIP. **Se pisa en cada actualización.** |
| 2. `%ProgramData%\Retail\appsettings.local.json` | Configuración **propia de esta PC** (opcional). Vive fuera de la carpeta de la aplicación: actualizar el ZIP nunca la toca. |
| 3. Variables de entorno (`ConnectionStrings__DefaultConnection`, etc.) | Siguen teniendo la **máxima prioridad** (también sobre el archivo local). |
| 4. Línea de comandos | Solo donde el host la pasa (la aplicación). |

* **Un único lugar de código:** [`ConfiguracionLocal.AgregarConfiguracionLocal`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Configuracion/ConfiguracionLocal.cs) lo inserta justo detrás de la última fuente JSON y antes de las variables de entorno; lo usan `App.xaml.cs` y `Retail.Cli/Program.cs` (una línea cada uno).
* **`RETAIL_CONFIG_DIR`:** variable de entorno que reemplaza la carpeta `%ProgramData%\Retail` (el archivo pasa a ser `%RETAIL_CONFIG_DIR%\appsettings.local.json`). Sirve para pruebas y para ensayar en desarrollo sin tocar la configuración real de la PC.
* **Ejemplo de una terminal en red** (`appsettings.local.json`):
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=SERVIDOR\\SQLEXPRESS;Database=RetailDb;User Id=retail_app;TrustServerCertificate=True;MultipleActiveResultSets=true"
  },
  "BaseDeDatos": {
    "PasswordCifrada": "<base64>"
  }
}
```
* **Contraseña del login SQL (MT-10):** si existe `BaseDeDatos:PasswordCifrada`, [`CadenaDeConexion.Resolver`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Configuracion/CadenaDeConexion.cs) la descifra, la asigna como `Password` de la cadena y fuerza `Integrated Security=False`. Sin ese valor, la cadena se usa tal cual (desarrollo con `Trusted_Connection`, sin cambios).
  * **Cifrado:** DPAPI, `ProtectedData.Protect/Unprotect(bytes UTF-8, entropía, DataProtectionScope.LocalMachine)`, resultado en **base64**. La entropía es el texto UTF-8 `Retail.POS.Sql` (constante pública `ProtectorCredencialSql.Entropia`). Los scripts de PowerShell (`configurar-terminal.ps1`) deben usar exactamente esos parámetros. Con alcance `LocalMachine`, cualquier cuenta de **esa** PC la descifra (la aplicación como cajero, la tarea como SYSTEM); copiada a otra PC no sirve. No protege frente a un administrador local: protege el archivo si se copia o se filtra.
  * **Valor ilegible** (otra PC, otra entropía, base64 inválido): el arranque falla con *«La contraseña de la base guardada en appsettings.local.json no se puede descifrar en esta PC: vuelva a configurarla con configurar-terminal.ps1.»* (no con una `CryptographicException` cruda). El comando `Retail.Cli cifrar-password` (pide la contraseña sin mostrarla) imprime el base64 para pegar en el archivo y funciona aunque el host no pueda arrancar.
* **Conexión de mantenimiento (H19):** `ConnectionStrings:Mantenimiento` es **opcional**. Con el login de mínimo privilegio `retail_app` no se puede hacer `BACKUP`, `RESTORE`, crear bases ni migrar con DDL. En la **PC servidor** esta cadena es una conexión local con autenticación de Windows y los permisos necesarios (p. ej. `Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True`; si no indica `Database`, se toma la de la cadena principal). [`CadenaConexionMantenimiento`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Backups/CadenaConexionMantenimiento.cs) es el único punto de decisión: `SqlServerEjecutorBackup`, `SqlServerRestauradorBaseDatos` (y, por derivación, `BaseRestauradaSqlServer`, cuyo `RetailDbContext` propio ejecuta `MigrateAsync` con esos permisos), `SqlServerBloqueoRestauracion` y `EquipoServidorSqlServer` la usan si está configurada y, si no, caen a la cadena del `DbContext` (desarrollo en una sola PC: comportamiento idéntico al anterior).
* **Regla «esta PC es el servidor» (MT-12, H9):** las copias manuales y las tres restauraciones solo se hacen en la PC donde corre SQL Server. [`IEquipoServidor`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Interfaces/Infrastructure/IEquipoServidor.cs) (`EquipoServidorSqlServer`) compara `SERVERPROPERTY('ComputerNamePhysicalNetBIOS')` con `Environment.MachineName` (sin distinguir mayúsculas); un `Data Source` local (`.`, `(local)`, `localhost`, `127.0.0.1`, `(localdb)`) cuenta siempre como esta PC. Desde otra terminal `BackupService.CrearBackupManualAsync` y `RestauracionService` lanzan `OperacionSoloEnServidorException` (*«Las copias de seguridad y la restauración se hacen en la PC servidor («X»). Desde esta terminal solo puede consultar el historial.»*); listar el historial sigue funcionando desde cualquier PC. La copia automática (tarea programada) y la previa a migrar no pasan por la regla: corren en el servidor.
* **Restauración con mantenimiento (contrato para la interfaz):** programar el aviso (`ISesionService.ProgramarMantenimientoAsync`) → esperar a que `IRestauracionService.ContarTerminalesConectadasAsync(idActor)` (sesiones vigentes de otras terminales) llegue a 0 → restaurar. Si la restauración desde la aplicación **falla o se cancela**, `RestauracionService` cancela el aviso por su cuenta (esfuerzo razonable: si cancelar también falla, se conserva el error original). La restauración desde la consola (`restaurar <ruta.bak>`) no toca el aviso.


### Servidor de las Pruebas de Integración
Las pruebas de `Retail.Infrastructure.IntegrationTests` obtienen su cadena de conexión de un único helper, [`ServidorDePruebas.CadenaDeConexion(nombreBase)`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Infrastructure.IntegrationTests/ServidorDePruebas.cs):

| Elemento | Detalle |
| :--- | :--- |
| Servidor por defecto | `.\SQLEXPRESS` |
| Servidor alternativo | Variable de entorno `RETAIL_TEST_SQLSERVER` (por ejemplo, `.\SQLEXPRESS` en CI o `localhost\OTRAINSTANCIA`) |
| Autenticación | Windows (`Integrated Security`), `TrustServerCertificate=True`, `MultipleActiveResultSets=true` |

* **Regla de limpieza:** todo test que cree una base (`RetailDb_Test_<Nombre>_<Guid>`) debe borrarla en `DisposeAsync` con `Database.EnsureDeletedAsync()`. Express conserva las bases en disco; una base huérfana ocupa espacio y se acumula entre corridas. Para auditar: `SELECT name FROM sys.databases WHERE name LIKE 'RetailDb_Test%'`.
* Nunca hardcodear una cadena de conexión en un test: usar siempre el helper (no se agrega dependencia entre proyectos de test; `Retail.App.UnitTests` solo valida el contenedor de DI y no abre conexiones).

### Ciclo de Arranque: Verificar, no Migrar (RF-23)
La aplicación **no modifica la base al arrancar**. [`App.xaml.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/App.xaml.cs) consulta `IEstadoSistemaService` y, si algo falla, abre [`DiagnosticoArranqueDialog`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Views/Dialogs/DiagnosticoArranqueDialog.xaml) con la explicación y los comandos listos para copiar (cada uno con su botón "Copiar" y un "Copiar todos"; la app nunca los ejecuta) y no abre el login. La línea la arma [`ComandoCli`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Helpers/ComandoCli.cs): `& "<carpeta de la app>\Retail.Cli.exe" migrar` si el ejecutable está junto a la app, o `dotnet run --project src/Retail.Cli -- migrar` en desarrollo (desde la raíz del repositorio):

| Situación | Detectada por | Acción indicada |
| :--- | :--- | :--- |
| Sin conexión o base inexistente | `Database.CanConnectAsync` | `Retail.Cli migrar` y `Retail.Cli inicializar` |
| Base más nueva que la app (migraciones aplicadas desconocidas) | `GetAppliedMigrations` vs. `GetMigrations` | Actualizar la aplicación (migrar no lo resuelve) |
| Migraciones pendientes | `GetPendingMigrationsAsync` | `Retail.Cli migrar` |
| Ningún Gerente activo | `IRepository<Usuario>` | `Retail.Cli inicializar` |
| Gerentes sin email de recuperación | `IRepository<Usuario>` | Aviso no bloqueante: cargarlo desde Usuarios |

**Por qué:** migrar al abrir la app daba a cada arranque un efecto secundario sobre el esquema, sin backup previo, y si una migración fallaba la app no abría (ver el `WITH NOCHECK` de `NormalizarCuitProveedoresYCheck`). Ahora la actualización es una decisión explícita (`Retail.Cli migrar`), a la que la Fase 4 del Track 6.3 suma un backup `PreMigracion`.

### Copias de Seguridad (RF-22)
* **Configuración:** sección `BackupSettings` de `appsettings.json` (`Directorio`, `CantidadMaximaCopias`, `EspacioLibreMinimoMb`). El directorio está fuera del repositorio y del perfil de usuario (D-15).
* **Mecanismo:** `BACKUP DATABASE ... WITH FORMAT, INIT, CHECKSUM, STATS = 10` y `RESTORE VERIFYONLY ... WITH CHECKSUM` por ADO.NET en [`SqlServerEjecutorBackup`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Backups/SqlServerEjecutorBackup.cs). Es una excepción deliberada a "todo por EF Core": `BACKUP` no admite una transacción de usuario y EF no ofrece una API de copias. La ruta viaja como parámetro y el nombre de la base se delimita.
* **Historial:** tabla `REGISTROS_BACKUP` (agregado `RegistroBackup`), con un único registro `EnCurso` a la vez garantizado por índice filtrado. Cada `.bak` tiene un manifiesto `.json` al lado, para reconstruir qué contiene aunque la base se pierda.
* **Permisos (SQL Server Express, D-27):** el motor escribe y lee el `.bak` con la cuenta del servicio (`NT Service\MSSQL$SQLEXPRESS`), no con el usuario de la aplicación. El directorio de respaldos debe dar permisos de modificación a esa cuenta y al usuario de la aplicación (que escribe el manifiesto y calcula el SHA-256); lo configura el script de la Fase 7 del Track 6.3. Un `.bak` en una carpeta a la que el servicio no accede (por ejemplo, Descargas) no se puede restaurar desde ahí: por eso `IArchivosBackup.PrepararParaRestaurarAsync` copia el `.bak` y su manifiesto al directorio de respaldos **antes** de restaurar (la copia la hace el usuario, que sí lee sus carpetas; la copia hereda los permisos del directorio). Si el archivo ya está en el directorio no se copia; si hay otro con el mismo nombre y el mismo SHA-256 se reutiliza; si el contenido difiere, se agrega un sufijo numérico (`_2`) al `.bak` y al `.json`, y el campo `ArchivoBak` del manifiesto copiado se reescribe para que siga coincidiendo. La restauración (y su registro de auditoría) usa la ruta de la copia, no la original.
* **Copia automática diaria (Fase 7, D-28 y D-29):** la tarea programada «Retail POS - Copia de seguridad diaria» ejecuta `Retail.Cli.exe backup` todos los días a las 21:00 (la hora es un parámetro del script, no de `appsettings.json`). Se registra con [`scripts/registrar-tarea-backup.ps1`](file:///c:/Users/lucas/Proyectos/retail/scripts/registrar-tarea-backup.ps1) (como administrador; idempotente; `-WhatIf` para la vista previa; `-Desregistrar` para quitarla sin borrar copias ni login).
  * **Cuenta:** `NT AUTHORITY\SYSTEM` (`LogonType ServiceAccount`): corre sin sesión iniciada y sin contraseñas guardadas. En SQL Server necesita un login propio, que el script crea si falta.
  * **Recuperación de ejecuciones perdidas:** la tarea usa `StartWhenAvailable`: si la PC estaba apagada a las 21:00, la copia corre al encenderla. `MultipleInstances = IgnoreNew` evita superponer ejecuciones y el límite de ejecución es de 2 horas.
  * **Permisos de SQL Server para SYSTEM (mínimo privilegio):** `GRANT CREATE ANY DATABASE` (nivel servidor; `RESTORE VERIFYONLY` lo exige), `db_backupoperator` (`BACKUP DATABASE`), `SELECT` sobre `__EFMigrationsHistory` (estado del esquema) y `SELECT, INSERT, UPDATE` sobre `REGISTROS_BACKUP` (sin `DELETE`: el borrado es lógico). **Ningún permiso sobre `USUARIOS`:** `Retail.Cli backup` consulta solo el esquema (`IEsquemaBaseDatos`), no el estado de los usuarios (`IEstadoSistemaService` materializa a los Gerentes completos, con su `password_hash`); las pruebas demuestran que la cuenta de la tarea no puede leer esa tabla ni su hash. El bloqueo contra restauraciones (`sp_getapplock` sobre `master`) no necesita permiso propio. La lista vive en un único lugar (`$Permisos` del script) y [`PermisosTareaProgramadaIntegracionTests`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Infrastructure.IntegrationTests/Backups/PermisosTareaProgramadaIntegracionTests.cs) la lee y comprueba, con una cuenta de prueba suplantada, que la copia funciona con esos permisos y nada más. `-Desregistrar -RevocarPermisos` ofrece (con confirmación) quitar `CREATE ANY DATABASE` solo si el propio script lo concedió (la tarea registrada lo recuerda en su descripción); es opcional porque otro software del equipo que corra como `SYSTEM` podría necesitarlo.
  * **Los permisos viven dentro de la base de datos:** el usuario `NT AUTHORITY\SYSTEM` y sus `GRANT` forman parte de la base (el login es de la instancia, el usuario y los permisos de objeto no). Una copia tomada **antes** de ejecutar el script no los tiene: al restaurarla la tarea de esa noche fallaría. La restauración lo advierte cuando la vigente tenía el usuario y la copia no (`IRestauradorBaseDatos.VigenteTieneUsuarioDeLaTareaProgramadaAsync` / `IBaseRestaurada.TieneUsuarioDeLaTareaProgramadaAsync`). **Hay que volver a ejecutar `scripts\registrar-tarea-backup.ps1` como administrador después de restaurar una copia, y después de una migración que agregue tablas que use la copia** (hoy solo `REGISTROS_BACKUP`).
  * **Carpeta de respaldos:** el script corta la herencia de `C:\RetailData\Backups` **sin copiar las reglas heredadas** (`SetAccessRuleProtection($true, $false)`; por defecto `C:\` da *Modificar* a «Usuarios autenticados» y *Lectura* a «Usuarios») y agrega de forma explícita Administradores y `SYSTEM` con *Control total* y, con *Modificar*, al servicio del motor y a la cuenta que usa la aplicación (R-6, R-17). Además purga cualquier regla explícita de «Todos», «Usuarios autenticados» y «Usuarios» que haya dejado una ejecución anterior. Las cuentas conocidas se nombran por SID, así que funciona igual en Windows en español que en inglés. La lógica está en [`scripts/RetailPermisos.psm1`](file:///c:/Users/lucas/Proyectos/retail/scripts/RetailPermisos.psm1) y [`ScriptsDePermisosIntegracionTests`](file:///c:/Users/lucas/Proyectos/retail/tests/Retail.Infrastructure.IntegrationTests/Backups/ScriptsDePermisosIntegracionTests.cs) la ejecuta en un `powershell.exe` real y lee la ACL resultante desde C#. (Defecto corregido: copiando las reglas heredadas, `RemoveAccessRule` no las quitaba porque Windows las seguía marcando como heredadas en memoria, y terminaban como reglas explícitas.)
  * **Tarea contra la aplicación instalada (escalada de privilegios):** la tarea corre como `SYSTEM` y apunta directamente al `Retail.Cli.exe` de la aplicación instalada (por defecto `C:\Program Files\Retail POS`, donde se descomprime el ZIP como administrador); **no hay copia aparte**. Así, actualizar la aplicación (reemplazar los archivos de esa carpeta como administrador y ejecutar `Retail.Cli migrar`) actualiza también lo que ejecuta la tarea; con una copia separada, el CLI viejo vería «base más nueva que la app» y la copia nocturna fallaría en silencio. Si el ejecutable estuviera en una carpeta que un usuario común puede reemplazar, cualquiera ejecutaría código como `SYSTEM`; por eso `Get-EscrituraEnInstalacion` (en [`scripts/RetailPermisos.psm1`](file:///c:/Users/lucas/Proyectos/retail/scripts/RetailPermisos.psm1)) hace que el script se niegue a continuar, incluso con `-WhatIf`, si la carpeta, su contenido **o cualquier carpeta superior hasta la raíz del disco** otorga a «Todos», «Usuarios autenticados», «Usuarios» o la cuenta de la aplicación derechos de escritura (en las superiores, los que permiten renombrar o reemplazar: eliminar, eliminar subelementos, cambiar permisos, tomar posesión; «crear carpetas» en la raíz del disco, que Windows da por defecto, no cuenta). No hay excepciones: ninguna subcarpeta de la instalación puede ser escribible sin privilegios. **Registros:** no se escriben en la instalación sino en `%LOCALAPPDATA%\Retail POS\logs` de la cuenta que ejecuta el proceso (regla única en `UbicacionDeLogs`, ver [`SISTEMA_DE_LOGGING.md`](file:///c:/Users/lucas/Proyectos/retail/docs/SISTEMA_DE_LOGGING.md)); la tarea, que corre como `SYSTEM`, escribe en `C:\Windows\System32\config\systemprofile\AppData\Local\Retail POS\logs`, carpeta que solo `SYSTEM` y los administradores pueden escribir. Así un proceso privilegiado nunca escribe donde un usuario sin privilegios podría redirigirlo (p. ej. con un punto de montaje). Migración: si existe la carpeta `%ProgramFiles%\Retail POS\Cli` que creaba la versión anterior del script, se ofrece eliminarla (`ShouldProcess`) después de re-registrar la tarea.
  * **Esperas:** la copia toma el bloqueo compartido esperando hasta 10 segundos (otra copia que arranca toma el exclusivo por milisegundos para cerrar huérfanos, B-0); y, si el Programador de tareas la lanza al encender la PC (`StartWhenAvailable`) antes de que SQL Server acepte conexiones, `Retail.Cli backup` consulta el motor cada 10 segundos hasta 2 minutos antes de rendirse. Es esperar al motor, no reintentar la copia (D-28).
  * **Configuración del script:** `-Instancia`, `-BaseDeDatos` y `-Directorio` salen por defecto del `appsettings.json` que acompaña a `Retail.Cli.exe` (`ConnectionStrings:DefaultConnection` y `BackupSettings:Directorio`, con variables de entorno expandidas); un parámetro explícito tiene prioridad. `-Instancia` se valida con un patrón estricto (sin `;`, `=`, comillas ni espacios).
  * **Copias huérfanas (B-0):** con el bloqueo exclusivo tomado, tanto `EnCurso` como `Exitoso` (el proceso murió verificando) son huérfanas: se cierran como `Fallido` y se borran su `.bak` y su manifiesto parciales. Si el motor aún los tiene abiertos y no se pueden borrar, quedan como residuo no restaurable en el directorio (el registro `Fallido` no vuelve a revisarse): se limpian a mano.
  * **Sesión del motor tras una caída:** si un proceso muere en pleno `BACKUP`, la sesión en el servidor puede persistir unos instantes; una restauración inmediata puede toparse con el reintento acotado del renombrado (`IntentosDeRenombrado`) y fallar de forma segura (la vigente no cambia). Alcanza con repetirla pasados unos segundos.
  * **Sin consola:** `Retail.Cli backup` tolera no tener consola (salida o entrada cerradas, sin Ctrl+C); el resultado queda en `%LOCALAPPDATA%\Retail POS\logs` de la cuenta que ejecuta (para la tarea, la del perfil de `SYSTEM`) y en el historial de la aplicación.

### Siembra de Datos
* **Roles** (`Cajero`, `Encargado`, `Gerente`, `Administrador`): los siembra la migración `AgregarRolAdministradorYCuentasDeUsuario`. Son datos de referencia del esquema y su `id_rol` debe ser el valor del enum (se insertan con `IDENTITY_INSERT` solo si no existen).
* **Primer Gerente:** `Retail.Cli inicializar` (interactivo, con email obligatorio). Ya no existe un usuario `admin` con contraseña fija.
* **Datos de demostración:** `Retail.Cli datos-demo` ejecuta [`SemilleroDatosDemo`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Initialization/SemilleroDatosDemo.cs): un proveedor, siete rubros con sus categorías (Track 6.5, D-25) y marcas, idempotente elemento por elemento. Además deja el redondeo de precios de la demo en **múltiplo de 10 superior** (D-38), salvo que la configuración ya tenga otra política elegida: `historial-demo` y todo precio que se recalcule durante la demostración usan esa política. Sin artículos: la demostración los incorpora importando la planilla del proveedor.
* **Historial de demostración:** `Retail.Cli historial-demo` ejecuta [`SemilleroHistorialDemo`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Initialization/SemilleroHistorialDemo.cs): 6 meses hasta ayer, con artículos, clientes, cajeros, turnos, ventas, cobranzas, pedidos y compras de dos proveedores propios, para no interferir con la importación en vivo. Cada operación pasa por el Dominio; el pasado se fabrica en Infraestructura con `context.Entry(x).Property(...).CurrentValue`, porque el Dominio no admite antedatar. Es una única transacción con semilla de azar fija, y se rechaza si la base ya tiene ventas o turnos, incluso dados de baja. Los costos y los precios de la demostración son pesos enteros (D-38), y el precio respeta la política de redondeo guardada en la base. No genera descuentos: el POS todavía no permite cargarlos. Los cajeros nacen con una contraseña aleatoria: un Gerente la blanquea desde Usuarios.
* **Base de demostración:** [`scripts/iniciar-demo.ps1`](file:///c:/Users/lucas/Proyectos/retail/scripts/iniciar-demo.ps1) define `ConnectionStrings__DefaultConnection` y `BackupSettings__Directorio` solo para su proceso, así que `RetailDemo` y sus copias quedan separadas de la base de trabajo (`-Preparar` la crea y la puebla; `-Migrar` le aplica las migraciones pendientes sin tocar sus datos). Por eso `Retail.Cli migrar` ejecutado a mano, sin esas variables, migra la base de trabajo y no `RetailDemo`. `Retail.App` y `Retail.Cli` leen `appsettings.json` junto al ejecutable y las variables de entorno tienen prioridad sobre él.

### Comando Canónico para Generar Futuras Migraciones
Cuando se añadan columnas o relaciones en etapas posteriores, ejecutar siempre desde la raíz de la solución especificando proyectos exactos para evitar colisiones con compilaciones intermedias de WPF:
```powershell
dotnet ef migrations add <NombreDeLaMigracion> --project src/Retail.Infrastructure/Retail.Infrastructure.csproj --startup-project src/Retail.App/Retail.App.csproj
```

### Migraciones Aditivas (Track 6.8, AU-8)
Una migración de una versión publicada **solo agrega**: tablas, columnas que aceptan nulos o con valor por defecto, índices y restricciones que los datos existentes ya cumplen. Quitar o renombrar una columna o tabla se hace en **dos versiones**: la primera deja de usarla y la segunda la elimina.

**Por qué:** con las actualizaciones automáticas (RF-36), el servidor migra la base primero y las terminales se actualizan después. En ese intervalo, una terminal con la versión anterior trabaja contra la base ya migrada: si la migración quitó o renombró algo que esa versión usa, la terminal falla en pleno mostrador. Una migración aditiva, en cambio, es invisible para la versión anterior.

| Cambio buscado | Versión N (esta) | Versión N+1 |
| :--- | :--- | :--- |
| Columna nueva obligatoria | Se agrega con valor por defecto (o nula) y el código la completa | Se vuelve `NOT NULL` si hace falta |
| Renombrar una columna | Se agrega la nueva, el código escribe en las dos y lee la nueva | Se quita la vieja |
| Quitar una tabla o columna | El código deja de usarla | Se quita |

---

## 🧩 Snippets Canónicos para Agentes

### 1. Consulta Optimizada de Lectura (Read Side / Push-Down to SQL)
```csharp
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Articulos;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Application.Services;

public class CatalogoQueryService(RetailDbContext context)
{
    public async Task<IReadOnlyList<ArticuloListadoDto>> BuscarArticulosAsync(
        string? termino, 
        int pagina, 
        int tamanoPagina, 
        CancellationToken ct = default)
    {
        var query = context.Articulos.AsNoTracking(); // 1. Sin tracking de cambios en RAM

        if (!string.IsNullOrWhiteSpace(termino))
        {
            // 2. Push-down to SQL con Like traducible
            query = query.Where(a => EF.Functions.Like(a.Descripcion, $"%{termino}%") 
                                  || a.CodigoBarras == termino);
        }

        // 3. Proyección directa a DTO (solo viajan las columnas requeridas)
        return await query
            .OrderBy(a => a.Descripcion)
            .Skip((pagina - 1) * tamanoPagina)
            .Take(tamanoPagina)
            .Select(a => new ArticuloListadoDto
            {
                Id = a.Id,
                CodigoBarras = a.CodigoBarras,
                Descripcion = a.Descripcion,
                PrecioVenta = a.PrecioVenta,
                StockActual = a.StockActual
            })
            .ToListAsync(ct);
    }
}
```

### 2. Mutación Transaccional con Agregado y Unit of Work (Write Side)
Versión resumida de [`VentaService.RegistrarVentaAsync`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Services/VentaService.cs) (la implementación real también valida el DTO, el precio contra el catálogo y la cuenta corriente). El orden importa: **primero todo lo que puede fallar, después las mutaciones** (Ley 9).

```csharp
public async Task<VentaResponseDto> RegistrarVentaAsync(CrearVentaDto dto, CancellationToken ct = default)
{
    // 1. Cargar agregados con tracking: los artículos en UNA consulta (Contains → OPENJSON)
    var turno = await _turnoRepository.GetByIdAsync(dto.IdTurno, ct);
    var ids = dto.Items.Select(i => i.IdArticulo).Distinct().ToList();
    var articulosPorId = (await _articuloRepository.FindAsync(a => ids.Contains(a.Id), includeDeleted: false, ct))
        .ToDictionary(a => a.Id);

    // 2. Armar la raíz: el agregado calcula sus totales y valida que los pagos cubran el total
    var venta = Venta.Registrar(dto.IdTurno, dto.IdUsuario, dto.IdCliente);
    foreach (var item in dto.Items)
    {
        venta.AgregarItem(item.IdArticulo, item.Cantidad, articulosPorId[item.IdArticulo].PrecioVenta);
    }
    foreach (var pago in dto.Pagos)
    {
        venta.ImputarPago(pago.MedioPago, pago.Monto, pago.ReferenciaPago);
    }
    venta.ValidarCierre();

    // 3. Verificar el stock de TODOS antes de descontar cualquiera (sin mutar)
    foreach (var detalle in venta.Detalles)
    {
        articulosPorId[detalle.IdArticulo].VerificarStockDisponible(detalle.Cantidad);
    }

    // 4. Mutaciones: ya no pueden fallar por reglas de negocio
    foreach (var detalle in venta.Detalles)
    {
        articulosPorId[detalle.IdArticulo].DescontarStock(detalle.Cantidad);
    }
    turno!.ImputarVenta(venta.TotalEfectivo, venta.TotalElectronico);
    await _ventaRepository.AddAsync(venta, ct);

    // 5. Un único SaveChanges = una transacción; si falla, la Unit of Work limpia el contexto de la pantalla
    await _unitOfWork.SaveChangesAsync(ct);

    // 6. Una unidad de trabajo por venta (D-15): la próxima venta lee stock y rowversion frescos
    _unitOfWork.DescartarCambios();

    return MapearRespuesta(venta);
}
```

---

## 🧭 Catálogo de Archivos Clave de Persistencia

| Archivo | Capa | Rol Arquitectónico |
| :--- | :--- | :--- |
| [`BaseEntity.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Common/BaseEntity.cs) | `Retail.Domain` | Entidad base con `Id`, timestamps de auditoría y método `MarkAsDeleted()`. |
| [`IAggregateRoot.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Common/IAggregateRoot.cs) | `Retail.Domain` | Interfaz marcadora para delimitar consistencia transaccional DDD. |
| [`IRepository.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Interfaces/Persistence/IRepository.cs) | `Retail.Application` | Contrato genérico de persistencia restringido a `where T : BaseEntity, IAggregateRoot`. |
| [`IUnitOfWork.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Interfaces/Persistence/IUnitOfWork.cs) | `Retail.Application` | Abstracción para control transaccional atómico, confirmación de cambios y descarte de cambios tras un guardado fallido (Ley 9). |
| [`RetailDbContext.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Context/RetailDbContext.cs) | `Retail.Infrastructure` | Contexto de EF Core 8 con filtros globales de Soft Delete e intercepción de borrado. |
| [`Repository.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Repositories/Repository.cs) | `Retail.Infrastructure` | Implementación genérica de acceso a datos para Raíces de Agregado. |
| [`UnitOfWork.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Repositories/UnitOfWork.cs) | `Retail.Infrastructure` | Coordinador transaccional sobre `RetailDbContext`; traduce `DbUpdateConcurrencyException` a `ConflictoDeConcurrenciaException`. |
| [`ArticuloConfiguration.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Configurations/ArticuloConfiguration.cs) | `Retail.Infrastructure` | Configuración Fluent API de artículo con índice único filtrado (`[codigo_barras] IS NOT NULL AND [deleted_at] IS NULL`). |
| [`DbInitializer.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Initialization/DbInitializer.cs) | `Retail.Infrastructure` | Semillero idempotente de roles, usuario `admin`, categorías, marcas y 20 artículos. |
| [`RetailDbContextModelSnapshot.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Migrations/RetailDbContextModelSnapshot.cs) | `Retail.Infrastructure` | Foto satelital de las 19 entidades generada por la herramienta CLI de EF Core. |
