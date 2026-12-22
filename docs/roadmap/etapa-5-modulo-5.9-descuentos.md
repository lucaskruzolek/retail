# Módulo 5.9: Descuentos por Ítem y a la Compra Entera

**Etapa:** 5 | **Depende de:** Módulos 5.1, 5.3, 5.4 y 5.5 | **Decisiones:** DC-01 a DC-15 | **Fases:** F1 a F7
**Requisito nuevo:** RF-38 | **Modificados:** RF-11, RF-12, RF-25, RF-30, IU-02, IU-13, IU-14

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| F1 | Documentación: este plan, ERS, `DER.mmd` | ✅ |
| F2 | Dominio: `DescuentoComercial`; ventas, presupuestos y listas | ✅ |
| F3 | Aplicación y persistencia: DTO, validadores, servicios, migración, consultas | ✅ |
| F4 | POS: diálogo de descuento, botones, guardar y cargar | ✅ (las pruebas de la App y las capturas corren en la CI, en Windows) |
| F5 | Editores de presupuestos y de listas | ✅ (las pruebas de la App y las capturas corren en la CI, en Windows) |
| F6 | Tickets, PDF, factura y reportes | ✅ |
| F7 | Cierre: verificación, mapa y PR | 🟡 falta la prueba manual y visual en Windows |

---

## 2. Problema

El total de una venta o de un presupuesto ya admitía un descuento en pesos (`Venta.Descuento`, `Presupuesto.Descuento`), pero el POS solo lo mostraba: no había forma de cargarlo. No existían el descuento por ítem, el porcentual ni los descuentos en las listas.

---

## 3. Decisiones

Todas cerradas el 2026-12-22.

| ID | Decisión | Fundamento |
| :--- | :--- | :--- |
| DC-01 | Un único objeto de valor, `DescuentoComercial` (tipo `Porcentaje` o `Monto`, y valor), para ítems y totales de ventas, presupuestos y listas | Una sola regla de cálculo. Lo usan el servidor y la pantalla, así el total cobrado y el registrado coinciden siempre |
| DC-02 | El descuento por ítem es **sobre la línea completa**, no por unidad | Decisión del comercio: es el importe que ve el cajero |
| DC-03 | Se acumulan: primero los de cada línea; el general se calcula sobre el subtotal ya descontado | Es el orden habitual y evita descontar dos veces el mismo peso |
| DC-04 | El importe que resulta de un porcentaje se redondea a **pesos enteros** (el punto medio se aleja del cero). El 100 % descuenta el importe exacto | Los precios no llevan centavos (D-38) |
| DC-05 | El importe descontado **se topa** en el importe al que se aplica; nunca hay subtotales ni totales negativos | Si después baja la cantidad o cambia el precio, un monto fijo puede superar la línea. El diálogo sí rechaza cargar un monto mayor al importe actual |
| DC-06 | Porcentaje: mayor que 0 y hasta 100. Monto: mayor que 0. Ambos con hasta 2 decimales. Sin descuento es `null`, no cero | Un descuento de cero no es un descuento |
| DC-07 | **Cualquier operador** (Cajero o Gerente) puede descontar, sin límite | Decisión del comercio; coincide con PS-15 |
| DC-08 | Los descuentos se aplican con **botones, sin atajos de teclado** | Decisión del comercio |
| DC-09 | Ventas y presupuestos guardan tipo, valor **e importe** resultante. El cliente envía tipo y valor; el importe lo calcula el servidor | Son documentos históricos: el importe no puede depender de recalcularlo. Mismo criterio que D-11 |
| DC-10 | Las listas guardan **solo tipo y valor**, en cada renglón y en la lista | La lista sigue el precio del día (L-08): el importe se calcula al mostrar, imprimir o vender. Admiten porcentaje y monto |
| DC-11 | `subtotal_item` pasa a ser el importe **neto** de la línea; `subtotal` es la suma de esos netos y `descuento` sigue siendo solo el importe general | El IVA (`DesgloseIva`) y la rentabilidad (prorrateo D-4) parten de `subtotal_item` y quedan correctos sin cambiar sus fórmulas |
| DC-12 | `descuento_items` (suma de los descuentos de las líneas) se guarda en `VENTAS` y `PRESUPUESTOS` | El reporte de ventas suma ambos descuentos sin una subconsulta por venta |
| DC-13 | **Agregar** una lista a un ticket con artículos trae los descuentos de sus renglones pero **no** el general, y se avisa. Si el artículo ya está en el ticket, se conserva el descuento de esa línea. **Reemplazar** (o cargar sobre un ticket vacío) trae todos | El general afectaría a artículos ajenos a la lista |
| DC-14 | Presupuesto vencido: los descuentos se mantienen y los porcentajes se recalculan sobre los precios de hoy. En el POS se pueden editar siempre (PS-15) | El vencimiento libera el precio, no la bonificación |
| DC-15 | Una venta con total $ 0 (descuento del 100 %) se puede confirmar sin pagos; no genera comprobante fiscal (FE-30) | El dominio ya lo admitía, pero el POS trataba un cobro sin pagos como cancelado |

---

## 4. Diseño por Capa

### 4.1 Dominio

* `TipoDescuentoEnum` (`Porcentaje = 1`, `Monto = 2`).
* `ValueObjects/DescuentoComercial`: `Crear(tipo, valor)`, que valida DC-06, y `CalcularSobre(importe)`, que aplica DC-04 y DC-05.
* `DetalleVenta` y `DetallePresupuesto`: `TipoDescuento?`, `ValorDescuento?`, `MontoDescuento` y `SubtotalItem` neto, recalculado al cambiar la cantidad.
* `Venta` y `Presupuesto`: `TipoDescuento?`, `ValorDescuento?`, `Descuento` (importe general) y `DescuentoItems`. Cualquier cambio en los ítems recalcula el importe general.
* El mismo artículo repetido con descuentos distintos lanza `DomainException`, igual que con precios distintos.
* `ListaArticulos` y `RenglonLista`: `TipoDescuento?` y `ValorDescuento?`. Actualizar la lista desde el POS o el editor reemplaza también los descuentos.

### 4.2 Aplicación

* `DescuentoDto` (`Tipo`, `Valor`) con un validador compartido. Reemplaza al `decimal Descuento` de entrada en `CrearVentaDto` y `CrearPresupuestoDto`, y se agrega a los ítems y a las listas.
* Los DTO de salida informan tipo, valor e importe. `SubtotalItem` es neto en todos.

### 4.3 Persistencia

| Tabla | Columnas nuevas |
| :--- | :--- |
| `DETALLE_VENTAS`, `DETALLE_PRESUPUESTOS` | `tipo_descuento` y `valor_descuento` (nullable), `monto_descuento` (0 por defecto) |
| `VENTAS`, `PRESUPUESTOS` | `tipo_descuento` y `valor_descuento` (nullable), `descuento_items` (0 por defecto) |
| `RENGLONES_LISTA`, `LISTAS_ARTICULOS` | `tipo_descuento` y `valor_descuento` (nullable) |

* `CHECK` en cada tabla: tipo y valor son ambos nulos o ambos presentes; valor mayor que 0; porcentaje de hasta 100; importes no negativos.
* La migración convierte los descuentos existentes (`descuento > 0`) en tipo `Monto` con ese valor.
* `IX_VENTAS_fecha_hora` incluye `descuento_items`.

### 4.4 Interfaz

* **`DescuentoDialog`:** selector % o $, valor, vista previa (importe, descuento y resultado), **Aplicar**, **Quitar descuento** (si ya hay uno) y **Cancelar**. Es el mismo para la línea y para la compra.
* **POS:** botón de descuento en cada línea y botón junto a "Descuentos" en el panel. La línea con descuento muestra el importe original tachado, el neto y la etiqueta del descuento. El resumen separa los descuentos por ítem del general.
* **Editores de presupuestos y de listas:** las mismas acciones por renglón y para el total. El detalle del presupuesto los muestra.

### 4.5 Salidas

* **Ticket y PDF (venta, presupuesto y lista):** cada línea muestra su importe bruto y, debajo, el descuento con su importe en negativo; el general figura en los totales.
* **Factura:** cada renglón muestra su bonificación y el importe neto. En la Factura A, sin IVA.
* **Reportes:** "Descuentos" suma `descuento + descuento_items`.
