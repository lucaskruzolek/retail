# Formato de planilla recordado por proveedor

**Rama:** `feat/formato-planilla-proveedor` · **Requisitos:** `RF-07`, `IU-05` (mapeo dinámico de columnas)
**Precedente:** M-75 (`Proveedor.ClasificaCatalogo`, preferencia de importación guardada en el proveedor)

## Problema

Los distribuidores casi nunca cambian el formato de sus planillas, pero el diálogo
[`ImportarPlanillaDialog`](../../src/Retail.App/Views/Dialogs/ImportarPlanillaDialog.xaml) arranca siempre con los
valores fijos (`CODIGO`, `EAN`, `DESCRIPCION`, `PRECIO`, `RUBRO`, `CATEGORIA`, `MARCA`, fila 1). El gerente vuelve
a escribir el mismo mapeo en cada importación.

## Decisiones

| Id | Decisión | Motivo |
| :--- | :--- | :--- |
| FP-1 | El formato es un **objeto de valor** `FormatoPlanilla` dentro del agregado `Proveedor`, persistido con `OwnsOne` en columnas de `PROVEEDORES`. | No tiene identidad propia; se reemplaza entero. Sin tabla nueva (se descartan tabla 1:N, columna JSON y guardado del lado cliente). |
| FP-2 | Se persisten las 7 columnas y la fila de encabezado. No se persisten `ExtensionArchivo` (sale del archivo) ni `IdProveedor`. | `ClasificarCatalogo` ya se guarda (M-75). |
| FP-3 | `Proveedor.FormatoPlanilla` es **nulable**: `null` = nunca se importó (el diálogo usa los valores por defecto); no nulo con `ColumnaCodigoBarras == null` = la planilla no trae EAN (el diálogo lo deja vacío). | Distinguir "sin configurar" de "configurado sin esa columna". |
| FP-4 | El formato se recuerda **dentro de la misma unidad de trabajo que la importación**, igual que M-75. Si el parser falla, no se guarda nada. | Atomicidad: solo se recuerda un formato que funcionó. Si el proveedor cambia la planilla, la próxima importación exitosa lo reemplaza. |
| FP-5 | No hay botón "Restablecer valores por defecto" ni edición del formato desde el ABM de proveedores. | Decisión del estudiante (2026-12-02) y YAGNI. |
| FP-6 | No se modifica XAML. | El cambio en la interfaz es solo la precarga en el ViewModel. |

## Diseño

```mermaid
classDiagram
    class Proveedor {
        <<AggregateRoot>>
        +ClasificaCatalogo
        +FormatoPlanilla? FormatoPlanilla
        +RecordarFormatoPlanilla(FormatoPlanilla)
    }
    class FormatoPlanilla {
        <<ValueObject>>
        +ColumnaCodigo
        +ColumnaDescripcion
        +ColumnaPrecioCosto
        +ColumnaCodigoBarras?
        +ColumnaRubro?
        +ColumnaCategoria?
        +ColumnaMarca?
        +FilaEncabezado
        +Crear(...)
    }
    Proveedor *-- "0..1" FormatoPlanilla
```

## Pasos

| Paso | Capa | Archivos | Contenido | Tests |
| :---: | :--- | :--- | :--- | :--- |
| 1 | Dominio | Nuevo `ValueObjects/FormatoPlanilla.cs`; `Entities/Proveedor.cs` | `FormatoPlanilla.Crear(...)` recorta espacios, exige las 3 columnas obligatorias, un largo máximo de 100 y `FilaEncabezado >= 1` (`DomainException`); las opcionales vacías pasan a `null`. `Proveedor.RecordarFormatoPlanilla(formato)` | `FormatoPlanillaTests`, casos nuevos en `ProveedorTests` |
| 2 | Aplicación | `DTOs/Proveedores/ProveedorDto.cs`, nuevo `DTOs/Proveedores/FormatoPlanillaDto.cs`, `Services/ProveedorService.cs` | El DTO expone `FormatoPlanilla` (nulable). `ImportarPlanillaProveedorAsync` llama a `RecordarFormatoPlanilla` junto a `ConfigurarClasificacionDelCatalogo`; las lecturas de proveedores lo proyectan | Importación exitosa recuerda el formato; una que falla en el parseo no guarda |
| 3 | Infraestructura | `Persistence/Configurations/ProveedorConfiguration.cs`, migración `FormatoPlanillaProveedor` | `OwnsOne` a columnas nulables `formato_columna_codigo`, …, `formato_fila_encabezado` | Ida y vuelta: guardar, releer en un contexto nuevo, `null` cuando no hay formato |
| 4 | UI | `ViewModels/Proveedores/ImportarPlanillaViewModel.cs` | `Inicializar` precarga desde `proveedor.FormatoPlanilla` si existe; si no, los valores por defecto actuales | Prueba de ViewModel para los dos casos |
| 5 | Documentación | `docs/MAPA_DEL_PROYECTO.md`, `docs/DER.mmd` | Indexar el objeto de valor y las columnas nuevas | — |
