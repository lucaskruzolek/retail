# Módulo 5.5: Ventas, Facturación Opcional y Factura en PDF

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Etapa:** 5 (Presupuestos y ARCA) | **Depende de:** Módulo 5.2 (facturación ARCA, PR #85) | **Decisiones:** VF-01 a VF-20 | **Fases:** V0 a V6
**Requisitos nuevos (propuestos):** RF-31, RF-32, RF-33, IU-15 | **Requisitos modificados:** RF-16, RF-18, IU-02, IU-07

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :--- |
| V0 | Documentación: este plan, ERS (RF-31 a RF-33, IU-15, cambios en RF-16, RF-18, IU-02 e IU-07), roadmap de la etapa y mapa | ✅ Hecha (2026-12-01) |
| V1 | Dominio y persistencia: política de facturación y datos del emisor en `ConfiguracionComercial`, regla de la sugerencia, migración | ✅ Hecha (2026-12-01, junto con V2) |
| V2 | Aplicación: facturación opcional en el cobro, facturación posterior, consulta de ventas, datos de la factura en PDF | ✅ Hecha (2026-12-01) |
| V3 | Infraestructura: consulta de ventas en SQL, exportador de la factura en PDF (QuestPDF + QRCoder) | ✅ Hecha (2026-12-01) |
| V4 | UI del cobro: check **Facturar** y arreglo del check **Imprimir ticket** | ✅ Hecha (2026-12-01) |
| V5 | UI de consulta: pantalla **Ventas** (IU-15), enlaces desde Caja y Consola fiscal, datos del emisor en Ajustes | ✅ Hecha (2026-12-01); sin filtro por cliente (no hay un control existente para elegirlo) |
| V6 | Cierre: verificación Release, capturas, mapa y PR | ✅ Hecha (2026-12-01) |

---

## 2. Problema

El módulo 5.2 factura **toda** venta cuando el comercio tiene CUIT cargado (FE-31, FE-33), y ofrece una sola pantalla fiscal: la Consola, que lista únicamente lo que ARCA no autorizó (IU-07). Eso deja tres huecos:

1. **No se puede elegir si una venta se factura.** El cajero no tiene forma de cobrar sin emitir.
2. **Una venta no facturada no se puede facturar después.** Tampoco se puede corregir el receptor, como en el caso del cliente que compró como Consumidor Final y vuelve a pedir la factura a su nombre.
3. **Una factura autorizada en el cobro no se puede volver a ver ni reimprimir.** RF-18 promete la reimpresión, pero hoy solo la ofrece la Consola, que no lista los autorizados. Tampoco hay una factura en PDF para enviarle al cliente.

### Hallazgo durante el diagnóstico

El check **Imprimir ticket** del modal de cobro (`CobroModalViewModel.ImprimirTicket`) **no tiene efecto**:
- `VentaDialogService.MostrarCobroModalAsync` devuelve solo los pagos;
- `VentaService.RegistrarVentaAsync` imprime siempre.

El check **Facturar** sigue el mismo camino, así que ambos se resuelven juntos (VF-04).

---

## 3. Organización de las Pantallas

Cada pantalla responde **una** pregunta (SRP aplicado a la interfaz):

| Pantalla | Pregunta | Quién | Cambio en este módulo |
| :--- | :--- | :--- | :--- |
| Punto de venta (IU-02) | ¿Cómo cobro esta venta? | Operadores | Check **Facturar** en el cobro |
| **Ventas (IU-15, nueva)** | ¿Qué se vendió y qué hago con esa venta? | Operadores | Listado con estado fiscal; facturar, descargar el PDF y reimprimir |
| Caja y turnos | ¿Cómo cerró la caja? | Operadores | Botón **Ver ventas del turno** |
| Consola fiscal (IU-07) | ¿Qué falló con ARCA? | Gerente | Enlace **Ver venta**; sigue sin listar ventas no facturadas |
| Tablero | ¿Cómo va el negocio? | Gerente | Sin cambios: solo agregados, sin acciones por venta |

```mermaid
flowchart LR
    subgraph VENTAS["Sección Ventas"]
        POS["Punto de venta<br/>check Facturar"]
        HV["<b>Ventas (IU-15)</b><br/>facturar · PDF · reimprimir"]
        CAJA["Caja y turnos"]
    end
    subgraph ADMIN["Administración"]
        CF["Consola fiscal<br/>excepciones de ARCA"]
    end
    TAB["Tablero<br/>análisis"]

    POS -- "registra" --> HV
    CAJA -- "Ver ventas del turno" --> HV
    CF -- "Ver venta" --> HV
    TAB -. "sin acciones por venta" .- HV
```

**Alternativas descartadas:**
- **Una pestaña dentro de Caja y turnos:** ata la consulta al turno, y el Gerente no podría buscar por cliente o por fecha.
- **Acciones en la grilla del Tablero:** el Tablero es solo del Gerente y es de análisis.
- **Ampliar la Consola con todas las ventas:** las excepciones se perderían entre las filas normales.

---

## 4. Decisiones

| ID | Decisión | Estado | Justificación |
| :--- | :--- | :--- | :--- |
| VF-01 | **"No facturada" no es un estado del comprobante:** es una venta **sin** `ComprobanteFiscal`. No se agrega ningún valor a `EstadoComprobanteFiscalEnum` | Cerrada (2026-12-01) | Un estado nuevo obligaría a crear filas para ventas que no se documentan. La ausencia de la fila ya expresa el hecho, y el índice único sobre `IdVenta` sigue garantizando una factura por venta |
| VF-02 | **Política de facturación configurable** en `ConfiguracionComercial` (`PoliticaFacturacionEnum`): `SiempreFacturar`, que es el valor de fábrica, `SegunMedioDePago` o `Manual` (agregada el 2026-12-22: check desmarcado y sin recálculo, también con receptor Responsable Inscripto). La cambia el Gerente en Ajustes | Cerrada (opción B, 2026-12-01) | El comportamiento para efectivo y transferencia queda como una decisión explícita y visible del comercio, no del software. Ver §11 |
| VF-03 | **Sugerencia del check** según la política, como regla pura del Dominio (`ReglasComprobanteFiscal.SugerirFacturacion`): con `SiempreFacturar`, siempre marcado. Con `SegunMedioDePago`, marcado si algún pago no es `Efectivo` ni `TransferenciaQr`; así los pagos con tarjeta, los mixtos con tarjeta y la cuenta corriente quedan marcados. Si el receptor es Responsable Inscripto, siempre marcado. **Modificada por LQ-20 (Módulo 5.10, 2026-12-29):** con todos los pagos en cuenta corriente, desmarcado | Cerrada (2026-12-01) | La política se testea sin UI. Pago mixto y cuenta corriente quedan marcados porque son pagos trazables o el cliente está identificado |
| VF-04 | El modal de cobro devuelve un **`ResultadoCobro`** (pagos, imprimir ticket y facturar), y `CrearVentaDto` suma `ImprimirTicket` y `Facturar`. `VentaService` respeta ambos | Cerrada (2026-12-01) | Arregla el hallazgo de §2 con el mismo cambio que necesita el check nuevo |
| VF-05 | El check es una **sugerencia**: si el cajero lo toca, cambiar después el medio de pago **no** lo vuelve a calcular | Cerrada (2026-12-01) | No pisar una decisión explícita del usuario |
| VF-06 | Con **Facturar desmarcado** el cobro no valida FE-10 (punto de venta), FE-20 (tope de Consumidor Final) ni FE-21 (RI sin CUIT), y no llama a ARCA | Cerrada (2026-12-01) | Esas reglas protegen la emisión. Sin emisión no hay nada que validar, y el cobro es inmediato (sin la espera de FE-11) |
| VF-07 | **Facturación posterior** (`IFiscalService.FacturarVentaAsync(idActor, idVenta, idClienteReceptor?)`): crea el comprobante `PendienteDeEmision` y emite con el mismo presupuesto de tiempo que el cobro. Si ARCA falla, el comprobante pasa a la Consola como cualquier otro | Cerrada (2026-12-01) | Reutiliza la emisión, la conciliación y el reintento de 5.2: no hay un segundo camino de emisión |
| VF-08 | **El receptor se puede cambiar al facturar después.** Se elige con el modal de selección de cliente que ya existe (`MostrarSeleccionarClienteModalAsync`), y valen FE-20 y FE-21 contra el receptor elegido | Cerrada (2026-12-01) | Caso habitual del mostrador. El receptor ya vive en el comprobante como *snapshot* (`ReceptorFiscal`), así que no hace falta tocar la venta |
| VF-09 | **La venta no cambia de cliente** cuando la factura sale a otro receptor: `Venta.IdCliente` sigue siendo quien compró | Cerrada (2026-12-01) | La cuenta corriente, los reportes y el historial del cliente dependen de `Venta.IdCliente`. La factura documenta al receptor fiscal, que puede ser otro |
| VF-10 | Si la venta tiene un **pago en cuenta corriente**, el receptor de la factura posterior queda fijo en el cliente de la venta | Cerrada (2026-12-01) | Facturarle a un tercero una deuda que está en la cuenta de otro cliente confunde la cobranza. Si alguna vez hace falta, se decide aparte |
| VF-11 | **Fecha del comprobante = día de la emisión**, también en la facturación posterior | Cerrada (2026-12-01) | Es siempre válida ante ARCA y no requiere la regla de "hasta 5 días hacia atrás". Antedatar no aporta nada a una factura que se emite después (YAGNI) |
| VF-12 | **Punto de venta de la factura posterior = el de la terminal desde la que se factura** (`ITerminalLocal`), no el de la terminal de la venta | Cerrada (2026-12-01) | El comprobante se genera en esa PC. El número se reserva en la base (FE-12), así que no depende del sidecar de la terminal original |
| VF-13 | **Alcance del Cajero en Ventas:** solo las ventas del **turno abierto de su terminal**, tanto para ver como para facturar. El Gerente ve y factura cualquier venta. **La regla vive en Aplicación**, no solo en la vista | Cerrada (2026-12-01) | Seguridad en la frontera: la UI puede ocultar, pero el servicio es el que decide |
| VF-14 | **Datos del emisor en `ConfiguracionComercial`:** razón social, domicilio comercial, número de Ingresos Brutos y fecha de inicio de actividades, editables en Ajustes. Los exige la RG 1415 en el comprobante | Cerrada (2026-12-01) | Una sola fuente de verdad en la base, igual que el CUIT (FE-34). El membrete del ticket (`TicketPrinterOptions`) queda como está: unificarlo está fuera de alcance |
| VF-15 | Los datos del emisor **no bloquean la emisión**, porque ARCA no los pide. Sí son **obligatorios para descargar el PDF**: si faltan, el botón avisa "Complete los datos del emisor en Ajustes" | Cerrada (2026-12-01) | Un comercio que ya factura no deja de facturar por la actualización, y no se genera un PDF incompleto |
| VF-16 | **Factura en PDF** con QuestPDF (ya instalado) y **QRCoder** (aprobado el 2026-12-01) para la imagen del QR, a partir del contenido que ya genera `CodigoQrFiscal` (RG 4892). Formato A4, copia "ORIGINAL" | Cerrada (QRCoder aprobado) | Reutiliza el motor de PDF de presupuestos y listas. QRCoder tiene licencia MIT, no tiene dependencias y genera PNG sin `System.Drawing` |
| VF-17 | **Contenido del PDF según el tipo:** la **A** lleva alícuota por renglón, neto gravado, IVA por alícuota, exento y total. La **B** lleva precios con IVA, total y la leyenda de IVA contenido (Ley 27.743). La **C** lleva precios finales y total | Cerrada (2026-12-01) | Mismo desglose que el ticket fiscal (F4), calculado con `DesgloseIva` sobre los renglones guardados |
| VF-18 | **Diseño propio del PDF**, con los tokens del sistema de diseño. La imagen de referencia del estudiante se usa solo para saber **qué campos** lleva el comprobante. **No se usa el logo de ARCA**: se imprime el texto "Comprobante autorizado" | Cerrada (2026-12-01) | La referencia pertenece a otro software, y el uso del logo no está confirmado |
| VF-19 | **Consulta de ventas paginada en SQL** (`IVentaQueryService`), con proyección a DTO y `AsNoTracking` (Ley 8). Filtros: turno, rango de fechas, estado fiscal (incluye "No facturada" como `comprobante == null`), cliente y número de venta | Cerrada (2026-12-01) | Mismo patrón que `ComprobanteFiscalQueryService` |
| VF-20 | **Ventas no tiene atajo de teclado F**: se abre desde la navegación, igual que Listas y Catálogos | Cerrada (corregida en V0) | La propuesta original era F7, pero F3, F7 y F8 los usa el POS (*Guardar como*, *Cargar* y *Limpiar venta*): un atajo global los pisaría mientras se cobra |

---

## 5. Modelo de Dominio

### 5.1 Estados fiscales de una venta (vista de lectura)

```mermaid
stateDiagram-v2
    [*] --> NoFacturada: cobro sin "Facturar" (VF-06)
    [*] --> PendienteDeEmision: cobro con "Facturar"
    NoFacturada --> PendienteDeEmision: "Facturar esta venta" (VF-07)
    PendienteDeEmision --> Autorizado
    PendienteDeEmision --> Incierto
    PendienteDeEmision --> Rechazado
    Incierto --> Autorizado: conciliación
    Rechazado --> Autorizado: reintento
    Autorizado --> [*]
    note left of NoFacturada: Sin fila en COMPROBANTES_FISCALES (VF-01)
```

`EstadoFiscalVentaEnum` es un enum **de Aplicación**, solo para la lectura: `NoFacturada`, `Pendiente`, `Incierto`, `Rechazada`, `Autorizada`. El Dominio no lo conoce: para el Dominio, una venta sin comprobante es simplemente eso.

### 5.2 Cambios por elemento

| Elemento | Cambio |
| :--- | :--- |
| `Enums/PoliticaFacturacionEnum.cs` (nuevo) | `SiempreFacturar = 0`, `SegunMedioDePago = 1`, `Manual = 2` |
| `Entities/ConfiguracionComercial.cs` | `PoliticaFacturacion` y `CambiarPoliticaFacturacion(...)`. Datos del emisor: `RazonSocialEmisor`, `DomicilioComercialEmisor`, `IngresosBrutosEmisor`, `InicioActividadesEmisor` (`DateOnly?`), con `CambiarDatosEmisor(...)` validado. Propiedad derivada `TieneDatosEmisorCompletos` (VF-15) |
| `Common/ReglasComprobanteFiscal.cs` | `SugerirFacturacion(PoliticaFacturacionEnum, IEnumerable<MedioPagoEnum>, CondicionIvaEnum? receptor)` (VF-03) |

### 5.3 Invariantes

- Una venta tiene **como máximo un** comprobante fiscal: lo garantiza el índice único `IdVenta` que ya existe. Si dos terminales facturan a la vez, la base lo impide y el servicio lo informa como conflicto.
- No se factura una venta de **total cero** (FE-30).
- No se factura nada con la **facturación inactiva** (sin CUIT, FE-31).
- Inicio de actividades: no puede ser una fecha futura. Ingresos Brutos: texto de 1 a 20 caracteres, porque el formato cambia según la provincia.

---

## 6. Contratos de Aplicación

| Contrato | Cambio |
| :--- | :--- |
| `DTOs/Ventas/CrearVentaDto` | `bool ImprimirTicket = true`, `bool Facturar = true` (VF-04) |
| `Interfaces/Services/IFiscalService` | `Task<ComprobanteFiscalDto?> FacturarVentaAsync(int idActor, int idVenta, int? idClienteReceptor, CancellationToken)` (VF-07 a VF-13) |
| `Interfaces/Persistence/IVentaQueryService` (nuevo) | `Task<VentasPaginadasDto> ListarAsync(ConsultaVentasDto, CancellationToken)` (VF-19) |
| `Interfaces/Services/IVentaConsultaService` (nuevo) | Aplica el alcance por rol (VF-13) sobre `IVentaQueryService` |
| `DTOs/Ventas/ConsultaVentasDto`, `VentaFilaDto`, `VentasPaginadasDto` (nuevos) | Filtros y fila: número, fecha, cliente, total, medios, `EstadoFiscalVentaEnum`, tipo y número del comprobante, CAE |
| `DTOs/Ventas/EstadoFiscalVentaEnum` (nuevo) | Ver §5.1 |
| `Interfaces/Infrastructure/IExportadorFacturaPdf` (nuevo) | `Task ExportarAsync(FacturaPdfDto, string ruta, CancellationToken)` |
| `DTOs/Fiscal/FacturaPdfDto` (nuevo) | Emisor, receptor, renglones, desglose, CAE, vencimiento y contenido del QR |
| `Interfaces/Services/IFiscalService` | `Task<FacturaPdfDto> ObtenerFacturaPdfAsync(int idActor, int idVenta, CancellationToken)`: exige comprobante `Autorizado` y datos del emisor completos (VF-15) |
| `IConfiguracionComercialService` + `DatosFiscalesComercioDto` y `CambiarDatosFiscalesDto` | Política de facturación y datos del emisor, con su validador FluentValidation |

---

## 7. Flujos

### 7.1 Cobro con el check Facturar (RF-31)

```mermaid
sequenceDiagram
    participant C as Cajero
    participant M as CobroModalViewModel
    participant POS as PosViewModel
    participant VS as VentaService
    participant FS as FiscalService
    M->>M: Sugerir check (VF-03) según la política y los pagos
    C->>M: Confirma (puede cambiar el check, VF-05)
    M-->>POS: ResultadoCobro(pagos, imprimir, facturar)
    POS->>VS: RegistrarVentaAsync(dto con Facturar e ImprimirTicket)
    alt Facturar
        VS->>VS: FE-10/FE-20/FE-21 → venta + comprobante Pendiente (FE-33)
        VS->>FS: Emitir dentro del presupuesto (FE-11)
    else No facturar
        VS->>VS: Solo la venta (VF-06): sin validaciones fiscales ni ARCA
    end
    opt ImprimirTicket
        VS->>VS: Imprimir ticket (fiscal o "No válido como factura")
    end
```

### 7.2 Facturar una venta después (RF-32)

```mermaid
sequenceDiagram
    participant U as Cajero/Gerente
    participant V as VentasViewModel
    participant FS as FiscalService
    participant DB as Base
    U->>V: "Facturar esta venta"
    V->>V: ¿Cambiar el receptor? → modal de selección de cliente (VF-08)
    V->>FS: FacturarVentaAsync(idActor, idVenta, idClienteReceptor)
    FS->>FS: Alcance por rol (VF-13), total > 0, facturación activa, sin comprobante previo
    FS->>FS: Receptor fijo si hay cuenta corriente (VF-10); FE-20 y FE-21 contra el receptor
    FS->>DB: Comprobante Pendiente con el punto de venta de esta terminal (VF-12)
    Note over DB: El índice único IdVenta impide la doble factura
    FS->>FS: Emitir (mismo camino que el cobro)
    FS-->>V: Autorizado → aviso con el CAE / otro estado → "Ver en la Consola"
```

---

## 8. Plan por Fase

Cada fase compila y deja los tests en verde. Se revisa antes de pasar a la siguiente (CLAUDE.md §3).

### V0 — Documentación
- **ERS:**
  - **RF-31:** facturación opcional por venta y política configurable.
  - **RF-32:** facturación posterior con cambio de receptor.
  - **RF-33:** factura en PDF.
  - **IU-15:** pantalla Ventas.
  - **RF-16:** "cada venta que se elige facturar".
  - **RF-18:** la reimpresión de autorizados pasa a IU-15.
  - **IU-02:** el check del cobro.
  - **IU-07:** el enlace Ver venta.
- **Planes y mapa:** en el plan 5.2, FE-31 y FE-33 pasan a referenciar VF-02 y VF-06. Se suma el módulo 5.5 en `etapa-5-presupuestos-arca.md` y en el mapa.

### V1 — Dominio y persistencia (`Retail.Domain`, `Retail.Infrastructure`)
- **Archivos:**
  - `PoliticaFacturacionEnum` y los cambios en `ConfiguracionComercial` y `ReglasComprobanteFiscal` (§5.2).
  - `ConfiguracionComercialConfiguration` (columnas nuevas, longitudes) y la migración **`FacturacionOpcionalYDatosEmisor`**, con `SiempreFacturar` como valor por defecto en las filas existentes.
- **Tests:**
  - `ConfiguracionComercialTests`: política inválida y datos del emisor válidos e inválidos (fecha futura, IIBB vacío o largo).
  - `ReglasComprobanteFiscalTests.SugerirFacturacion_*`: tabla de casos con efectivo, transferencia, débito, crédito, mixto, cuenta corriente, receptor RI y las dos políticas.
  - `ConfiguracionComercialPersistenciaTests`: ida y vuelta de las columnas nuevas.

### V2 — Aplicación (`Retail.Application`)
- **Archivos:**
  - `CrearVentaDto` (VF-04).
  - `VentaService`:
    - imprime solo si `ImprimirTicket`;
    - con `Facturar = false`, saltea `PrepararDatosFiscalesAsync` y la emisión (VF-06).
  - `FiscalService`:
    - `FacturarVentaAsync` (VF-07 a VF-13);
    - `ObtenerFacturaPdfAsync`;
    - traducción del índice único violado a `DomainException` ("La venta ya tiene comprobante").
  - `IVentaConsultaService` y `VentaConsultaService` (VF-13), con los DTO y el enum de §6.
  - `ConfiguracionComercialService` con su validador.
- **Tests:**
  - `VentaServiceTests`:
    - `RegistrarVentaAsync_SinFacturar_NoCreaComprobanteNiValidaPuntoDeVenta`;
    - `RegistrarVentaAsync_SinImprimirTicket_NoImprime`.
  - `FiscalServiceTests.FacturarVentaAsync_*`:
    - venta ya facturada;
    - total cero;
    - facturación inactiva;
    - Cajero sobre una venta de otro turno;
    - cambio de receptor;
    - receptor fijo con cuenta corriente;
    - FE-20 contra el receptor elegido;
    - punto de venta de la terminal local.
  - `VentaConsultaServiceTests`: el Cajero queda forzado a su turno abierto.

### V3 — Infraestructura (`Retail.Infrastructure`)
- **Archivos:**
  - `Persistence/Services/VentaQueryService.cs`: *left join* con los comprobantes, filtro "No facturada" traducido a SQL y paginación.
  - `Facturas/ExportadorFacturaPdf.cs` y `ContenidoFacturaPdf.cs` (QuestPDF), y `Hardware/ImagenQrFiscal.cs` (QRCoder → PNG).
  - NuGet **QRCoder** en `Retail.Infrastructure.csproj`.
- **Tests:**
  - `VentaQueryServiceTests` contra SQL Server: filtros, orden, paginación y estado fiscal.
  - `ExportadorFacturaPdfTests`: el PDF se genera para A, B y C y contiene el CAE, los totales y el desglose esperados, con el texto extraído como en `ExportadorPresupuestoPdfTests`.
  - `ImagenQrFiscalTests`: devuelve un PNG válido.

### V4 — UI del cobro (`Retail.App`)
- **Coordinación previa:** el estudiante tiene cambios sin commitear en `PosViewModel.cs` y `PosView.xaml`. Esta fase empieza **después** de que esos cambios entren a `main`.
- **Archivos:**
  - `CobroModalViewModel`: propiedad `Facturar` con la sugerencia (VF-03) y la marca "tocado por el cajero" (VF-05).
  - `CobroModalDialog.xaml`: check **Facturar** junto a **Imprimir ticket**, oculto si la facturación está inactiva.
  - `IVentaDialogService` y `VentaDialogService`: devuelven `ResultadoCobro`.
  - `PosViewModel`: pasa los dos checks a `CrearVentaDto`.
- **Tests:**
  - `CobroModalViewModelTests`: sugerencia por política y medio de pago, y que el valor tocado no se pise.
  - `PosViewModelTests`: el DTO lleva los checks.
  - Prueba de humo y captura del modal de cobro con el check.

### V5 — UI de consulta (`Retail.App`)
- **Archivos:**
  - Pantalla Ventas: `Views/Pages/VentasView.xaml(.cs)`, `ViewModels/Ventas/VentasViewModel.cs`, `VentaFilaViewModel.cs`. Grilla con `DataGridListadoStyle`, filtro de estado en la cabecera (`FiltroColumna`), paginación y acciones por fila con BoxIcons.
  - `Services/VentaDialogService`: guardar el PDF con `SaveFileDialog`, igual que presupuestos.
  - Navegación: `RegistroNavegacion` con la entrada `ventas-historial` (Operadores, sin atajo F, VF-20).
  - Enlaces: **Ver ventas del turno** en `CajaView` y **Ver venta** en `ConsolaFiscalView`.
  - Ajustes: `DatosFiscalesViewModel` y `AjustesView.xaml` suman la política de facturación y los datos del emisor.
  - `App.xaml.cs`: registro DI de los ViewModels nuevos (zona compartida, Ley 10).
- **Tests:**
  - `VentasViewModelTests`:
    - las acciones se habilitan según el estado;
    - el Cajero no ve el filtro de fechas;
    - facturar con cambio de receptor;
    - aviso si faltan los datos del emisor.
  - Pruebas de humo STA, capturas `VentasView` y `AjustesView_Facturacion` actualizadas, `audit-xaml.ps1`.

### V6 — Cierre
Verificación Release completa (AGENTS.md), mapa, memoria y PR. Esperar CI en verde antes del merge.

---

## 9. Riesgos

| Riesgo | Impacto | Mitigación |
| :--- | :--- | :--- |
| R-1: dos terminales facturan la misma venta a la vez | Alto: doble factura | Índice único `IdVenta`; el servicio traduce la violación a un mensaje claro (§5.3) |
| R-2: conflictos con los cambios en curso del estudiante en `PosViewModel` y `PosView` | Medio | V4 empieza después de que esos cambios estén en `main` |
| R-3: comercios que ya facturan, sin datos del emisor tras la migración | Bajo | VF-15: siguen emitiendo; solo el PDF pide completar Ajustes |
| R-4: el filtro "No facturada" materializado en memoria | Medio (RNF-03) | Se traduce a SQL (`comprobante == null` en el *left join*); test de integración |
| R-5: QR ilegible al imprimir el PDF | Bajo | Tamaño mínimo del módulo en la plantilla; test de que el PNG se decodifica con el mismo contenido |
| R-6: el Cajero alcanza ventas fuera de su turno llamando al servicio | Medio | VF-13: la regla se aplica en Aplicación, con test |

---

## 10. Fuera de Alcance

- **Notas de crédito** y anulación de ventas facturadas: una factura autorizada se compensa, nunca se borra (plan 5.2, §11).
- Envío de la factura por correo electrónico.
- Libro IVA Ventas digital (RG 4597) y exportación a Excel del listado de ventas.
- Unificar el membrete del ticket (`TicketPrinterOptions`) con los datos del emisor en la base.
- Aviso de vencimiento del certificado digital: queda como propuesta separada.

---

## 11. Nota Legal para la Defensa

En Argentina toda venta debe documentarse. Por eso este módulo:
- trae de fábrica la política **`SiempreFacturar`**;
- hace que facturar según el medio de pago sea una **decisión explícita del Gerente**, visible en Ajustes;
- trata el check del cobro como una **sugerencia** que el cajero puede cambiar;
- permite **facturar después** cualquier venta que haya quedado sin comprobante.

El software no decide por el comercio qué se documenta: lo hace configurable, visible y corregible.

---

## 12. Preguntas de Defensa Anticipadas

1. ¿Por qué "No facturada" no es un estado del comprobante (VF-01)? ¿Qué se perdería al agregarlo?
2. ¿Por qué la regla de qué ve el Cajero está en Aplicación y no solo en la vista (VF-13)?
3. Si la factura sale a otro cliente, ¿por qué la venta conserva su cliente (VF-09)? ¿Qué se rompería si no?
4. ¿Qué garantiza que dos terminales no facturen la misma venta (R-1)? ¿Por qué no alcanza con consultar antes de insertar?
5. ¿Por qué la factura posterior usa el punto de venta de la terminal que factura y no el de la venta original (VF-12)?
6. ¿Qué diferencia hay entre el contenido de una factura A y una B en el PDF, y de dónde sale el desglose (VF-17)?
7. ¿Cómo responde el sistema a la objeción de que permite no facturar en efectivo (§11)?
