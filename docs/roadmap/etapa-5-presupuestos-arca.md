# Etapa 5: Épica 5 - Presupuestador Independiente y Facturación Fiscal ARCA

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Documento Maestro:** [`Roadmap de Implementacion.md`](file:///c:/Users/lucas/Proyectos/retail/docs/Roadmap%20de%20Implementacion.md) | **Mapa Semántico:** [`MAPA_DEL_PROYECTO.md`](file:///c:/Users/lucas/Proyectos/retail/docs/MAPA_DEL_PROYECTO.md)  
**Requisitos Vinculados:** [`RF-11`](file:///c:/Users/lucas/Proyectos/retail/docs/ERS%20-%20Libreria%20POS.md#L235), [`RF-12`](file:///c:/Users/lucas/Proyectos/retail/docs/ERS%20-%20Libreria%20POS.md#L236), [`RF-16`](file:///c:/Users/lucas/Proyectos/retail/docs/ERS%20-%20Libreria%20POS.md#L240), [`RF-17`](file:///c:/Users/lucas/Proyectos/retail/docs/ERS%20-%20Libreria%20POS.md#L241), [`RF-18`](file:///c:/Users/lucas/Proyectos/retail/docs/ERS%20-%20Libreria%20POS.md#L242), [`RNF-07`](file:///c:/Users/lucas/Proyectos/retail/docs/ERS%20-%20Libreria%20POS.md#L256)

---

> **Objetivo:** Confeccionar cotizaciones comerciales independientes con validez de 15 días y conversión en mostrador con control de stock, y automatizar la emisión fiscal electrónica ante AFIP/ARCA con contingencia resiliente y consola gerencial.

## Módulos e Interfaces Asignados

### Módulo 5.1: Presupuestador Independiente y Conversión a Venta
**Responsable:** Lucas Kruzolek (reasignado desde Pablo Fernandez el 2026-11-17)  
**Plan de diseño detallado:** [`etapa-5-modulo-5.1-presupuestos.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.1-presupuestos.md) (decisiones PS-01 a PS-20, fases P0 a P6)

* **Interfaz Visual:** el presupuesto se **confecciona en el POS** (`PosView.xaml`): "Guardar como presupuesto" (F3) abre `GuardarPresupuestoDialog.xaml` (título interno opcional, vigencia, impresión y PDF) y "Recuperar presupuesto" (F7) abre `RecuperarPresupuestoDialog.xaml`. `AlertaPreciosPresupuestoDialog.xaml` advierte las diferencias de precio de un presupuesto vencido, los faltantes de stock y los artículos dados de baja. `PresupuestosView.xaml` (IU-13) es de **consulta**: listado con filtros, detalle (`DetallePresupuestoDialog.xaml`), reimpresión, PDF y anulación.
* **ViewModels:** `PresupuestosViewModel.cs`, `DetallePresupuestoViewModel.cs`, `GuardarPresupuestoViewModel.cs`, `RecuperarPresupuestoViewModel.cs`, `AlertaPreciosPresupuestoViewModel.cs` y cambios en `PosViewModel.cs`.
* **Lógica y Casos de Uso:** `IPresupuestoService`:
  - `EmitirAsync`: cotización a precios de catálogo, sin afectar stock ni caja (no requiere turno abierto), con título opcional y vigencia de 1 a 90 días (15 por defecto).
  - `RecuperarParaVentaAsync`: precios pactados si está vigente; si venció, informa las diferencias con el catálogo para la conciliación vía `AlertaPreciosPresupuestoDialog`. En ambos casos audita stock y artículos dados de baja.
  - `ListarAsync` (paginado), `ObtenerAsync`, `AnularAsync`, `ImprimirAsync` y `ExportarPdfAsync`.
  - La **conversión** ocurre dentro de `IVentaService.RegistrarVentaAsync` (venta con `IdPresupuestoOrigen`), en el mismo `SaveChanges` que la venta: no existe un método aparte para marcarlo como convertido.
* **Dominio:** Agregado `Presupuesto` (`IAggregateRoot`) con estados persistidos `Pendiente`, `Convertido` y `Anulado`; la vigencia es derivada (`EstaVigente(hoy)`) y la regla de precio de la conversión vive en el agregado (`ObtenerPrecioPactado`). `DetallePresupuesto` guarda la foto de la descripción y el precio pactado.
* **Persistencia:** `PresupuestoConfiguration.cs`, `DetallePresupuestoConfiguration.cs`, `PresupuestoQueryService.cs`, `rowversion` en `PRESUPUESTOS` e índice único filtrado en `VENTAS.id_presupuesto_origen`.
* **Exportación:** `ExportadorPresupuestoPdf.cs` (QuestPDF, A4) detrás de `IExportadorPresupuestoPdf`.
* **Testing:** Dominio (vigencia en el límite del día, invariantes, transiciones); servicio (emisión, recuperación, conversión con precio pactado o de catálogo); integración (conversión atómica y concurrente, filtros, PDF); ViewModels, humo STA y capturas de las vistas y diálogos.

---

### Módulo 5.3: Listas de Artículos Reutilizables
**Responsable:** Lucas Kruzolek  
**Plan de diseño detallado:** [`etapa-5-modulo-5.3-listas.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.3-listas.md) (decisiones L-01 a L-21, fases L0 a L6) | **Requisitos:** RF-30, IU-14, IU-02

* **Problema:** la lista de útiles de un colegio la compran muchos padres y debe seguir los precios del proveedor; un presupuesto se consume al cobrarse y congela el precio.
* **Dominio:** agregado `ListaArticulos` (nombre y renglones de artículo y cantidad, **sin precio ni vencimiento**); `Venta` conserva `IdListaOrigen` como trazabilidad.
* **Lógica:** `IListaService` (crear, editar, actualizar renglones desde el POS, baja lógica, listar, cargar para venta, imprimir y exportar a PDF). La venta desde una lista es una venta común a precio de catálogo.
* **Interfaz Visual:** pestaña **Listas** en Ventas (`ListasView.xaml`, `ListaFormDialog.xaml`) y, en el POS, los desplegables **Cargar ▾** (F7) y **Guardar como ▾** (F3) con `SeleccionarListaDialog.xaml` y `GuardarListaDialog.xaml`.
* **Persistencia:** `LISTAS_ARTICULOS`, `RENGLONES_LISTA` y `VENTAS.id_lista_origen`; total del día y cantidad de ventas calculados en SQL.

---

### Módulo 5.4: Nuevo Presupuesto y Corrección
**Responsable:** Lucas Kruzolek  
**Plan de diseño detallado:** [`etapa-5-modulo-5.4-editor-presupuestos.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.4-editor-presupuestos.md) (decisiones PE-01 a PE-12, fases P0 a P5) | **Requisitos:** RF-11, IU-13

* **Problema:** un presupuesto solo podía nacer en el POS y no había forma de corregirlo sin anularlo y retipearlo.
* **Dominio:** estado `Reemplazado`, `Presupuesto.Reemplazar()`, `IdPresupuestoReemplazado` y `CambiarTitulo` (el título es interno).
* **Lógica:** `IPresupuestoService.ReemplazarAsync` (anular y emitir en un solo `SaveChanges`, con los precios y la vigencia de hoy) y `CambiarTituloAsync`.
* **Interfaz Visual:** `PresupuestoFormDialog.xaml` ("Nuevo presupuesto" y "Corregir"), con el componente `EditorRenglones` extraído del editor de listas.
* **Persistencia:** `PRESUPUESTOS.id_presupuesto_reemplazado`, con un índice único filtrado.

---

### Módulo 5.2: Facturación Fiscal ARCA y Consola Gerencial
**Responsable:** Lucas Kruzolek  
**Plan de diseño detallado:** [`etapa-5-modulo-5.2-facturacion.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.2-facturacion.md) (decisiones FE-01 a FE-30, fases F0 a F7). **Reemplaza** el esbozo de esta sección: sidecar externo en `127.0.0.1:8085`, número reservado por Retail, Facturas A/B/C según la condición del comercio, IVA por artículo y punto de venta por terminal.

* **Interfaz Visual:** `ConsolaFiscalView.xaml` (IU-07, solo Gerente): comprobantes no autorizados con estado y motivo, reintento en lote secuencial con progreso y cancelable, y reimpresión de la factura autorizada. Selector de IVA en el formulario del artículo, datos fiscales del comercio en Ajustes, punto de venta de cada terminal, indicador "Autorizando con ARCA…" en el POS e indicador de salud del servicio fiscal en la barra de estado.
* **ViewModels:** `ConsolaFiscalViewModel.cs`.
* **Lógica y Casos de Uso:** `IFiscalService` (`EmitirAsync`, `ListarNoAutorizadosAsync`, `ReintentarLoteAsync`, `VerificarServicioAsync`) y cliente HTTP tipado `IArcaClient`/`ArcaClient` hacia el sidecar en `http://127.0.0.1:8085` (salud, último autorizado, facturar con número explícito y consultar comprobante), con `MockArcaClient` para desarrollo:
  - La venta se confirma primero; el comprobante se crea `PendienteDeEmision` en la misma transacción y la emisión ocurre después, con un presupuesto de tiempo.
  - Conciliación: Retail reserva y guarda el número antes de pedir el CAE; ante un resultado incierto consulta el número antes de reintentar, de modo que nunca emite dos veces. Sin CAE, se imprime un comprobante interno "No válido como factura".
  - Cobro bloqueado antes de confirmar si la terminal no tiene punto de venta, si un consumidor final anónimo alcanza el tope configurable o si un cliente Responsable Inscripto no tiene CUIT.
* **Dominio:** `ComprobanteFiscal` como raíz de agregado con estados `PendienteDeEmision`, `Incierto`, `Autorizado` y `Rechazado`; `ReceptorFiscal`, `DesgloseIva`, `ReglasComprobanteFiscal` (Factura A, B o C según la condición del comercio y del cliente), `TratamientoIvaEnum` por artículo, `CondicionFiscalEmisorEnum` y el punto de venta de `Terminal`.
* **Persistencia:** configuraciones Fluent API y migración `FacturacionElectronica` (comprobantes, tratamiento de IVA, punto de venta, datos fiscales de `ConfiguracionComercial`); se elimina `VENTAS.estado_fiscal`.
* **Testing:** reglas de dominio (tipo de comprobante, desglose de IVA, transiciones); `FiscalService` con `IArcaClient` simulado (autorizado, rechazado, no enviado, incierto conciliado, 10016); `ArcaClient` con un `HttpMessageHandler` falso; integración con base real; `MockArcaClient` con el escenario "autoriza pero no responde"; tests de ViewModel y de humo STA.

### Módulo 5.5: Ventas, Facturación Opcional y Factura en PDF
**Responsable:** Lucas Kruzolek  
**Plan de diseño detallado:** [`etapa-5-modulo-5.5-ventas-y-facturacion-opcional.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.5-ventas-y-facturacion-opcional.md) (decisiones VF-01 a VF-20, fases V0 a V6) | **Requisitos:** RF-31, RF-32, RF-33, IU-15, IU-02, IU-07

* **Interfaz Visual:** check **Facturar** en el cobro (y el check **Imprimir ticket**, que pasa a tener efecto); pantalla `VentasView.xaml` (IU-15) con estado fiscal, *Facturar esta venta*, *Descargar factura (PDF)* y reimpresión; enlaces desde Caja y turnos y desde la Consola Fiscal; política de facturación y datos del emisor en Ajustes.
* **Lógica y Casos de Uso:** `IFiscalService.FacturarVentaAsync` (facturación posterior con cambio de receptor) y `ObtenerFacturaPdfAsync`; `IVentaConsultaService` con el alcance por rol (el Cajero, solo el turno abierto de su terminal); `IExportadorFacturaPdf` con QuestPDF y QRCoder.
* **Dominio:** `PoliticaFacturacionEnum` y datos del emisor en `ConfiguracionComercial`; `ReglasComprobanteFiscal.SugerirFacturacion`. "No facturada" es una venta sin `ComprobanteFiscal`, no un estado nuevo.
* **Persistencia:** migración `FacturacionOpcionalYDatosEmisor`; consulta paginada de ventas en SQL.

### Módulo 5.6: Consulta del Padrón de ARCA
**Responsable:** Lucas Kruzolek  
**Plan de diseño detallado:** [`etapa-5-modulo-5.6-consulta-padron.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.6-consulta-padron.md) (decisiones PA-01 a PA-16, fases N0 a N5) | **Requisitos:** RF-34, IS-03, IU-09

* **Objetivo:** al cargar o modificar un cliente con CUIT, el usuario consulta la constancia de inscripción de ARCA (servicio `ws_sr_constancia_inscripcion`) y precarga razón social, domicilio fiscal y condición frente al IVA. El usuario confirma con Guardar; la consulta nunca guarda sola y, si ARCA no responde, la carga sigue siendo manual.
* **Estado:** ✅ N0 a N5 hechas (2026-12-01), verificación Release en verde; PR #93 fusionado el 2026-12-02. Incluye la revisión de FE-01 (sidecar propio, versión 1.2.0). Pendiente: prueba en homologación (autorizar `ws_sr_constancia_inscripcion` en WSASS) y confirmar PA-05 con el contador.

### Módulo 5.7: Monitor de Categoría del Monotributo
**Responsable:** Lucas Kruzolek
**Plan de diseño detallado:** [`etapa-5-modulo-5.7-monitor-monotributo.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.7-monitor-monotributo.md) (decisiones MM-01 a MM-24, fases M0 a M6) | **Requisitos:** RF-35, IU-16, IU-11 (franja de aviso) y Ajustes (perfil del monotributo y escala de categorías)

* **Objetivo:** que el gerente de un comercio monotributista se entere **antes** de salirse de su categoría o del régimen. Cruza los comprobantes autorizados, los cobros electrónicos, las compras y el catálogo contra la escala vigente del monotributo y la muestra con niveles de alerta, sin bloquear ninguna operación.
* **Interfaz Visual:** página **Monotributo** (IU-16, solo Gerente) con tarjeta principal, gráfico mensual con la línea del tope, tabla de parámetros y tarjetas de coherencia, precio máximo y compras; franja de aviso en el tablero (IU-11); tarjetas **Monotributo** y **Escala de categorías** en Ajustes; exportación del resumen a PDF.
* **Lógica y Casos de Uso:** `IMonitorMonotributoService.ObtenerSituacionAsync`, `IEscalaMonotributoService` (escala vigente, copia para editar, historial) y `IConfiguracionComercialService.CambiarPerfilMonotributoAsync`; consultas en SQL (`IMonotributoQueryService`) con las agregaciones por mes.
* **Dominio:** raíz `EscalaMonotributo` con 11 `CategoriaMonotributo` internas, perfil del monotributo en `ConfiguracionComercial` y `ReglasMonotributo` (categoría que corresponde, parámetro limitante, fechas de recategorización y niveles de alerta). Ningún valor del régimen está en el código.
* **Persistencia:** migración `MonitorMonotributo` (`ESCALAS_MONOTRIBUTO`, `CATEGORIAS_MONOTRIBUTO` y columnas nuevas en `CONFIGURACION_COMERCIAL`) y semillero de la escala vigente desde el 2026-08-01.
* **Estado:** ✅ M0 a M6 hechas (2026-12-02), verificación Release completa en verde; PR #94.

### Módulo 5.8: Gastos del Negocio
**Responsable:** Lucas Kruzolek
**Plan de diseño detallado:** [`etapa-5-modulo-5.8-gastos.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.8-gastos.md) (decisiones G-1 a G-10 y MM-29, fases F1 a F7) | **Requisitos:** RF-37, IU-17, IU-11 (tarjetas del Tablero), RF-35

* **Objetivo:** registrar los gastos que sostienen el negocio (luz, alquiler, insumos, mantenimiento) para que el Tablero muestre la ganancia real del período y para que el control de exclusión del monotributo sume «compras más gastos» con factura.
* **Interfaz Visual:** página **Gastos** (IU-17, solo Gerente) en la sección Compras, con filtro de período y categoría, total del período y formulario modal; tarjetas **Gastos del negocio** y **Resultado del período** en el Tablero (IU-11).
* **Lógica y Casos de Uso:** `IGastoService` (registrar, corregir, anular y listar, solo Gerente), `IGastoQueryService` (lectura en SQL) y los indicadores nuevos de `IReporteService.ObtenerTableroAsync`.
* **Dominio:** raíz `Gasto` (registro plano que no mueve stock ni costos) y `CategoriaGastoEnum`.
* **Persistencia:** migración `AgregarGastos` (tabla `GASTOS`, solo agrega).
* **Estado:** ✅ F1 a F6 escritas (2026-12-19); verificación Release completa pendiente en Windows.

### Módulo 5.9: Descuentos por Ítem y a la Compra Entera
**Plan de diseño detallado:** [`etapa-5-modulo-5.9-descuentos.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-modulo-5.9-descuentos.md) (decisiones DC-01 a DC-15, fases F1 a F7) | **Requisitos:** RF-38, RF-11, RF-12, RF-25, RF-30, IU-02, IU-13, IU-14

* **Objetivo:** descontar en porcentaje o en pesos cada línea y la compra entera, y que ventas, presupuestos y listas lo conserven.
* **Dominio:** objeto de valor `DescuentoComercial` en ventas, presupuestos y listas.
* **Persistencia:** migración `AgregarDescuentos` (columnas y `CHECK`, con *backfill*).
* **Estado:** F1 a F6 escritas (2026-12-22); las pruebas de la App y las capturas quedan pendientes de la CI de Windows.

### Módulo 5.10: Liquidación de Cuenta Corriente y Factura Única
**Plan de diseño detallado:** [`etapa-5-modulo-5.10-liquidacion-cuenta-corriente.md`](etapa-5-modulo-5.10-liquidacion-cuenta-corriente.md) (decisiones LQ-01 a LQ-20, fases L0 a L7) | **Requisitos:** RF-39, RF-20, RF-31, RF-32

* **Objetivo:** cobrar juntas las ventas de cuenta corriente que abona un cliente y emitir una sola factura, eligiendo entre mantener los precios originales o actualizarlos a los de hoy.
* **Estado:** 🟢 L0 a L7 implementadas (2026-12-29); falta la prueba manual con datos reales.

---

## Prevención de Sobreescritura y Criterio de Aceptación
* **Prevención de Sobreescritura:** Lucas es el autor del POS, de los presupuestos y de la Facturación Fiscal, por lo que las conexiones del checkout con la conversión de presupuestos y con la emisión fiscal las realiza el mismo desarrollador sin riesgos de colisión.
* **Criterio de Aceptación Integrado:** Un presupuesto se guarda desde el POS aun con la caja cerrada y se entrega impreso o en PDF; dentro de término respeta estrictamente los precios cotizados; si se encuentra vencido, el sistema advierte al cajero mediante `AlertaPreciosPresupuestoDialog` mostrando las diferencias con el catálogo y actualiza los importes para cerrar la venta sin fricción; un presupuesto cobrado no puede volver a cobrarse; ante cortes de red o caídas del servicio fiscal, la venta concluye normalmente en contingencia, y el comprobante queda pendiente o incierto y el Gerente lo reintenta desde su consola fiscal, que concilia cada número consultándolo antes de emitir, de modo que nunca se emite dos veces la misma venta.
