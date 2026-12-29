# Módulo 5.10: Liquidación de Cuenta Corriente y Factura Única

**Etapa:** 5 | **Depende de:** Módulos 3.2 (clientes y cobranzas), 5.2 (ARCA), 5.5 (facturación posterior) y 5.9 (descuentos) | **Decisiones:** LQ-01 a LQ-20 | **Fases:** L0 a L7
**Requisito nuevo:** RF-39 | **Modificados:** RF-16, RF-18, RF-20, RF-25, RF-31, RF-32, RF-33, RF-35, IU-07, IU-09, IU-11, IU-15

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| L0 | Documentación: aprobar este plan, ERS y `DER.mmd` | ✅ |
| L1 | Dominio: `LiquidacionCuentaCorriente`, cálculo de precios, saldo y origen del comprobante | ✅ |
| L2 | Persistencia: tablas, saldos iniciales y copia en la nube | ✅ |
| L3 | Aplicación: consultar pendientes y liquidar | ✅ |
| L4 | Fiscal: una factura por liquidación, PDF, ticket y Consola | ✅ |
| L5 | Interfaz: diálogo de liquidación e historial | ✅ |
| L6 | Lecturas: Ventas, reportes, monotributo | ✅ |
| L7 | Cierre: verificación Release, manual, mapa y PR | ✅ |

---

## 2. Problema

A los clientes con cuenta corriente se les cargan ventas durante el mes. Cuando pagan, el comercio emite **una sola factura**, con fecha de ese día, por todas las ventas que abonan. Los precios se llevan a los de ese día, salvo que no convenga o que se haya pactado mantenerlos.

Hoy no se puede expresar:

| Necesidad | Situación actual |
| :--- | :--- |
| Una factura por varias ventas | `ComprobanteFiscal.IdVenta` es obligatorio y tiene índice único |
| Saber qué ventas se pagaron | `CobranzaCliente` solo baja `Cliente.SaldoCuentaCorriente`: no guarda qué ventas cancela |
| Cobrar a precio de hoy | `DetalleVenta` guarda el precio del día de la venta |
| Cobrar más que la deuda registrada | `Cliente.AcreditarCobranza` lanza `CobranzaExcedeDeudaException` |

### Glosario

| Término | Significado |
| :--- | :--- |
| **Liquidación** | Operación que cancela un conjunto de ventas de cuenta corriente de un cliente |
| **Venta pendiente** | Venta con un pago en cuenta corriente que todavía no se canceló |
| **Ajuste** | Total liquidado menos importe original. Puede ser positivo, cero o negativo |
| **A cuenta** | Dinero ya cobrado que todavía no se aplicó a ninguna venta |

---

## 3. Decisiones

LQ-04 y LQ-05 las definió el comercio. El 2026-12-29 se aprobó el plan completo y se cerraron todas.

**Regla de negocio:** se factura **al momento de cobrar**. Una compra de un mes que se paga al siguiente no requiere tratamiento especial.

### 3.1 La liquidación

| ID | Decisión | Fundamento |
| :--- | :--- | :--- |
| LQ-01 | Raíz de agregado nueva, `LiquidacionCuentaCorriente`, que referencia al cliente y a las ventas por identidad | Es un hecho propio del negocio, con sus invariantes. Una venta nueva descontaría el stock dos veces y duplicaría los reportes |
| LQ-02 | Las ventas originales no cambian precios, ítems ni total | Son documentos históricos: muestran qué se entregó y a qué precio |
| LQ-03 | Se eligen **ventas completas**. Una venta se liquida una sola vez | "Las ventas que abona". Pagar media venta obligaría a repartir el importe entre renglones |
| LQ-04 | **Actualizar los precios es opcional.** Se elige un modo para **toda** la liquidación: *Mantener los precios originales* o *Actualizar a los precios de hoy* | Decisión del comercio: depende de si conviene y de lo pactado con el cliente |
| LQ-05 | Antes de elegir se muestran los **dos totales y su diferencia** | Permite ver si actualizar favorece al comercio |
| LQ-06 | Ningún modo viene elegido y no se puede confirmar sin elegir. Si los totales coinciden, no se pregunta y se registra como original | Un valor sugerido se acepta sin leer. Aquí el error es cobrar mal a un cliente |
| LQ-07 | La liquidación guarda el modo y, en cada renglón, el precio original y el aplicado | Queda documentado qué se cobró, quién lo decidió (`IdUsuario`) y por cuánto |
| LQ-08 | Cualquier operador puede liquidar y elegir el modo. El cobro exige ser dueño del turno abierto | Coincide con las cobranzas (MT-14) y los descuentos (DC-07) |

### 3.2 Cálculo del precio actualizado

| ID | Decisión | Fundamento |
| :--- | :--- | :--- |
| LQ-09 | Se usa `Articulo.PrecioVenta` del momento, aunque sea menor que el original. Un artículo dado de baja conserva el original y se avisa | El modo se elige viendo el resultado (LQ-05). Un artículo de baja no tiene un precio vigente confiable |
| LQ-10 | Los descuentos se conservan: el porcentual se recalcula y el fijo mantiene sus pesos, con el tope de DC-05 | Mismo criterio que un presupuesto vencido (DC-14) |
| LQ-11 | El descuento general se calcula **venta por venta** y se prorratea en sus renglones. El residuo de redondeo va al renglón de mayor importe | Cada venta tiene su propio descuento. Prorratearlo sobre el conjunto alteraría el IVA de las otras |
| LQ-12 | El servidor recalcula al confirmar. Si el total difiere del que vio el operador, no guarda y pide revisarlo | Otra terminal pudo cambiar un precio. Mismo criterio que D-11 |

### 3.3 Saldo y cobro

| ID | Decisión | Fundamento |
| :--- | :--- | :--- |
| LQ-13 | El ajuste modifica el saldo sin controlar el límite de crédito, y la cobranza lo cancela en la misma transacción | El ajuste no es crédito nuevo: se paga en el acto |
| LQ-14 | La cobranza actual sigue existiendo y pasa a ser un **pago a cuenta**. La liquidación lo descuenta automáticamente | No obliga a cambiar la forma de trabajar y permite combinar medios: una parte a cuenta y el resto al liquidar |
| LQ-15 | El importe a cuenta **no se guarda**: es la suma de lo pendiente menos el saldo | Una sola fuente de verdad: dos contadores podrían contradecirse |
| LQ-16 | Un solo medio de pago por liquidación. Si lo pagado a cuenta cubre todo, no se crea cobranza | Igual que el modal de cobranza actual (YAGNI) |

### 3.4 Factura

| ID | Decisión | Fundamento |
| :--- | :--- | :--- |
| LQ-17 | Un comprobante pertenece a **una venta o a una liquidación**, nunca a ambas | Reutiliza la emisión, la conciliación y el reintento de 5.2: no hay un segundo camino hacia ARCA |
| LQ-18 | Las ventas ya facturadas o con pago mixto se pueden liquidar, pero **a precio original y fuera de la factura única** (*solo cobro*) | No se factura dos veces ni se cambia una factura emitida. Excluirlas haría imposible distinguir su cobro de un pago a cuenta (LQ-15) |
| LQ-19 | El receptor es siempre el cliente de la cuenta. Fecha y punto de venta son los de la emisión | Coincide con VF-10, VF-11 y VF-12 |
| LQ-20 | En el POS, con pago **íntegro** en cuenta corriente, el check **Facturar** se sugiere desmarcado. El cajero puede marcarlo | Con el valor actual se facturaría cada venta y no quedaría nada para la factura única. Cambia VF-03 |

---

## 4. Cómo Funciona

### 4.1 Elección del precio

| | Original | A precio de hoy |
| :--- | ---: | ---: |
| Venta 3/12: 2 cuadernos | $6.000 | $7.000 |
| Venta 15/12: 1 mochila, 10 % de descuento | $9.000 | $9.900 |
| **Total** | **$15.000** | **$16.900** |
| Diferencia | | **+$1.900** |

Si se había pactado el precio, se elige *Mantener* y se cobran $15.000.

### 4.2 Saldo

Datos: ventas elegidas por $10.000 (hoy $11.500), otra venta pendiente de $4.000 y $2.000 pagados a cuenta. El saldo es $12.000.

| Paso | Mantener | Actualizar |
| :--- | ---: | ---: |
| Saldo inicial | $12.000 | $12.000 |
| Ajuste | $0 | +$1.500 |
| A cobrar (total menos lo pagado a cuenta) | −$8.000 | −$9.500 |
| **Saldo final** (la venta no elegida) | **$4.000** | **$4.000** |

La factura sale por el total liquidado ($10.000 u $11.500), no por lo cobrado ese día.

**Caso límite:** si los precios bajaron y lo pagado a cuenta supera todo lo que se debe a precio de hoy, el saldo quedaría negativo. *Actualizar* se rechaza con un mensaje claro y queda disponible *Mantener*.

### 4.3 Secuencia

```mermaid
sequenceDiagram
    actor U as Operador
    participant VM as LiquidarCuentaViewModel
    participant LS as LiquidacionService
    participant DB as SQL Server
    participant FS as FiscalService
    VM->>LS: ObtenerPendientesAsync(cliente)
    LS-->>VM: Cada venta en ambos modos, y a cuenta
    U->>VM: Marca ventas (la pantalla suma)
    U->>VM: Elige el modo, el medio y Facturar
    VM->>LS: LiquidarAsync(dto con el total y el cobro vistos)
    LS->>DB: Bloqueo de la cuenta del cliente
    LS->>LS: Recalcula y compara (LQ-12)
    LS->>DB: Liquidación, ajuste, cobranza, caja y comprobante pendiente
    Note over LS,DB: Una única transacción (ACID)
    LS->>DB: Libera el bloqueo
    opt Facturar
        LS->>FS: Emitir dentro del presupuesto de tiempo (FE-11)
        Note over FS: Si ARCA falla, el cobro ya está guardado y resuelve la Consola (RF-17)
    end
    LS-->>VM: Resultado y estado de la factura
```

### 4.4 Concurrencia

| Caso | Protección |
| :--- | :--- |
| Dos terminales liquidan la misma venta | Índice único sobre `id_venta` en las ventas liquidadas |
| Una venta a crédito o una cobranza durante la liquidación | `rowversion` del cliente, que siempre se marca como modificado |
| El turno se cierra durante el cobro | `rowversion` del turno, con el diagnóstico de `CajaService` |
| Una terminal factura una venta suelta mientras otra la liquida | Bloqueo de aplicación por cliente en ambas operaciones |

El último caso es un *write skew*: cada operación escribe en una tabla distinta y ningún índice las cruza. Se reutiliza `BloqueoDeAplicacionSqlServer`, como en `IBloqueoGerentes`.

---

## 5. Diseño por Capa

### 5.1 Dominio

```mermaid
classDiagram
    class LiquidacionCuentaCorriente {
        +int IdCliente
        +int IdTurno
        +int IdUsuario
        +DateTime FechaHora
        +ModoPrecioLiquidacionEnum ModoPrecio
        +decimal TotalOriginal
        +decimal Ajuste
        +decimal Total
        +decimal TotalFacturable
        +decimal ACuentaAplicado
        +int? IdCobranza
    }
    class VentaLiquidada {
        +int IdVenta
        +bool SoloCobro
        +decimal ImporteOriginal
        +decimal ImporteLiquidado
    }
    class RenglonLiquidacion {
        +int IdArticulo
        +string Descripcion
        +int Cantidad
        +decimal PrecioOriginal
        +decimal PrecioAplicado
        +decimal Bonificacion
        +decimal Importe
        +TratamientoIvaEnum TratamientoIva
    }
    LiquidacionCuentaCorriente "1" *-- "1..*" VentaLiquidada
    VentaLiquidada "1" *-- "0..*" RenglonLiquidacion
```

| Elemento | Cambio |
| :--- | :--- |
| `Enums/ModoPrecioLiquidacionEnum` (nuevo) | `Original = 1`, `Actualizado = 2` |
| `Entities/LiquidacionCuentaCorriente`, `VentaLiquidada`, `RenglonLiquidacion` (nuevos) | Raíz y entidades internas. Una venta *solo cobro* no lleva renglones |
| `Common/ReglasLiquidacion` (nuevo) | Cálculo puro de una venta en cada modo (LQ-09 a LQ-11), con `DescuentoComercial`. Lo usan la vista previa y la confirmación |
| `Entities/Venta` | `CuentaCorrienteCanceladaEn` (`DateTime?`) y `CancelarCuentaCorriente(fecha)`, que rechaza una segunda cancelación. Es el único dato que cambia (LQ-02) |
| `Entities/Cliente` | `AplicarAjusteLiquidacion(decimal)`: admite signo, no controla el límite y rechaza un saldo negativo |
| `Entities/ComprobanteFiscal` | `IdVenta` pasa a `int?`, se agrega `IdLiquidacion` (`int?`) y la fábrica `CrearParaLiquidacion` |
| `Common/ReglasComprobanteFiscal` | `SugerirFacturacion`: devuelve `false` si todos los pagos son en cuenta corriente (LQ-20) |

**Invariantes:** al menos una venta y ninguna repetida; todas del mismo cliente; en modo original el ajuste es cero; la suma de los renglones es `TotalFacturable`; lo aplicado a cuenta no supera el total; el IVA de cada renglón es la foto de la venta (FE-07).

### 5.2 Persistencia

| Tabla | Cambio |
| :--- | :--- |
| `LIQUIDACIONES_CC` (nueva) | Datos de la raíz y claves foráneas a cliente, turno, usuario y cobranza |
| `LIQUIDACIONES_CC_VENTAS` (nueva) | Índice **único** sobre `id_venta` |
| `LIQUIDACIONES_CC_RENGLONES` (nueva) | `CHECK` de cantidad positiva e importes no negativos |
| `VENTAS` | `cuenta_corriente_cancelada_en` opcional |
| `COMPROBANTES_FISCALES` | `id_venta` opcional, `id_liquidacion` opcional, índices únicos filtrados y `CHECK` de que haya exactamente uno |

**Datos existentes.** La migración decide qué ventas siguen pendientes. Por cliente, recorre sus ventas de cuenta corriente de la más nueva a la más vieja hasta cubrir el saldo; las anteriores quedan canceladas. Si la última cubre de más, la diferencia queda a cuenta. Con saldo cero, todas quedan canceladas.

> Ejemplo: saldo $7.000 y ventas de $5.000 (nueva), $4.000 y $3.000 (vieja). Quedan pendientes las de $5.000 y $4.000, con $2.000 a cuenta. La de $3.000 queda cancelada.

Si el saldo supera a todas las ventas, la diferencia no tiene una venta asociada: no se liquida y se cobra con la cobranza común.

**Copia en la nube.** En el mismo PR va una migración nueva en `supabase/migrations/`: tablas con RLS y permisos, columnas opcionales e `id_venta` sin `NOT NULL`. Se agrega su caso en `supabase/tests/permisos_y_reportes.sql`.

### 5.3 Aplicación

| Contrato | Responsabilidad |
| :--- | :--- |
| `ILiquidacionService.ObtenerPendientesAsync(idCliente)` | Ventas pendientes con sus dos importes, saldo e importe a cuenta. No guarda nada |
| `ILiquidacionService.LiquidarAsync(LiquidarCuentaDto)` | Confirma según §4.3 |
| `ILiquidacionService.ListarAsync(idCliente)` | Liquidaciones anteriores con el estado de su factura |
| `ILiquidacionQueryService` | Lecturas en SQL con `AsNoTracking` (Ley 8) |
| `IBloqueoCuentaCorriente` | Bloqueo por cliente. También lo toma `FacturarVentaAsync` si la venta tiene cuenta corriente |

`LiquidarCuentaDto` lleva cliente, turno, usuario, ventas, modo (obligatorio), total visto, importe a cobrar visto, medio, referencia, `Facturar` e `Imprimir`. Se valida con FluentValidation.

El check **Facturar** solo aparece con la facturación activa y ventas facturables. Arranca marcado, salvo con la política *Manual*.

### 5.4 Fiscal

`FiscalService` lee la venta en cinco lugares: `FacturarVentaAsync`, `ObtenerFacturaPdfAsync`, `RearmarAsync`, `ArmarSolicitudAsync` y `ArmarDatosFiscalesTicket`. Los reemplaza un `DocumentoFacturable` interno (cliente, renglones, descuento, total y condición de venta), que se arma desde una venta o una liquidación.

* `EmisionFiscalAcotada` y la emisión pasan a trabajar por comprobante, no por venta.
* `FacturarVentaAsync` rechaza una venta incluida en una liquidación, salvo las de *solo cobro* sin comprobante.
* `FacturarLiquidacionAsync` factura después una liquidación cobrada sin factura.
* En la factura se **agrupan** los renglones con el mismo artículo, precio, IVA y sin bonificación. El ticket lista las ventas incluidas.
* Las reglas del receptor (FE-20, FE-21) se validan antes de cobrar.

### 5.5 Interfaz

En **Clientes**, la acción **Liquidar cuenta** abre un diálogo redimensionable:

```text
┌ Liquidar cuenta: Escuela N.º 12 ───────────────────────────────┐
│ [ Pendientes ]  [ Anteriores ]                                 │
│ ☑ 03/12  Venta 1042                 $ 6.000        $ 7.000     │
│ ☑ 15/12  Venta 1077                 $ 9.000        $ 9.900     │
│ ☐ 20/12  Venta 1090  Ya facturada   $ 4.000        solo cobro  │
│                                                                │
│ ¿Qué precios se cobran?                                        │
│ ( ) Mantener los originales         $ 15.000                   │
│ ( ) Actualizar a los de hoy         $ 16.900   + $ 1.900       │
│                                                                │
│ Pagado a cuenta  − $ 2.000          A cobrar   $ —             │
│ Medio [Efectivo ▾]   ☑ Facturar   ☑ Imprimir                   │
│                               [Cancelar]  [Cobrar y facturar]  │
└────────────────────────────────────────────────────────────────┘
```

* La diferencia se muestra con signo y texto ("$ 1.900 más" o "menos"), no solo con color.
* Cada venta se despliega para ver precio original y de hoy por artículo.
* **Anteriores** permite reimprimir, descargar el PDF y facturar lo que quedó sin factura.
* La acción de cobranza pasa a llamarse **Registrar pago a cuenta**.

### 5.6 Otras pantallas

| Lugar | Cambio |
| :--- | :--- |
| Ventas (IU-15) | Una venta liquidada muestra el estado y el número de la factura de su liquidación. No ofrece *Facturar* |
| Consola fiscal (IU-07) | El `JOIN` obligatorio con ventas ocultaría estos comprobantes: pasa a admitir ambos orígenes. *Ver liquidación* abre el cliente en Clientes |
| Tablero (IU-11, RF-25) | Línea **Ajustes de cuenta corriente**, por fecha de liquidación, que suma al resultado del período y queda fuera de lo vendido, de los totales por artículo y del costo. Mismo criterio en los reportes de Supabase |
| Monotributo (RF-35) | Lo facturado ya suma por comprobante. *Vendido sin facturar* deja de contar las ventas incluidas en una liquidación autorizada |

---

## 6. Plan por Fase

Cada fase compila, deja sus tests en verde y se revisa antes de seguir.

| Fase | Trabajo | Tests principales |
| :--- | :--- | :--- |
| **L0** | RF-39 y requisitos modificados en la ERS; `DER.mmd`; VF-03 en el plan 5.5 | — |
| **L1** | §5.1 | Los dos modos; descuentos porcentual, fijo y general; residuo de redondeo; artículo de baja; precio que baja; saldo negativo; venta repetida; origen único del comprobante; sugerencia en cuenta corriente |
| **L2** | §5.2, configuraciones y las dos migraciones | Saldos iniciales: cero, exacto, parcial y mayor que las ventas; `CHECK` e índices; `TablaDeLaCopiaTests` |
| **L3** | §5.3 | Cobro en ambos modos; a cuenta parcial y total; total desactualizado; turno ajeno o cerrado; nada guardado si algo falla; dos terminales; carrera con la factura suelta |
| **L4** | §5.4 | Total de la factura igual al liquidado en A, B y C; IVA mixto con descuentos distintos; ARCA caído y reintento; **regresión** de la factura por venta |
| **L5** | §5.5 | No confirma sin elegir modo; totales iguales; humo STA, capturas en claro y oscuro, y `audit-xaml.ps1` |
| **L6** | §5.6 | Filtro por estado en Ventas; Consola con ambos orígenes; ajuste en reportes; vendido sin facturar |
| **L7** | Verificación Release, `MANUAL_DE_USUARIO.md`, mapa y PR | Suite completa y prueba manual |

---

## 7. Riesgos

| Riesgo | Impacto | Mitigación |
| :--- | :---: | :--- |
| R-1: una terminal con la versión anterior encuentra un comprobante sin `id_venta` o factura una venta ya liquidada | Alto | Actualizar **todas** las terminales antes de la primera liquidación; indicarlo en las notas de la versión |
| R-2: el cambio de `FiscalService` rompe la factura por venta | Alto | L4 separa la refactorización, sin cambios de conducta, de la función nueva |
| R-3: la migración marca pendiente una venta que el cliente considera paga | Medio | El saldo no cambia. Probarla sobre una copia de la base real y revisar el listado con el comercio |
| R-4: se liquida por error | Medio | Resumen antes de confirmar. No hay anulación (§8) |

---

## 8. Fuera de Alcance

* Notas de crédito y de débito, y anulación de una liquidación.
* Elegir el modo de precio por venta o por artículo, o escribir un precio a mano.
* Intereses por mora y precios pactados guardados en la ficha del cliente.
* Pagar una parte de una venta (se registra como pago a cuenta).
* Varios medios de pago en una misma liquidación.

---

## 9. Preguntas de Defensa Anticipadas

1. ¿Por qué la liquidación es una raíz de agregado y no una venta nueva?
2. ¿Por qué se guardan el precio original y el aplicado, si el original ya está en la venta?
3. ¿Por qué el importe a cuenta se calcula y no se guarda?
4. ¿Qué es un *write skew* y por qué el índice único no alcanza para evitarlo?
5. ¿Por qué el descuento general se prorratea venta por venta?
6. ¿Qué pasa con el cobro si ARCA no responde?
7. ¿Por qué el sistema no sugiere un modo de precio?
