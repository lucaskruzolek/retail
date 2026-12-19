# Módulo 5.8: Gastos del Negocio

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Etapa:** 5 (Presupuestos y ARCA) | **Depende de:** Módulo 5.7 (monitor del monotributo) y Track 6.4 (Tablero) | **Decisiones:** G-1 a G-10, MM-29 | **Fases:** F1 a F7
**Requisitos nuevos:** RF-37, IU-17 | **Requisitos modificados:** RF-35 (compras y gastos con factura), IU-11 (tarjetas del Tablero)

> **Estado del documento:** decisiones G-1 a G-10 **aprobadas por el estudiante el 2026-12-19** (plan completo aprobado en la conversación del proyecto; el número de comprobante opcional en el remito, la lista de categorías y el acceso solo del Gerente se tomaron con la recomendación del plan).

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| F0 | Documentación: este plan, ERS (RF-37, IU-17), MM-29 del módulo 5.7, `DER.mmd` y mapa | ✅ Hecha (2026-12-19) |
| F1 | Dominio: raíz `Gasto` y `CategoriaGastoEnum` | ✅ Hecha (2026-12-19) |
| F2 | Aplicación: DTOs, validadores, `IGastoService`/`GastoService`, puerto `IGastoQueryService` | ✅ Hecha (2026-12-19) |
| F3 | Infraestructura: `GastoConfiguration`, migración `AgregarGastos`, `GastoQueryService` | ✅ Hecha (2026-12-19) |
| F4 | Monotributo: los gastos con factura suman en MM-14 y MM-27 | ✅ Hecha (2026-12-19) |
| F5 | Tablero: indicadores Gastos y Resultado del período | ✅ Hecha (2026-12-19) |
| F6 | UI: página Gastos, formulario, tarjetas del Tablero, humo STA y capturas | ✅ Escrita (2026-12-19); pendiente de compilar y de las capturas en Windows |
| F7 | Cierre: verificación Release completa, mapa y PR | ⏳ En revisión |

---

## 2. Problema

La aplicación sabe cuánto **vende** (ventas y servicios) y cuánto **compra para revender** (Compras), pero no cuánto cuesta **sostener el negocio**: luz, internet, alquiler, tinta, papel, reparaciones. Sin eso:

1. El Tablero muestra el margen de los productos y los ingresos por servicios, pero no la **ganancia real**.
2. El control de exclusión del monotributo (MM-14) mira solo compras, aunque la causal legal es **compras más gastos** (art. 20, inc. j; ver la sección 13 del módulo 5.7).

## 3. Decisiones

| ID | Decisión | Estado | Fundamento |
| :--- | :--- | :---: | :--- |
| G-1 | **Entidad nueva `Gasto`**, raíz de agregado separada de `Compra` | Cerrada (2026-12-19) | Una compra mueve stock y costo de reposición; un gasto no. Mezclarlos obliga a «compras sin artículos» y a reglas especiales por todos lados (Ley 2). Alternativa descartada: reutilizar `Compra` con detalle vacío |
| G-2 | **Registro plano, sin renglones** (no hay `DetalleGasto`) | Cerrada (2026-12-19) | Un gasto es un importe con categoría; YAGNI |
| G-3 | **Categoría = enum** `CategoriaGastoEnum`, persistido como texto: Insumos, ServiciosPublicos, Mantenimiento, Alquiler, ImpuestosYTasas, Publicidad, Otros | Cerrada (2026-12-19) | Lista corta y estable; evita un ABM de categorías. Mismo patrón que `EstadoPedidoEnum`. Costo: agregar una categoría exige una versión nueva |
| G-4 | **Comprobante FACTURA o REMITO**, con las constantes de `Compra` (`Compra.TipoFactura`, `Compra.TipoRemito`). El número es obligatorio en una factura y opcional en un remito | Cerrada (2026-12-19) | Es lo que discrimina qué suma para ARCA (MM-28): una sola regla para compras y gastos. Un remito de feria puede no tener número |
| G-5 | **Proveedor opcional** (`IdProveedor?`) | Cerrada (2026-12-19) | La luz o el alquiler no siempre están cargados como proveedor |
| G-6 | **Baja lógica** (`MarkAsDeleted`) y corrección con un método de dominio (`Corregir`) | Cerrada (2026-12-19) | Ley 3: un gasto mal cargado se anula, no se borra |
| G-7 | **Solo el Gerente** registra, corrige, anula y consulta | Cerrada (2026-12-19) | Son datos financieros del negocio; mismo control que el monitor (`AutorizacionGerente`) |
| G-8 | Los gastos con **FACTURA** suman a las compras con factura en MM-14 y MM-27; los de **REMITO** no (MM-29) | Cerrada (2026-12-19) | Replica la causal legal y la regla ya aprobada para las compras (MM-28) |
| G-9 | **Resultado del período** = margen bruto de los productos + ingresos por servicios − **todos** los gastos (factura y remito). Las compras **no** se restan | Cerrada (2026-12-19) | La ganancia real incluye todo lo pagado, tenga o no factura. El margen ya descuenta el costo de lo vendido (`costo_unitario` en `DETALLE_VENTAS`): restar las compras lo contaría dos veces |
| G-10 | **Fuera de alcance:** asientos, IVA crédito fiscal, libros, gastos recurrentes automáticos y adjuntar el PDF de la factura | Cerrada (2026-12-19) | Es contabilidad (del contador); el monotributista no computa el IVA de las compras |

## 4. Flujo

```mermaid
flowchart LR
    G[Gerente carga un gasto] --> V[GastoService + FluentValidation]
    V --> D[Gasto.Registrar: invariantes de dominio]
    D --> R[(GASTOS)]
    R --> M[MonotributoQueryService: compras + gastos FACTURA]
    R --> T[ReporteService: gastos del período]
    M --> C1[MM-14 control de exclusión]
    M --> C2[MM-27 Compras y facturación]
    T --> C3[Resultado = margen + servicios - gastos]
```

## 5. Riesgos

| Riesgo | Mitigación |
| :--- | :--- |
| Doble conteo de costos en el resultado | G-9: se restan gastos, no compras; prueba con un caso numérico explícito (`ReporteServiceTests`) |
| `FechaEmision` y zona horaria | Mismo criterio que `Compra`: el día del comprobante, comparado como día en SQL |
| Cambio de nombres en DTOs y pantallas del monotributo | Se mantienen los nombres de las propiedades; cambian solo los textos |
| Migración sobre bases en producción | Migración aditiva (solo crea la tabla `GASTOS`) |
| Comprobantes duplicados | Índice único filtrado `UX_GASTOS_Comprobante` (proveedor, tipo y número) solo con proveedor y número, y sin baja |
