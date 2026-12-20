# Módulo 5.7: Plan de Diseño — Monitor de Categoría del Monotributo

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Etapa:** 5 (Presupuestos y ARCA) | **Responsable:** Lucas Kruzolek | **Rama propuesta:** `feat/monitor-monotributo`, que sale de `main` después del merge del PR #89
**Depende de:** Módulo 5.2 (comprobantes autorizados, `ConfiguracionComercial`), Módulo 5.5 (ventas facturadas y no facturadas), Track 6.4 (patrón de reportes y gráficos)
**Decisiones:** MM-01 a MM-29 | **Fases:** M0 a M6
**Requisitos nuevos (propuestos):** RF-35, IU-16 (RF-34 queda reservado para la consulta del padrón, módulo 5.6) | **Requisitos modificados:** IU-11 (aviso en el tablero), IU de Ajustes

> **Estado del documento:** decisiones MM-01 a MM-24 **aprobadas por el estudiante el 2026-12-01**; MM-26 a MM-28 (sin parámetros físicos, "Compras y facturación" y compras solo con factura) **aprobadas el 2026-12-11**. La verificación normativa de M0 (escala vigente, calendario, causal de compras, criterio de ingresos) está en la sección 13; donde contradice o matiza una decisión, la fila remite a la resolución de la sección 13.R. El criterio de ingresos (MM-09) sigue pendiente de una consulta única con un contador.

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| M0 | Documentación: este plan, ERS (RF-35, IU-16), roadmap, mapa, DER y verificación de la escala vigente en ARCA | ✅ Hecha (2026-12-01) |
| M1 | Dominio y persistencia: `EscalaMonotributo`, perfil del monotributo en `ConfiguracionComercial`, `ReglasMonotributo`, migración y escala inicial | ✅ Hecha (2026-12-01) |
| M2 | Aplicación: `IMonitorMonotributoService`, `IEscalaMonotributoService`, consultas, DTOs y validadores | ✅ Hecha (2026-12-01) |
| M3 | Infraestructura: consultas en SQL (ingresos por mes, cobros electrónicos, compras, artículos sobre el precio máximo) y repositorio | ✅ Hecha (2026-12-01) |
| M4 | UI de Ajustes: perfil del monotributo y escala de categorías | ✅ Hecha (2026-12-01) |
| M5 | UI del monitor (IU-16) y aviso en el tablero (IU-11) | ✅ Hecha (2026-12-01) |
| M6 | Cierre: verificación, capturas, mapa y PR | ✅ Hecha (2026-12-02): auditoría XAML, Release 0 advertencias, suite completa en verde (Dominio 1243, Aplicación 1570, App 2202, Integración 1002 con Backups y Rendimiento), format limpio; PR a pedido del estudiante |

M2 y M3 se entregan **juntas** (mismo criterio que FE-32): M2 define los contratos de consulta que solo M3 implementa.

---

## 2. Problema

Los clientes objetivo de Retail son **comercios monotributistas**. Para ellos, el riesgo impositivo principal no es un error en una factura sino **salirse de su categoría o del régimen sin darse cuenta**:

| Situación | Consecuencia | Cuándo se entera hoy el gerente |
| :--- | :--- | :--- |
| Los ingresos de los últimos 12 meses superan el tope de su categoría | En la próxima recategorización (enero o julio) debe subir de categoría y pagar una cuota mayor; si no lo hace, ARCA puede recategorizarlo de oficio con sanciones | Cuando el contador hace la cuenta, si la hace |
| Los ingresos de los últimos 12 meses superan el tope de la **categoría máxima** | **Exclusión de pleno derecho**: pasa al régimen general (IVA y Ganancias) desde ese momento, no en la recategorización | Habitualmente, tarde |
| Los cobros electrónicos (tarjetas, transferencias, QR), que ARCA ve, no se corresponden con lo facturado | Indicio que ARCA usa para controlar y excluir | Nunca, con el sistema actual |
| Vende un artículo por encima del precio unitario máximo del régimen | Causal de exclusión | Nunca |
| Las compras y gastos de los últimos 12 meses alcanzan el 80 % (bienes) o el 40 % (servicios) del tope de la K | Causal de exclusión (**vigente**, verificada en la sección 13) | Nunca |

**Retail ya tiene casi todos los datos**: los comprobantes autorizados (módulo 5.2), las ventas y sus medios de pago (`Venta.TotalElectronico`), las compras (`Compra.Total`) y los precios de los artículos. Falta **cruzarlos contra la escala del monotributo** y mostrarlo de forma que el gerente lo entienda sin un contador. Este módulo convierte datos que ya existen en una **alerta temprana**.

---

## 3. Conceptos del Régimen que Modela el Sistema

> Mapa funcional para el diseño. No es asesoramiento impositivo. Los valores concretos **no se escriben en el código**: viven en la escala editable (MM-03).

| Concepto | Cómo funciona | Cómo lo modela Retail |
| :--- | :--- | :--- |
| **Categorías** | Letras A a K, con topes por parámetro. Desde la Ley 27.743 la escala es **única** para bienes y servicios | `EscalaMonotributo` con sus `CategoriaMonotributo` (MM-02) |
| **Parámetros** | Ingresos brutos anuales, superficie afectada, energía eléctrica consumida en el año y alquileres devengados en el año. La categoría es **la más alta que exija cualquiera** de los parámetros | `ReglasMonotributo.DeterminarCategoria` (MM-07) |
| **Precio unitario máximo** | Para venta de cosas muebles, ningún precio unitario puede superar el máximo vigente | Un valor de la escala, controlado contra el catálogo (MM-13) |
| **Recategorización** | Semestral: en enero se evalúan los 12 meses de enero a diciembre y en julio, de julio a junio; el trámite en ARCA vence el día 5 de febrero y de agosto | `ReglasMonotributo.ProximaRecategorizacion` (MM-08) |
| **Actualización de la escala** | ARCA actualiza los topes dos veces por año (febrero y agosto) | Nueva `EscalaMonotributo` con su fecha de vigencia, cargada por el Gerente (MM-04) |
| **Exclusión por ingresos** | Superar el tope de la categoría máxima en los **12 meses inmediatos anteriores**, en cualquier momento | Ventana móvil de 12 meses calculada a diario (MM-09) |
| **Compras y gastos** | Causal de exclusión **vigente** (art. 20, inc. j): compras más gastos de los últimos 12 meses iguales o superiores al 80 % del tope de la K (venta de bienes) o al 40 % (locaciones, servicios y obras). Verificado en M0 (sección 13) | Control **opcional**: solo se evalúa si la escala tiene el porcentaje cargado (MM-14) |
| **Depósitos bancarios** | Depósitos incompatibles con los ingresos declarados | Se aproxima con cobros electrónicos contra lo facturado (MM-12) |

---

## 4. Decisiones

### Modelo y datos

| ID | Decisión | Estado | Fundamento |
| :--- | :--- | :---: | :--- |
| MM-01 | El monitor solo aplica cuando `CondicionFiscalEmisor == Monotributo`. Con emisor Responsable Inscripto la página informa que no corresponde | Cerrada (2026-12-01) | El régimen simplificado no aplica a un RI. Mismo punto de bifurcación que FE-05 |
| MM-02 | **Nueva raíz de agregado `EscalaMonotributo`** (`VigenteDesde`, `Fuente`, `PrecioUnitarioMaximo`, `PorcentajeComprasExclusion?`) con 11 `CategoriaMonotributo` **internas** (letra, tope de ingresos, superficie, energía, alquileres). Las categorías se editan solo a través de la raíz *(Modificada por MM-26: las categorías guardan solo el tope de ingresos.)* | Cerrada (2026-12-01) | La escala es un **todo consistente**: los topes deben ser crecientes de A a K, una invariante que involucra a todas las categorías y que solo la raíz puede custodiar (Ley 2: sin repositorio para la categoría) |
| MM-03 | **Ningún valor del régimen está en el código.** Topes, precio máximo y porcentaje viven en la base; el código conoce solo las reglas | Cerrada (2026-12-01) | ARCA cambia los valores dos veces por año y la ley puede cambiar los parámetros. Un valor fijo en el código obligaría a publicar una versión nueva de Retail cada semestre |
| MM-04 | **Se conserva el historial de escalas**: cada actualización es una escala nueva con su `VigenteDesde`; el monitor usa la última vigente a la fecha. Una escala con uso no se borra (Ley 3) | Cerrada (2026-12-01) | Trazabilidad: se puede explicar con qué topes se evaluó cada momento. Cargar una nueva es copiar la vigente y editar los valores |
| MM-05 | **Escala inicial sembrada** por la migración: la vigente al implementar el módulo, verificada en M0 contra ARCA, con `Fuente` = URL y fecha de consulta | Cerrada (2026-12-01) | Un gerente sin contador no puede cargar 44 valores en blanco. Sembrarla le da un punto de partida correcto, y la UI le avisa cuándo actualizarla (MM-17) |
| MM-06 | **Perfil del monotributo en `ConfiguracionComercial`:** categoría declarada (A a K), superficie afectada (m²), energía anual (kWh) y alquileres anuales ($). Lo edita el Gerente en Ajustes *(Modificada por MM-26: el perfil es solo la categoría declarada.)* | Cerrada (2026-12-01) | Son datos **del comercio**, compartidos por todas las terminales (mismo criterio que D-38 y FE-02). Superficie, energía y alquileres no surgen de ninguna operación del sistema: se declaran |

### Reglas

| ID | Decisión | Estado | Fundamento |
| :--- | :--- | :---: | :--- |
| MM-07 | **`ReglasMonotributo`** (estática, `Retail.Domain/Common/`), con funciones puras: `DeterminarCategoria(escala, ingresos, superficie, energia, alquileres)` devuelve la categoría mínima que admite **todos** los parámetros, o *Excluido* si los ingresos superan la K; `ParametroLimitante(...)` dice cuál de los cuatro la determina *(Modificada por MM-26: `DeterminarCategoria(escala, ingresos)`, sin parámetro limitante.)* | Cerrada (2026-12-01) | Es una **regla de negocio pura**: sin E/S, determinística y probable con xUnit sin base de datos. Mismo patrón que `ReglasComprobanteFiscal`. ✅ Resuelto en §13.R: el art. 20, inc. b) también excluye de pleno derecho si la superficie, la energía o los alquileres superan los máximos de la K (200 m², 20.000 kWh, $8.378.658,45); *Excluido* no debería depender solo de los ingresos |
| MM-08 | **Fechas del régimen** como reglas puras: `ProximaRecategorizacion(hoy)` y `PeriodoEvaluado(recategorizacion)` (enero: ene–dic del año anterior; julio: jul–jun) | Cerrada (2026-12-01), verificada: semestres calendario con trámite hasta el día 5 de febrero y de agosto (sección 13) | Centraliza la aritmética de fechas, que es fácil de errar en los bordes (31 de diciembre, 30 de junio). ✅ Resuelto en §13.R: el período evaluado corresponde al cierre del semestre (31/12 y 30/06), pero el trámite se hace entre enero y el 5 de febrero y entre julio y el 5 de agosto; definir si `ProximaRecategorizacion` devuelve el cierre del semestre o el último día del trámite |
| MM-09 | **Ingresos = comprobantes autorizados** (`ComprobanteFiscal.ImporteTotal`, estado `Autorizado`), agrupados por `FechaComprobante` | Cerrada (2026-12-01), sin confirmar en fuente oficial: criterio **devengado** según dos fuentes de prensa (sección 13); se mantiene y se consulta una vez al contador | Es lo que ARCA ve: los comprobantes emitidos con CAE. Se usa la fecha del comprobante (hora argentina, FE-18), no la de la venta: una venta facturada días después (RF-32) cuenta en el mes de su factura |
| MM-10 | **Dos ventanas**: (a) **12 meses móviles** hasta hoy, para el riesgo de exclusión; (b) **período de la próxima recategorización**, acumulado y proyectado | Cerrada (2026-12-01) | Responden dos preguntas distintas: "¿estoy en riesgo ahora?" y "¿en qué categoría voy a tener que quedar en enero o julio?" |
| MM-11 | **Proyección** al cierre del período de recategorización: acumulado + promedio mensual de los **últimos 3 meses completos** × meses que faltan. Se muestra siempre como "estimación" | Cerrada (2026-12-01) | Tres meses suavizan un mes atípico sin ignorar la temporada (inicio de clases). Es una heurística simple y explicable; un modelo estacional sería sobreingeniería |
| MM-12 | **Indicador de coherencia**: cobros electrónicos (`TarjetaDebito`, `TarjetaCredito`, `TransferenciaQr` en ventas y cobranzas) contra lo facturado, en los 12 meses móviles. Si lo cobrado electrónicamente **supera** lo facturado, alerta | Cerrada (2026-12-01) | ARCA ve las acreditaciones bancarias. Que entre por medios electrónicos más de lo que se facturó es justo lo que no debería pasar. Refuerza la política `SiempreFacturar` (5.5) sin bloquear nada |
| MM-13 | **Control del precio unitario máximo**: lista de artículos activos con `PrecioVenta` mayor al máximo de la escala vigente | Cerrada (2026-12-01) | El dato está en el catálogo. Se informa; no se bloquea la venta (una presentación por pack puede superar el máximo de forma legítima si se factura por unidad; lo decide el gerente) |
| MM-14 | **Control de compras opcional**: si la escala tiene `PorcentajeComprasExclusion`, se compara la suma de `Compra.Total` de los últimos 12 meses con ese porcentaje del tope de la K; si el campo está vacío, el indicador no se muestra *(Modificada por MM-28: solo cuentan las compras con factura.)* | Cerrada (2026-12-01), verificada: la causal **sigue vigente** (art. 20, inc. j) | Las fuentes consultadas se contradicen sobre su vigencia. Modelarlo como opcional deja la decisión en un dato que se puede corregir, no en el código. ✅ Resuelto en §13.R: la causal **no fue derogada** por la Ley 27.743 (la modificó) y tiene **dos porcentajes**: 80 % para venta de bienes y 40 % para locaciones, servicios y obras, ambos sobre el tope de la K y sobre compras **más gastos** de la actividad; Retail solo conoce las compras. Un único `PorcentajeComprasExclusion` queda corto para un comercio mixto (libros y servicios de fotocopia). Decidir en M1: semilla 80 % y/o un segundo campo (sección 13) |
| MM-15 | **Niveles de alerta** del indicador principal (ingresos frente al tope de la categoría declarada): **OK** < 80 %; **Atención** 80–100 %; **Supera la categoría** > 100 %; **Riesgo de exclusión** si los 12 meses móviles superan el 90 % del tope de la K; **Excluido** si lo superan | Cerrada (2026-12-01) | Umbrales fijos y explicables. Hacerlos configurables no lo pidió nadie (YAGNI) |

### Aplicación, UI y alcance

| ID | Decisión | Estado | Fundamento |
| :--- | :--- | :---: | :--- |
| MM-16 | **Solo lectura y solo Gerente.** Las agregaciones se resuelven en SQL (`GROUP BY` año y mes, `SumAsync`, `AsNoTracking`); `ReglasMonotributo` se aplica en Aplicación sobre esos totales (12 filas, no miles) | Cerrada (2026-12-01) | Ley 8: la base suma y el dominio decide. El servicio de aplicación orquesta: lee los totales y la escala y aplica las reglas |
| MM-17 | **Aviso de escala desactualizada**: si la escala vigente tiene más de 6 meses, el monitor lo dice y ofrece ir a Ajustes | Cerrada (2026-12-01) | ARCA actualiza en febrero y agosto: una escala vieja subestima los topes y genera falsas alarmas |
| MM-18 | **Página propia "Monotributo"** (IU-16) en la sección del Tablero (modificada por MM-25: hoy es una opción del selector de reportes del Tablero), solo Gerente, con: tarjeta principal (categoría declarada, categoría que corresponde, nivel), gráfico de barras de ingresos mensuales con la línea del tope, tabla de parámetros con el limitante resaltado, y tarjetas de coherencia, precio máximo y compras | Cerrada (2026-12-01) | Reutiliza el patrón visual y LiveCharts del Track 6.4 (sin dependencias nuevas) |
| MM-19 | **Aviso en el tablero (IU-11)**: si el nivel es Atención o peor, una franja con el mensaje y el enlace al monitor (modificada por MM-25: "Ver monitor" cambia a la opción Monotributo del selector y la franja se oculta mientras esa opción está a la vista) | Cerrada (2026-12-01) | El gerente abre el tablero todos los días; el monitor, no |
| MM-20 | **Exportar el resumen a PDF** con los totales mensuales, los parámetros y la escala usada | Cerrada (2026-12-01), opcional (última tarea de M5) | Es lo que el gerente lleva a la recategorización en el portal de ARCA o le muestra al contador. Se reutiliza QuestPDF (5.5) |
| MM-21 | **Las notas de crédito restarán ingresos** cuando existan: la consulta suma por **clase** de comprobante con signo | Cerrada (2026-12-01) | Evita rehacer el monitor cuando llegue el módulo de notas de crédito |
| MM-22 | **Las ventas no facturadas no cuentan como ingresos** del monitor, pero se muestran aparte ("vendido sin facturar") | Cerrada (2026-12-01) | El monitor mide lo que ARCA ve. Mostrar la diferencia hace visible el riesgo que MM-12 controla |
| MM-23 | El sistema **no hace la recategorización** ni se conecta con el portal de ARCA: la prepara | Cerrada (2026-12-01) | No existe un servicio web público para recategorizarse, y el trámite debe hacerlo el contribuyente |
| MM-24 | **Leyenda permanente** en la página: "Estimación basada en los datos de Retail. Verificá los valores de la escala en ARCA." | Cerrada (2026-12-01) | Honestidad del producto: Retail no ve los ingresos que el comercio tenga fuera del sistema |
| MM-25 | **El monitor se muestra como séptimo reporte del Tablero** (opción **Monotributo** del selector), no como página aparte; la franja del tablero cambia de pestaña. Con la opción a la vista se ocultan los filtros, "Excel" queda deshabilitado (el monitor se exporta solo a PDF, MM-20) y "PDF" exporta el monitor. La opción se oculta si el emisor no es Monotributo; si la consulta falla o no terminó, se muestra. Decisión del estudiante, 2026-12-02 | Cerrada (2026-12-02) | Un solo lugar para los indicadores gerenciales; se elimina la página y la ruta `monotributo` de la navegación. Las siete opciones entran a 760 px con "Ventas" y "Sin mov." (tooltip con el nombre completo) |
| MM-26 | **Se quitan los parámetros físicos** (superficie, energía y alquileres) del perfil, de la escala y del cálculo: la categoría que corresponde se determina solo por los ingresos. Una segunda leyenda permanente lo aclara: "La categoría se estima solo con los ingresos. La superficie, la energía y los alquileres también pueden exigir una categoría mayor." Migración `QuitarParametrosFisicosMonotributo` (borra seis columnas y reemplaza dos CHECK). Decisión del estudiante, 2026-12-11 | Cerrada (2026-12-11) | Son datos fijos que no cambian con la operación del comercio, así que no hay nada que monitorear; el Monitor de Facturación de ARCA tampoco los evalúa, y la propuesta del Consejo de Mayo los elimina. La leyenda conserva la honestidad: la ley vigente los sigue usando |
| MM-27 | **Herramienta "Compras y facturación"**, una sección del monitor (no una opción más del selector): compara las compras con factura con lo facturado con parámetros del Gerente: período (hasta 5 años), agrupación (día, semana o mes), acumulación (**por período**, **acumulado** o **ventana móvil** de 2 a 12 meses, solo por mes), remitos aparte y umbral (1 % a 500 %, por defecto 100 %). Importes en **barras** si son períodos sueltos y en **líneas** si se acumulan o son días; la **relación** va en un gráfico de líneas aparte con el umbral. Con la ventana de 12 meses muestra el tope de la categoría declarada como referencia. Exporta a Excel o PDF. Decisión del estudiante, 2026-12-11 | Cerrada (2026-12-11) | Formaliza un control habitual de mostrador. La comparación mensual sola da falsos positivos por la compra de temporada; el acumulado y la ventana móvil muestran si se compensan. Va dentro del monitor para no tocar el `DashboardViewModel` (Ley 10). Dos gráficos y no un doble eje: pesos y porcentajes con escalas arbitrarias engañan |
| MM-28 | **Las compras que se comparan con ARCA son solo las que tienen FACTURA** (`Compra.TipoFactura`): la causal de MM-14 y "Compras y facturación" excluyen los remitos, que se pueden mostrar aparte. Decisión del estudiante, 2026-12-11 | Cerrada (2026-12-11) | ARCA solo ve las facturas emitidas al CUIT del comercio. Un remito no deja rastro fiscal |
| MM-29 | **Los gastos del negocio con FACTURA suman a las compras** en el control de compras de MM-14 y en "Compras y facturación" (MM-27); los gastos con REMITO no, igual que MM-28. La causal legal es «compras más gastos»; hasta ahora Retail solo conocía las compras. Los gastos se registran en el Módulo 5.8 (RF-37). Propuesta aprobada por el estudiante el 2026-12-19 | Cerrada (2026-12-19) | Es lo que ARCA cruza: lo que se compró y se gastó con factura al CUIT del comercio. Se suman en la misma consulta SQL (`MonotributoQueryService`), sin cambiar los nombres de los DTOs |


### 4.1 "Compras y facturación" (MM-27)

```mermaid
flowchart LR
    F[Filtro del Gerente] --> V{Validador}
    V --> Q1[FacturadoPorDia<br/>GROUP BY día en SQL]
    V --> Q2[ComprasPorDia FACTURA<br/>y REMITO si se pide]
    Q1 --> S[SerieComprasFacturacion<br/>agrupa, completa con ceros, acumula]
    Q2 --> S
    S --> R[ReglasMonotributo.EvaluarRelacionCompras<br/>por período y en el total]
    R --> D[ComprasFacturacionDto]
    D --> UI[Barras o líneas + relación con umbral + tabla]
    D --> X[Exportar a Excel o PDF]
```

| Modo | Qué suma cada punto | Para qué sirve |
| :--- | :--- | :--- |
| Por período | Solo su día, semana o mes | Ver un período puntual. Da falsos positivos en la compra de temporada |
| Acumulado | Todo desde el inicio del filtro | Ver si las compras se compensan con las ventas posteriores |
| Ventana móvil (N meses) | Los últimos N meses, él incluido; consulta N − 1 meses antes del inicio | Con N = 12 es la ventana de ARCA; se compara con el tope de la categoría declarada |

---

## 5. Modelo de Dominio

```mermaid
classDiagram
    class EscalaMonotributo {
        <<AggregateRoot>>
        +DateOnly VigenteDesde
        +string Fuente
        +decimal PrecioUnitarioMaximo
        +decimal? PorcentajeComprasExclusion
        +IReadOnlyList~CategoriaMonotributo~ Categorias
        +Crear(vigenteDesde, fuente, precioMax, porcentaje, categorias)$
        +ActualizarValores(...)
        +CategoriaMaxima CategoriaMonotributo
    }
    class CategoriaMonotributo {
        +char Letra
        +decimal TopeIngresosAnuales
    }
    class ConfiguracionComercial {
        +CondicionFiscalEmisorEnum CondicionFiscalEmisor
        +char? CategoriaMonotributoDeclarada
        +CambiarPerfilMonotributo(char categoria)
    }
    class ReglasMonotributo {
        <<static>>
        +DeterminarCategoria(escala, ingresos) ResultadoCategoria
        +EvaluarRelacionCompras(facturado, compras, umbral) EstadoRelacionComprasEnum
        +ProximaRecategorizacion(DateOnly hoy) DateOnly
        +PeriodoEvaluado(DateOnly recategorizacion) (DateOnly, DateOnly)
        +NivelAlerta(ingresos12m, topeDeclarada, topeMaximo) NivelAlertaMonotributoEnum
    }
    EscalaMonotributo "1" *-- "11" CategoriaMonotributo
    ReglasMonotributo ..> EscalaMonotributo
```

### Invariantes de `EscalaMonotributo`

| Invariante | Excepción |
| :--- | :--- |
| Exactamente 11 categorías, A a K, sin repetir | `DomainException` |
| Todos los valores > 0 | `DomainException` |
| Los cuatro parámetros son **no decrecientes** de A a K | `DomainException` |
| `PorcentajeComprasExclusion`, si existe, entre 1 y 100 | `DomainException` |
| `VigenteDesde` única entre las escalas activas (índice único filtrado) | Índice en la base |

### Persistencia (M1)

| Tabla | Columnas | Notas |
| :--- | :--- | :--- |
| `ESCALAS_MONOTRIBUTO` | id, vigente_desde (date, único filtrado), fuente, precio_unitario_maximo, porcentaje_compras_exclusion (null), `BaseEntity` | Raíz |
| `CATEGORIAS_MONOTRIBUTO` | id, id_escala (FK cascada), letra (`char(1)`, CHECK A–K), tope_ingresos (CHECK > 0) | Interna; índice único (id_escala, letra). MM-26 quitó superficie_m2, energia_kwh y alquileres |
| `CONFIGURACION_COMERCIAL` | + categoria_monotributo (null, CHECK A–K) | Columna nueva. MM-26 quitó superficie_m2, energia_kwh y alquileres_anuales |

Importes `decimal(18,2)`. Migración `MonitorMonotributo` (y `QuitarParametrosFisicosMonotributo`, MM-26), con la escala inicial (MM-05) sembrada por `SemilleroEscalaMonotributo`, idempotente, como los demás semilleros.

---

## 6. Flujo de Cálculo

```mermaid
sequenceDiagram
    actor G as Gerente
    participant VM as MonitorMonotributoViewModel
    participant S as MonitorMonotributoService
    participant Q as IMonotributoQueryService (SQL)
    participant R as IRepository<EscalaMonotributo>
    participant RM as ReglasMonotributo (Dominio)

    G->>VM: Abre "Monotributo"
    VM->>S: ObtenerSituacionAsync(idActor, ct) [Task.Run, Ley 4]
    S->>S: Verifica rol Gerente y emisor Monotributo (MM-01)
    S->>R: Escala vigente a hoy
    S->>Q: Ingresos por mes (24 meses), electrónico, sin facturar, compras 12 m, artículos > precio máx.
    Q-->>S: Filas agregadas en SQL
    S->>RM: DeterminarCategoria(12 m móviles), NivelAlerta, ProximaRecategorizacion
    S->>S: Proyección (MM-11), coherencia (MM-12), compras (MM-14)
    S-->>VM: SituacionMonotributoDto
    VM-->>G: Tarjetas, gráfico, parámetros y alertas
```

---

## 7. Contratos de Aplicación (M2)

| Archivo | Contenido |
| :--- | :--- |
| `Interfaces/Services/IMonitorMonotributoService.cs` (nuevo) | `ObtenerSituacionAsync(idActor, ct)` |
| `Interfaces/Services/IEscalaMonotributoService.cs` (nuevo) | `ObtenerVigenteAsync`, `ListarAsync`, `CrearDesdeVigenteAsync` (copia para editar), `ActualizarAsync` |
| `Interfaces/Persistence/IMonotributoQueryService.cs` (nuevo) | `IngresosFacturadosPorMesAsync(desde, hasta)`, `CobrosElectronicosAsync(rango)`, `VendidoSinFacturarAsync(rango)`, `ComprasAsync(rango)`, `ArticulosSobrePrecioMaximoAsync(precio)` |
| `Interfaces/Services/IConfiguracionComercialService.cs` (modificado) | `CambiarPerfilMonotributoAsync` |
| `DTOs/Monotributo/` (nuevo) | `SituacionMonotributoDto` (nivel, categorías declarada y correspondiente, ventanas, proyección, coherencia, compras, artículos, escala usada y su antigüedad), `IngresoMensualDto`, `EscalaMonotributoDto`, `CategoriaMonotributoDto`, `PerfilMonotributoDto` |
| `Validators/Monotributo/` (nuevo) | `EscalaMonotributoDtoValidator` y `PerfilMonotributoDtoValidator` (FluentValidation en la frontera; el dominio vuelve a custodiar sus invariantes) |
| `Enums` del dominio (nuevos) | `NivelAlertaMonotributoEnum`, `EstadoRelacionComprasEnum` (MM-27; `ParametroMonotributoEnum` se eliminó con MM-26) |

---

## 8. Plan por Fase

### M0 — Documentación y verificación normativa (hecha el 2026-12-01)
- Este plan.
- **Verificación en la página oficial de ARCA:** escala vigente (11 categorías × 4 parámetros), precio unitario máximo, calendario de la recategorización y vigencia de la causal de compras. Se registran la URL y la fecha en `Fuente` (MM-05) y se resuelven las decisiones **A verificar**.
- ERS: **RF-35** (monitor), **IU-16** (página Monotributo), cambios en IU-11 y en Ajustes; fila de la matriz de trazabilidad.
- `etapa-5-presupuestos-arca.md` (sección del módulo), `DER.mmd` y `MAPA_DEL_PROYECTO.md`.

### M1 — Dominio y persistencia
- `EscalaMonotributo`, `CategoriaMonotributo`, `ReglasMonotributo`, enums y el perfil en `ConfiguracionComercial`.
- Configuraciones Fluent API, migración `MonitorMonotributo` y `SemilleroEscalaMonotributo`.
- **Pruebas (`Retail.Domain.UnitTests`):** invariantes de la escala; `DeterminarCategoria` con un caso por parámetro limitante, bordes exactos (igual al tope = entra), *Excluido*; `ProximaRecategorizacion` en 31/12, 1/1, 30/6 y 1/7; `NivelAlerta` en 79,99 %, 80 %, 100 % y 100,01 %; perfil válido e inválido.

### M2 + M3 — Aplicación e Infraestructura (entrega conjunta)
- Servicios, contratos, DTOs y validadores de la sección 7; `MonotributoQueryService` en `Persistence/Services/`.
- **Pruebas:**

| Suite | Pruebas |
| :--- | :--- |
| `Retail.Application.UnitTests` | `MonitorMonotributoServiceTests`: rol no Gerente → rechazo; emisor RI → "no aplica"; proyección con 0, 1, 2 y 3 meses de historia; coherencia; compras con y sin porcentaje; escala de más de 6 meses → aviso. `EscalaMonotributoServiceTests`: copiar la vigente, editar, validar |
| `Retail.Infrastructure.IntegrationTests` | `MonotributoQueryServiceTests` contra SQL Server: solo cuentan los comprobantes `Autorizado`; agrupa por `FechaComprobante` (factura posterior en otro mes); separa efectivo, cuenta corriente y electrónico; excluye registros con borrado lógico; artículos sobre el precio máximo. Semillero idempotente |

### M4 — UI de Ajustes
Antes de maquetar: [`SISTEMA_DE_DISENO.md`](file:///c:/Users/lucas/Proyectos/retail/docs/SISTEMA_DE_DISENO.md) y [`StyleGalleryView.xaml`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Views/Dev/StyleGalleryView.xaml) (Ley 9).
- Tarjeta **Monotributo** en Ajustes (visible con emisor Monotributo): categoría declarada y los tres parámetros declarados.
- **Escala de categorías**: grilla de 11 filas con los 4 topes, el precio máximo, el porcentaje opcional, la fuente y la fecha. Acciones: *Nueva escala a partir de la vigente*, editar y guardar.
- Pruebas de ViewModel, humo STA y capturas Light/Dark.

### M5 — UI del monitor y aviso en el tablero
- Panel `MonitorMonotributoPanel` + `MonitorMonotributoViewModel` (IU-16), séptimo reporte del Tablero (MM-25; la página `MonotributoView` original se eliminó).
- Gráfico de barras de ingresos mensuales (LiveCharts) con la línea del tope de la categoría declarada; antes de hacerlo, leer la guía `dataviz`.
- Franja en `DashboardView` (MM-19).
- Opcional: exportación a PDF (MM-20).
- Pruebas de ViewModel (estados de carga, error, "no aplica", cada nivel), humo STA, capturas con `DatosDeMuestra` en tres escenarios (OK, Atención y Riesgo de exclusión) y `audit-xaml.ps1`.

### M6 — Cierre
Verificación Release completa (cierre de módulo, AGENTS.md), mapa actualizado y PR solo a pedido del estudiante.

---

## 9. Riesgos

| ID | Riesgo | Mitigación |
| :--- | :--- | :--- |
| R-1 | Los valores de la escala o una regla del régimen cambian | MM-03 (datos, no código), MM-04 (historial), MM-17 (aviso de antigüedad) |
| R-2 | El criterio de "ingresos" difiere del que usa ARCA o el contador (facturado frente a percibido) | MM-09 **A verificar**; la consulta está aislada en un único método |
| R-3 | El comercio tiene ingresos fuera de Retail (otra actividad, otro sistema) | MM-24: la leyenda lo explica; el monitor es una herramienta de control, no una declaración |
| R-4 | Las ventas anteriores al módulo 5.2 no tienen comprobante: los primeros meses subestiman los ingresos | El monitor indica desde qué mes hay datos fiscales e informa "historia incompleta" si son menos de 12 meses |
| R-5 | Falsas alarmas por una escala vieja | MM-17 |
| R-6 | Se interpreta el monitor como asesoramiento profesional | MM-24 y la sección 3 del plan |

---

## 10. Fuera de Alcance

- **Recategorizarse desde Retail** o conectarse con el portal de ARCA (MM-23).
- **Módulo de gastos** (alquiler, servicios, cuota): cuando exista, los alquileres declarados (MM-06) podrán calcularse y la causal de compras sumará los gastos.
- **Calendario de vencimientos** y registro del pago de la cuota.
- **Ingresos Brutos y tasas municipales**: dependen de la provincia y el municipio.
- **Notas de crédito**: el monitor queda preparado (MM-21).
- **Notificaciones fuera de la app** (correo, Windows).

---

## 11. Preguntas de Defensa Anticipadas

1. **¿Por qué los topes no son constantes en el código?** Porque cambian dos veces por año por resolución de ARCA. Son **datos** del negocio, no reglas; las reglas (cómo se elige la categoría) sí están en el dominio (MM-03, MM-07).
2. **¿Por qué `EscalaMonotributo` es una raíz con categorías internas y no once registros sueltos?** Porque la invariante "topes crecientes de A a K" involucra a todas las categorías a la vez; solo un agregado puede garantizarla de forma atómica (Ley 2).
3. **¿Dónde se calcula la categoría: en SQL o en C#?** SQL suma los ingresos por mes (Ley 8); el dominio decide la categoría sobre esos totales. Llevar la regla a SQL violaría la frontera CQRS/DDD de la misma ley.
4. **¿Por qué se usa la fecha del comprobante y no la de la venta?** Porque ARCA evalúa lo facturado, y desde el módulo 5.5 una venta puede facturarse días después (MM-09).
5. **¿Por qué el monitor no bloquea la venta cuando hay riesgo?** Porque RF-17 y el principio del sistema son que nada externo detenga la operación del mostrador. El monitor informa y el gerente decide.
6. **¿Por qué se conservan las escalas viejas?** Trazabilidad: permite explicar qué topes se usaron en cada momento. Además, el borrado físico está prohibido (Ley 3).
7. **¿Cómo se prueba una regla que depende de "hoy"?** Las reglas reciben la fecha como parámetro y el servicio usa `TimeProvider`, igual que `FiscalService` y `VentaService`; nunca `DateTime.Now` dentro del dominio.

---

## 13. Verificación Normativa (M0, 2026-12-01)

> Consultas hechas el **2026-12-01**. Nivel de confianza: **Oficial** = leído en el sitio de ARCA/AFIP o en el texto de la norma; **Dos fuentes** = coinciden dos publicaciones independientes, sin texto oficial; **No confirmado** = se indica lo hallado. No es asesoramiento impositivo: los valores se siembran en la base (MM-05) y el Gerente puede corregirlos (MM-03).

### 13.1 Escala vigente desde el 01/08/2026 (MM-05)

Fuente oficial: [ARCA, Valores de aplicación desde el 1/08/2026](https://arca.gob.ar/monotributo/categorias.asp) (el mismo contenido se lee en [afip.gob.ar/monotributo/categorias.asp](https://www.afip.gob.ar/monotributo/categorias.asp)), consultada el 2026-12-01. Contrastada con [iProfesional, 02/08/2026](https://www.iprofesional.com/impuestos/461293-monotributo-asi-quedan-las-escalas-topes-e-importes-a-pagar-desde-agosto-2026) y [Perfil](https://www.perfil.com/noticias/economia/arca-publico-nueva-tabla-monotributo-cuales-escalas-topes-cuotas-desde-agosto-2026-a40.phtml) (topes de ingresos) y [Tiendanube](https://www.tiendanube.com/blog/categorias-monotributo/) (tabla completa). **Vigencia:** desde el **2026-08-01**; la próxima actualización se espera en enero/febrero de 2027.

| Categoría | Ingresos brutos anuales (máx.) | Superficie afectada (máx.) | Energía eléctrica anual (máx.) | Alquileres devengados anuales (máx.) |
| :---: | ---: | ---: | ---: | ---: |
| A | $12.009.410,45 | 30 m² | 3.330 kWh | $2.792.886,15 |
| B | $17.595.182,74 | 45 m² | 5.000 kWh | $2.792.886,15 |
| C | $24.670.494,31 | 60 m² | 6.700 kWh | $3.816.944,41 |
| D | $30.628.651,43 | 85 m² | 10.000 kWh | $3.816.944,41 |
| E | $36.028.231,33 | 110 m² | 13.000 kWh | $4.841.002,66 |
| F | $45.151.659,41 | 150 m² | 16.500 kWh | $4.841.002,66 |
| G | $53.995.798,87 | 200 m² | 20.000 kWh | $5.771.964,69 |
| H | $81.924.660,37 | 200 m² | 20.000 kWh | $8.378.658,45 |
| I | $91.699.761,90 | 200 m² | 20.000 kWh | $8.378.658,45 |
| J | $105.012.519,20 | 200 m² | 20.000 kWh | $8.378.658,45 |
| K | $126.610.838,75 | 200 m² | 20.000 kWh | $8.378.658,45 |

* **Unidad de la energía:** la página oficial dice **kWh** ("Hasta 3330 kWh"); algunos blogs escriben "kW", que es un error. El campo de la escala se llama `EnergiaMaximaKwh`.
* **Confianza:** **Oficial** (ARCA) para los 44 valores; los 11 topes de ingresos y los topes de la A y la K coinciden además en dos publicaciones de prensa. Superficie, energía y alquileres se verificaron contra el sitio oficial y un segundo sitio (Tiendanube). Una nota de prensa trunca el tope de la K a $126.610.830: el valor correcto es **$126.610.838,75**.
* Hay una fila con alquileres repetidos (A = B, C = D, E = F, H a K): es lo que publica ARCA, no un error de carga.

### 13.2 Parámetros del régimen

| Parámetro | Valor / resultado | Fuente | Confianza |
| :--- | :--- | :--- | :---: |
| **Precio unitario máximo** para venta de cosas muebles (MM-13) | **$716.840,77**, igual para todas las categorías, vigente desde el 2026-08-01. La ley fijó $385.000 en 2024 (art. 2, inc. c) y ARCA lo actualiza con la escala | [ARCA, categorías](https://arca.gob.ar/monotributo/categorias.asp); [Ley 24.977 texto actualizado, art. 2](https://www.argentina.gob.ar/normativa/nacional/ley-24977-51609/actualizacion); confirmado también por Tiendanube y iProfesional | Oficial |
| **Calendario de la recategorización** (MM-08) | **Dos por año.** Se calcula al cierre de cada **semestre calendario** (enero–junio y julio–diciembre) sobre los **últimos 12 meses**: la de enero evalúa de enero a diciembre del año anterior y la de julio, de julio a junio. El trámite se hace por el portal y vence el **día 5 de febrero y de agosto**. La nueva categoría rige con el vencimiento del mes siguiente (cuota del 20 de agosto, por ejemplo). Quien no cambia de categoría o tiene menos de 6 meses en el régimen no necesita hacerlo | [Ley 24.977, Anexo, art. 9](https://www.argentina.gob.ar/normativa/nacional/ley-24977-51609/actualizacion) (semestre calendario); [ARCA, ayuda de recategorización](https://www.afip.gob.ar/monotributo/ayuda/recategorizacion.asp) (febrero y agosto, hasta el día 5; últimos 12 meses); [Infobae, 2026-07-21](https://www.infobae.com/economia/2026/07/21/monotributo-como-son-las-nuevas-escalas-y-hasta-cuando-hay-tiempo-para-recategorizarse/) (ejemplo julio 2025 a junio 2026) | Oficial (semestre y plazo); la **fecha en que rige** la nueva categoría la dan solo fuentes de prensa |
| **Causal de exclusión por compras y gastos** (MM-14) | **Vigente.** La Ley 27.743 **modificó** el inciso, no lo derogó. Art. 20, inc. j): compras **más gastos** inherentes a la actividad de los últimos 12 meses que totalicen **80 %** (venta de bienes) o **40 %** (locaciones, prestaciones de servicios y obras) o más, **del tope de ingresos brutos de la categoría K**. Si no alcanza la exclusión de pleno derecho, ARCA puede usarlo para recategorizar de oficio (último párrafo del art. 20) | [Ley 24.977 texto actualizado, art. 20](https://www.argentina.gob.ar/normativa/nacional/ley-24977-51609/actualizacion) y [Infoleg, texto actualizado](https://servicios.infoleg.gob.ar/infolegInternet/anexos/50000-54999/51609/texact.htm) (ambos con el inciso sin marca de derogación) | Oficial |
| **Criterio de ingresos brutos** (MM-09) | **Devengado**, no percibido: una factura emitida en junio y cobrada en agosto cuenta en el período que incluye junio. La ley habla de "ingresos brutos acumulados" y de "ingresos brutos obtenidos"; no se halló en el texto oficial leído una definición expresa de devengado/percibido (la reglamentación no se pudo leer) | [Infobae, 2026-07-21](https://www.infobae.com/economia/2026/07/21/monotributo-como-son-las-nuevas-escalas-y-hasta-cuando-hay-tiempo-para-recategorizarse/) (devengado, con ejemplo); otra fuente de prensa citada por el buscador coincide; [Ley 24.977, art. 9](https://www.argentina.gob.ar/normativa/nacional/ley-24977-51609/actualizacion) | Dos fuentes de prensa; **no confirmado en texto oficial** |
| **Exclusión por superar el tope de la K** (MM-09, MM-15) | **Confirmado.** Art. 20, inc. a): "la suma de los ingresos brutos [...] en los últimos doce (12) meses inmediatos anteriores a la obtención de cada nuevo ingreso bruto [...] exceda el límite máximo establecido para la Categoría K". Es en cualquier momento, no solo en la recategorización | [Ley 24.977 texto actualizado, art. 20, inc. a)](https://www.argentina.gob.ar/normativa/nacional/ley-24977-51609/actualizacion) | Oficial |
| **Exclusión por parámetros físicos y alquileres** | Art. 20, inc. b): superficie, energía o alquileres devengados por encima de los máximos de la **K** también excluyen de pleno derecho | Ídem | Oficial |
| **Control bancario** (MM-12) | Art. 20, inc. e): depósitos bancarios depurados incompatibles con los ingresos declarados; inc. d): consumos personales incompatibles; inc. i): operaciones sin factura. Respaldan el sentido del indicador de coherencia | Ídem | Oficial |

### 13.3 Qué cambia o se matiza en las decisiones

| Decisión | Resultado | Acción |
| :--- | :--- | :--- |
| MM-14 (compras) | La causal **existe** (el plan dudaba de su vigencia). Pero son **dos porcentajes** (80 % bienes, 40 % servicios) y la base es compras **más gastos** | Nota **⚠️ Revisar** en la tabla; resolver en M1 si el modelo lleva uno o dos porcentajes. La decisión no se modificó |
| MM-07 (*Excluido*) | La exclusión también ocurre si los parámetros físicos o los alquileres superan los de la K | Nota **⚠️ Revisar**; ajustar `DeterminarCategoria` en M1 |
| MM-08 (calendario) | Coincide con el plan en los períodos evaluados; el trámite vence el 5 de febrero y de agosto | Nota **⚠️ Revisar** sobre qué fecha devuelve `ProximaRecategorizacion` |
| MM-09 (ingresos) | Devengado (compatible con facturado por fecha del comprobante); sin texto oficial | Se mantiene; consulta única al contador |
| MM-05 (escala inicial) | Los 44 valores, el precio máximo y la vigencia están confirmados | M1 siembra la tabla 13.1 con `VigenteDesde` = 2026-08-01 y `Fuente` = la URL oficial y la fecha de consulta |

### 13.R Resolución de las notas de M0 (orquestador, 2026-12-01)

| Decisión | Resolución para M1 | Fundamento |
| :--- | :--- | :--- |
| MM-07 | `DeterminarCategoria` devuelve *Excluido* si **cualquiera** de los cuatro parámetros supera el máximo de la K (art. 20, incs. a y b). `ParametroLimitante` informa cuál | Mismo cálculo, sin costo adicional: cada parámetro ya se compara contra la escala |
| MM-08 | `ProximaRecategorizacion(hoy)` devuelve el **cierre del semestre** (30/06 o 31/12), que define el período evaluado; una regla aparte, `VencimientoTramite(cierre)`, devuelve el **5 de agosto o el 5 de febrero** siguientes, y el monitor muestra las dos fechas | El período (qué meses cuentan) y el plazo (hasta cuándo se hace el trámite) son dos datos distintos; mezclarlos en una sola fecha es el error que la nota advertía |
| MM-14 | Se conserva **un único** `PorcentajeComprasExclusion`, sembrado en **80 %** (venta de bienes, la actividad principal de una librería). El indicador se rotula "Compras registradas en Retail (no incluye gastos)" y la leyenda aclara que la causal suma también los gastos y que para servicios el porcentaje es 40 % | Un segundo porcentaje exigiría clasificar cada venta como bien o servicio para prorratear, algo que el comercio objetivo no necesita (YAGNI). El valor es editable si el comercio fuera principalmente de servicios |
