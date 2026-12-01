# Especificación de Requisitos de Software (ERS)

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Fecha:** Noviembre de 2026  
**Versión:** 3.6 (Clean Desktop Monolith con Cobranzas Multimedio, Recálculo Automático de Precios, Tablero Gerencial con Reportes Exportables, Presupuestos con Corrección Trazable y Listas de Artículos Reutilizables)

---

# Contenido {#contenido}

1. [Introducción](#1-introducción)
   - 1.1 [Propósito](#11-propósito)
   - 1.2 [Alcance del Producto](#12-alcance-del-producto)
   - 1.3 [Personal Involucrado](#13-personal-involucrado)
   - 1.4 [Definiciones, Acrónimos y Abreviaturas](#14-definiciones-acrónimos-y-abreviaturas)
2. [Descripción General](#2-descripción-general)
   - 2.1 [Perspectiva del Producto y Arquitectura del Sistema](#21-perspectiva-del-producto-y-arquitectura-del-sistema)
   - 2.2 [Funcionalidad del Producto (Módulos)](#22-funcionalidad-del-producto-módulos)
   - 2.3 [Características de los Usuarios](#23-características-de-los-usuarios)
   - 2.4 [Restricciones](#24-restricciones)
3. [Requisitos Específicos](#3-requisitos-específicos)
   - 3.1 [Requisitos Comunes de los Interfaces](#31-requisitos-comunes-de-los-interfaces)
     - 3.1.1 [Interfaces de Usuario (IU)](#311-interfaces-de-usuario-iu)
     - 3.1.2 [Interfaces de Software (IS)](#312-interfaces-de-software-is)
     - 3.1.3 [Interfaces de Comunicación (IC)](#313-interfaces-de-comunicación-ic)
   - 3.2 [Requisitos Funcionales (RF)](#32-requisitos-funcionales-rf)
   - 3.3 [Requisitos No Funcionales (RNF)](#33-requisitos-no-funcionales-rnf)
     - 3.3.1 [Requisitos de Rendimiento](#331-requisitos-de-rendimiento)
     - 3.3.2 [Seguridad](#332-seguridad)
     - 3.3.3 [Disponibilidad y Tolerancia a Fallos](#333-disponibilidad-y-tolerancia-a-fallos)
4. [Apéndice](#4-apéndice)
   - 4.1 [Diagrama Entidad-Relación (DER)](#41-diagrama-entidad-relación-der)
   - 4.2 [Matriz de Trazabilidad de Requisitos](#42-matriz-de-trazabilidad-de-requisitos)

---

# 1. Introducción {#1-introducción}

## 1.1. Propósito {#11-propósito}
El propósito del presente documento es especificar de manera formal y rigurosa los requisitos funcionales, no funcionales, reglas de negocio, interfaces y modelo de datos para el diseño y desarrollo del sistema **"Retail"**, una solución integral de gestión comercial, Punto de Venta (POS), facturación electrónica e inventario para librerías y comercios minoristas bajo los estándares **IEEE 830** e **ISO/IEC/IEEE 29148**.

## 1.2. Alcance del Producto {#12-alcance-del-producto}
El sistema **"Retail"** está diseñado como una **aplicación monolítica de escritorio limpia (Clean Desktop Monolith)** en Windows (.NET 8 / WPF / C# 12).

El producto unifica en un único proceso ejecutable la interfaz visual de mostrador, los servicios de orquestación de negocio y el acceso a datos sobre una base de datos relacional local (**Microsoft SQL Server Express**). Se integra en el entorno local con el **sidecar fiscal** (componente externo Node.js con `@arcasdk/core`, en `src/Retail.Sidecar`) para la obtención de CAE y emisión fiscal ante ARCA (AFIP), incorporando además gestión de clientes con cobranzas multimedio de cuentas corrientes, recálculo automático de precios por compras, presupuestador independiente y un tablero gerencial con reportes de ventas, rentabilidad e inventario exportables a Excel y PDF.

## 1.3. Personal Involucrado {#13-personal-involucrado}

| Nombre | Fernandez, Pablo |
| :---- | :---- |
| Email | pablofernandez.12@gmail.com |

| Nombre | Kruzolek, Lucas |
| :---- | :---- |
| Email | lucaskruzolek@gmail.com |

## 1.4. Definiciones, Acrónimos y Abreviaturas {#14-definiciones-acrónimos-y-abreviaturas}

* **Clean Desktop Monolith:** Arquitectura en la que todas las capas lógicas (UI, Dominio, Aplicación, Persistencia) se ejecutan en un mismo proceso de sistema operativo en la máquina de mostrador, conservando un estricto desacoplamiento lógico interno.
* **WPF / MVVM:** Windows Presentation Foundation con patrón Model-View-ViewModel (`CommunityToolkit.Mvvm`).
* **Presupuesto Comercial:** Propuesta temporal de precios con vigencia configurable (15 días por defecto, editable al emitir) que congela el precio pactado durante su validez y **no reserva ni descuenta stock físico**. Al expirar, pierde el congelamiento de precios sin bloqueo destructivo, permitiendo conciliar y actualizar importes a catálogo vigente al momento de cobrarlo.
* **Lista de Artículos:** Plantilla reutilizable del comercio con artículos y cantidades (por ejemplo, la lista de útiles de un grado de un colegio). No guarda precios: se valoriza con el precio de catálogo vigente cada vez que se imprime o se vende. No vence y puede venderse a cualquier cantidad de clientes, a diferencia del presupuesto, que congela el precio y se consume al cobrarse.
* **Cobranza de Cuenta Corriente:** Registro formal del pago de saldo deudor por parte de un cliente mediante múltiples medios de pago (efectivo, transferencia/QR, tarjeta), impactando en la caja del turno activo y emitiendo recibo oficial no fiscal.
* **Arqueo Ciego de Efectivo:** Procedimiento de control de caja donde el cajero declara únicamente el dinero físico en efectivo sin conocer el saldo teórico calculado por el sistema.
* **Cierre de Lote POS:** Conciliación externa del total recaudado por medios electrónicos (tarjetas de crédito/débito, QR) emitido por la terminal física de cobro adquirente (Posnet/Payway/MercadoPago).
* **Markup sobre Costo:** Porcentaje de recargo aplicado sobre el costo de reposición para calcular automáticamente el precio de venta sugerido: $\text{Precio} = \text{Costo} \times (1 + \frac{\text{Margen}}{100})$.
* **Índice Filtrado (Filtered Index):** Característica de base de datos que restringe la evaluación de unicidad exclusivamente a filas donde la columna no es nula (`[codigo_barras] IS NOT NULL`), permitiendo múltiples registros con valor `NULL` para productos artesanales o servicios.
* **Presentación de Venta:** Forma en que la tienda vende un producto (por ejemplo, pack x100 o unidad suelta). Cada presentación es un artículo propio, con su precio de venta, *markup* y stock independientes.
* **Artículo de Compra:** Presentación que la librería adquiere al distribuidor; es la única que se vincula con ítems de `CATALOGOS_PROVEEDORES` (uno o más, de distintos proveedores).
* **Fuente de Abastecimiento:** Ítem del catálogo de un proveedor vinculado a un artículo de compra. Un artículo puede tener varias; exactamente una puede ser la **fuente principal**, la única cuya planilla actualiza el costo de reposición del artículo.
* **Pedido a Proveedor:** Lista de artículos y cantidades que la librería solicita a un único distribuidor, con el costo pactado al armarla. Es una intención de compra: **no modifica el stock**. El stock y los costos se actualizan recién al registrar la compra (factura) que lo recibe.
* **Presentación Derivada:** Artículo que se obtiene abriendo un artículo de compra (su *origen*), que contiene una cantidad fija de unidades. No se vincula directamente al catálogo del proveedor.
* **Fraccionamiento:** Operación de inventario que abre unidades de un artículo de compra: descuenta del stock del origen y acredita al de su presentación derivada la cantidad equivalente en unidades.
* **Margen Bruto:** Diferencia entre el ingreso neto de lo vendido (precio menos descuento prorrateado) y su costo de reposición registrado al momento de la venta. Se expresa en pesos y como porcentaje del ingreso neto.
* **Prorrateo de Descuento:** Reparto del descuento global de una venta entre sus ítems en proporción al subtotal de cada uno: $\text{Descuento}_i = \text{Descuento} \times \frac{\text{Subtotal}_i}{\text{Subtotal}}$.
* **Valorización de Inventario:** Capital inmovilizado en góndola: $\sum \text{StockActual} \times \text{CostoReposicion}$.
* **Artículo sin Movimiento:** Artículo con stock disponible que no registra ventas en una cantidad configurable de días.
* **Rubro:** Agrupación de categorías; primer nivel de la clasificación de artículos (Rubro → Categoría).

---

# 2. Descripción General {#2-descripción-general}

## 2.1. Perspectiva del Producto y Arquitectura del Sistema {#21-perspectiva-del-producto-y-arquitectura-del-sistema}

```mermaid
graph TD
    subgraph "Proceso de Escritorio: Retail.App (WPF .NET 8)"
        subgraph "Capa de Presentación (UI / MVVM)"
            V["Vistas XAML y Diálogos\n(PosView, CajaView, ArticulosView, ClientesView)"]
            VM["ViewModels (CommunityToolkit.Mvvm)"]
            V <-->|"Data Binding & Commands"| VM
        end

        subgraph "Capa de Aplicación"
            SVC["Servicios de Aplicación\n(VentaService, PresupuestoService, ClienteService, CajaService)"]
            VAL["Validadores FluentValidation"]
            VM -->|"Invocación Directa C#"| SVC
            SVC --> VAL
        end

        subgraph "Capa de Dominio"
            DOM["Entidades del Negocio, Invariantes, Reglas\n(Articulo, Venta, Presupuesto, Cliente, CobranzaCliente, TurnoCaja)"]
            SVC --> DOM
        end

        subgraph "Capa de Infraestructura"
            EF["Entity Framework Core 8\n(RetailDbContext / Transacciones ACID)"]
            EXC["Lector de Planillas Excel / CSV\n(MiniExcel en Task.Run)"]
            ARC["Cliente HTTP Fiscal\n(IArcaClient hacia el sidecar local)"]
            SVC --> EF
            SVC --> EXC
            SVC --> ARC
        end
    end

    subgraph "Entorno Local (127.0.0.1)"
        DB[("Microsoft SQL Server Express\n(Motor Relacional Local)")]
        SDK["Sidecar Fiscal (Node.js, @arcasdk/core)\n(127.0.0.1:8085, lanzado por Retail)"]
    end

    subgraph "Servicios Externos"
        ARCA_SRV["Servidores Fiscales ARCA\n(Web Services Fiscales AFIP)"]
    end

    EF -->|"Conexión TDS Local"| DB
    ARC <-->|"HTTP / JSON"| SDK
    SDK <-->|"HTTPS / SOAP"| ARCA_SRV
```

---

## 2.2. Funcionalidad del Producto (Módulos) {#22-funcionalidad-del-producto-módulos}

### Módulo I: Catálogo e Inventario
* **Mantenimiento de Artículos (CRUD):** Código de barras (opcional o autogenerado, soportando múltiples `NULL` para productos artesanales y servicios), descripción, categoría, marca, costo de reposición, margen de ganancia (*Markup %*), precio de venta, stock actual y stock mínimo.
* **Administración de la Clasificación:** rubros, categorías y marcas definidos por el comercio (alta, renombrado y baja lógica bloqueada si están en uso).
* **Sugerencia de Clasificación:** categoría y marca sugeridas al incorporar artículos de un proveedor, siempre con confirmación del usuario.
* **Vinculación con Catálogos de Distribuidores:** Enlace de artículos propios con una o más listas de proveedores; la fuente principal actualiza automáticamente los costos.
* **Comparación de Costos entre Proveedores:** Vista de todas las fuentes de un artículo con su costo y la fecha de su lista.
* **Importador Masivo:** Procesamiento en segundo plano (`Task.Run`) de planillas Excel (.xlsx) o CSV leídas directamente de disco local con mapeo dinámico de columnas.
* **Presentaciones de Venta y Fraccionamiento:** Venta por unidad de productos adquiridos en packs, con stock independiente por presentación, costo derivado del pack y fraccionamiento explícito.

### Módulo II: Punto de Venta (POS) y Cobros Multimedio
* **Terminal de Ventas de Alta Velocidad:** Lectura de códigos de barra, búsqueda incremental por texto, teclado F1-F12 y cálculo de vuelto.
* **Cobros Multimedio:** Efectivo, tarjetas de débito/crédito, transferencias/QR y **Cuenta Corriente** (para clientes habilitados).
* **Asociación de Clientes:** Selección rápida de cliente para emisión de Factura A o Factura B identificada. Un cliente Responsable Inscripto debe tener CUIT; el cobro a un consumidor final anónimo se bloquea al alcanzar el tope configurable.

### Módulo III: Presupuestador Independiente
* **Emisión desde el Punto de Venta:** El ticket cargado en el POS se guarda como presupuesto en la entidad `PRESUPUESTOS`, con un título opcional de uso interno que lo identifica dentro del sistema (por ejemplo, "Oficina Estudio Pérez"; no figura en los documentos entregados al cliente), validez configurable (15 días por defecto) y congelamiento del precio unitario pactado (`precio_unitario_pactado`). **No afecta stock ni turno de caja**: se puede emitir con la caja cerrada. Se imprime en el ticket de mostrador y se exporta a PDF A4.
* **Recuperación y Conversión en POS:** Carga del presupuesto eligiéndolo entre los pendientes, buscado por número, título interno o cliente; no es necesario conocer su número. Si está dentro de su vigencia, respeta los precios pactados congelados. Si se encuentra vencido, detecta las variaciones frente a los precios actuales de `ARTICULOS` y despliega un diálogo de conciliación no bloqueante que actualiza a valores vigentes para continuar la venta. En ambos casos, audita disponibilidad física de stock ($\text{StockActual} \ge \text{CantidadPresupuestada}$). Al cobrarse, genera una nueva `VENTA` en el turno activo y marca el presupuesto como `CONVERTIDO` en la misma transacción.
* **Consulta, Confección y Corrección de Presupuestos:** Listado de los presupuestos emitidos, con filtros por vigencia y estado, reimpresión, exportación a PDF y anulación de los pendientes. Desde la misma pantalla se confecciona un presupuesto sin pasar por el mostrador, y se **corrige** uno pendiente: la corrección emite uno nuevo con los precios y la vigencia de ese día y deja el original como *Reemplazado*, de modo que cada documento entregado al cliente conserva su contenido.
* **Listas de Artículos Reutilizables:** Para el caso de muchos compradores de lo mismo (las listas de útiles escolares), el comercio guarda listas con nombre, artículos y cantidades, sin precio ni vencimiento (RF-30). Se crean desde el POS o desde su propia pantalla, se editan libremente, se imprimen y exportan a PDF con el precio del día, y se cargan en el POS tantas veces como haga falta: cada carga es una venta común a precio de catálogo.

### Módulo IV: Gestión de Clientes y Cobranzas de Cuentas Corrientes
* **Padrón de Clientes (ABM):** Registro de CUIT/DNI, Razón Social, Condición frente al IVA (Responsable Inscripto, Monotributo, Consumidor Final) y domicilio fiscal.
* **Cuentas Corrientes Comerciales:** Límite de crédito asignado y saldo deudor para compras a plazo.
* **Circuito de Cobranza Multimedio:** Diálogo modal dedicado para registrar pagos de saldos de clientes con Efectivo, Transferencia/QR o Tarjeta. Imputa la cancelación en la cuenta del cliente, ingresa los fondos en el turno activo de caja y emite comprobante oficial de recibo.

### Módulo V: Caja y Tesorería
* **Apertura de Turno:** Registro del fondo de cambio inicial.
* **Movimientos Varios:** Ingresos y retiros justificados en efectivo.
* **Arqueo Ciego de Efectivo:** El cajero declara únicamente el dinero físico contado en efectivo. El sistema calcula faltante/sobrante y provee un total informativo de cobros electrónicos para cotejar con el cierre de lote del POS físico.
* **Estado:** ✅ Implementado (Fases 1-4 completadas, fase 5 pendiente)

### Módulo VI: Facturación Fiscal Electrónica (ARCA)
* **Automatización Tributaria:** El tipo de comprobante depende de la condición fiscal del comercio (parametrizable por el Gerente: Responsable Inscripto o Monotributo) y de la del cliente: **Factura A**, **B** o **C**. El IVA se desglosa por el tratamiento de cada artículo (21 %, 10,5 % o exento).
* **Sidecar Fiscal:** Componente externo (Node.js con `@arcasdk/core`) que Retail lanza al iniciar y que le oculta el protocolo SOAP, la firma con certificado y el ticket de acceso de ARCA.
* **Contingencia y Consola de Reintentos:** La venta siempre se confirma primero. Si el sidecar no responde o no hay Internet, el comprobante queda pendiente o incierto con el motivo del fallo, se imprime un comprobante interno "No válido como factura" y el Gerente lo concilia o reintenta en lote desde la Consola Fiscal, sin emitir nunca dos veces.
* **Facturación Opcional y Posterior:** El cajero elige en el cobro si la venta se factura, con un valor sugerido según la política que configura el Gerente (de fábrica, facturar siempre). Una venta que quedó sin facturar puede facturarse después desde la pantalla de Ventas, incluso a nombre de otro cliente, y toda factura autorizada se descarga en PDF.

### Módulo VII: Gestión de Compras y Distribuidores
* **Pedidos a Proveedores:** Armado de pedidos desde el catálogo de distribuidores (un borrador por proveedor), emisión, cancelación y seguimiento hasta su recepción.
* **Registro de Compras:** Ingreso de comprobantes de distribuidores, cargados a mano o importados desde un pedido emitido y ajustados a la factura, con incremento automático de stock y **recálculo automático e inmediato del precio de venta sugerido** en base al markup configurado.

### Módulo VIII: Tablero Gerencial y Reportes
* **Tablero de Indicadores:** Vista de entrada con los indicadores clave del período (ventas, margen bruto, stock crítico, valorización) y su variación frente al período anterior.
* **Reportes Parametrizables:** Ventas por período, ranking de artículos, rentabilidad, stock crítico con valorización y artículos sin movimiento, filtrables por fechas, categoría, marca y cajero.
* **Exportación:** Cada reporte se exporta a Excel (.xlsx) para análisis y a PDF para impresión o archivo, con los filtros aplicados.

---

## 2.3. Características de los Usuarios {#23-características-de-los-usuarios}

| Rol de Usuario | Permisos Autorizados | Restricciones |
| :--- | :--- | :--- |
| **Cajero** | Acceso exclusivo al POS, cobros multimedio, búsqueda y alta rápida de clientes, emisión, consulta, reimpresión y anulación de presupuestos, cobranza de cuentas corrientes, apertura de turno y declaración del arqueo físico de efectivo. | No accede a costos de reposición, márgenes de ganancia, compras, importador masivo ni consola fiscal. |
| **Encargado** | ABM de artículos, importación masiva de planillas, comparación de costos y pedidos a proveedores, registro de compras y actualización automática de precios, apertura y cierre de caja, consulta de cuentas corrientes. | No puede administrar usuarios ni modificar configuraciones fiscales. |
| **Gerente** | Administración integral de usuarios y asignación de cualquier rol, consola de reintentos fiscales ARCA, datos fiscales del comercio (condición, CUIT y tope de consumidor final anónimo), punto de venta de cada terminal, tablero gerencial y reportes de ventas, rentabilidad e inventario con exportación (RF-24 a RF-26), límites de cuenta corriente, **backup manual y restauración de la base de datos (con reautenticación)**. | Máxima autoridad del sistema y responsable de los datos personales que almacena (Ley 25.326). Debe existir al menos uno activo. |
| **Administrador** *(opcional, delegado por el Gerente)* | Soporte técnico: alta, edición, baja y blanqueo de contraseña de Cajeros y Encargados; consulta del historial de backups y del estado del sistema. | No opera el POS ni la caja. Sin acceso a la consola fiscal ni a los reportes. No puede crear Gerentes ni Administradores, ni ejecutar backups manuales o restauraciones. El sistema puede operar sin ningún Administrador activo. |

**Reglas generales de cuentas:**
* Toda cuenta creada o cuya contraseña sea blanqueada por otro usuario deberá cambiar su contraseña en el primer inicio de sesión.
* Cada usuario puede registrar un **email de recuperación**, obligatorio para el rol Gerente. La recuperación de contraseña de un Gerente se realiza **exclusivamente por correo electrónico** (funcionalidad futura); mientras tanto, un Gerente que olvida su contraseña puede ser blanqueado desde la aplicación por otro Gerente. No existe recuperación local por herramienta de comandos: cualquier persona con acceso al equipo podría usarla para tomar la cuenta.

---

## 2.4. Restricciones {#24-restricciones}

* **Arquitectura Monolítica Limpia:** Desacoplamiento estricto de capas; las vistas en XAML no referencian `DbContext`.
* **WPF Dispatcher:** Ninguna operación pesada de base de datos, lectura de archivos o llamada HTTP al sidecar fiscal se ejecutará en el hilo de UI.
* **Criptografía de Contraseñas:** Hashing unidireccional seguro mediante BCrypt o PBKDF2.
* **Índice Filtrado para Artesanías:** La base de datos debe soportar múltiples productos con código de barras `NULL` sin infringir la unicidad de los códigos asignados.
* **Defensa en Profundidad en Base de Datos (CHECK Constraints):** El motor relacional (SQL Server) impone restricciones declarativas no eludibles para garantizar que precios, costos, subtotales, totales, márgenes y límites de crédito sean no negativos ($\ge 0$), que cantidades y montos imputados sean estrictamente positivos ($> 0$), y que el stock físico no pueda registrar valores negativos (`[stock_actual] >= 0 OR [es_servicio] = 1`), previniendo corrupción física ante accesos fuera de la aplicación.

---

# 3. Requisitos Específicos {#3-requisitos-específicos}

## 3.1. Requisitos Comunes de los Interfaces {#31-requisitos-comunes-de-los-interfaces}

### 3.1.1. Interfaces de Usuario (IU) {#311-interfaces-de-usuario-iu}

| ID | Nombre | Descripción |
| :--- | :--- | :--- |
| **IU-01** | **Autenticación** | Pantalla de inicio para ingreso de usuario y contraseña con controles `PasswordBox`. Valida credenciales e inicializa el contexto de sesión en memoria (`CurrentUserSession`). |
| **IU-02** | **Punto de Venta (POS)** | Pantalla de alta velocidad optimizada para teclado (F1-F12) y lector de barras. Permite seleccionar cliente (por defecto Consumidor Final), modal de cobro multimedio (efectivo con cálculo de vuelto, tarjetas, QR, cuenta corriente) con los checks **Imprimir ticket** y **Facturar** (este último visible solo con la facturación activa y con el valor sugerido por la política de facturación, RF-31), un desplegable **Guardar como ▾** (F3) con *Presupuesto* (título opcional y vigencia editable, sin requerir turno abierto; con un presupuesto cargado en el ticket emite un presupuesto nuevo e independiente, con los precios del catálogo de hoy y el título del cargado como sugerencia, y deja el cargado sin cambios) y *Lista* (nombre obligatorio; si el ticket vino de una lista, ofrece actualizarla o guardar una nueva, RF-30), y un desplegable **Cargar ▾** (F7) con *Presupuesto* (selector que lista solo los pendientes, con búsqueda por número, título interno o cliente y prefiltrado por el cliente del ticket cuando lo hay, con verificación de stock y alerta de precios) y *Lista* (selector con búsqueda por nombre; con el ticket no vacío permite reemplazarlo o agregar los artículos de la lista). |
| **IU-03** | **Turnos y Arqueo Ciego** | Formulario para ingresar el saldo inicial de caja. Al cierre, el cajero declara a ciegas únicamente el efectivo físico contado. Emite el acta comparando el saldo teórico de efectivo vs declarado y muestra el total informativo de operaciones electrónicas para conciliar con el cierre de lote POS. |
| **IU-04** | **Catálogo de Artículos** | ABM de artículos y servicios: descripción, código de barras (opcional/nulable para artesanías), categoría, marca, stock mínimo, markup %, **tratamiento de IVA** (21 % por defecto, 10,5 % o exento; deshabilitado en las presentaciones derivadas, que lo heredan del artículo de origen) y cálculo en tiempo real del precio de venta. Incluye el acceso a la administración de rubros, categorías y marcas y de los diccionarios de clasificación (términos, pares de palabras, alias, prefijos y equivalencias por proveedor), con la revisión de los pares propuestos a partir de los artículos confirmados (RF-27). Filtra por texto, **rubro** (que acota las categorías ofrecidas a las suyas: "Todas las categorías" pasa a significar todas las del rubro), categoría, marca, distribuidor y stock. Es la entrada principal para **reponer**: una fila por artículo con su proveedor y costo de la fuente principal, y, cuando tiene más de una fuente, un indicador "+n" junto a la principal en la columna Distribuidor que abre el formulario del artículo con sus fuentes (RF-28). Permite **agregar al pedido** un artículo (por fila) o una selección de artículos, combinable con los filtros de distribuidor y de stock crítico (RF-08, RF-29); los artículos sin proveedor vinculado no se pueden pedir. |
| **IU-05** | **Proveedores e Importador** | Asistente para abrir archivos locales (.xlsx / .csv) con mapeo visual de columnas y barra de progreso en segundo plano. Incluye explorador y curaduría de catálogos de distribuidores con filtros por estado (sin vincular / ya en tienda) y acciones de incorporación rápida (individual y en lote) o vinculación a artículos existentes. Al incorporar, muestra por cada artículo la categoría y la marca sugeridas (RF-27), con su motivo, para aceptarlas o corregirlas. El catálogo se puede clasificar completo (RF-27): el explorador muestra la categoría y la marca sugeridas de cada ítem y permite filtrar por ellas. Es la entrada para pedir **novedades**: permite **agregar al pedido** un ítem (por fila) o una selección de ítems (RF-29); si alguno no está en la tienda, ofrece incorporarlo primero con el modal de incorporación. Para un ítem vinculado con otras fuentes, un aviso abre el modal *Fuentes del artículo* (RF-28). La pantalla no muestra datos de stock: describe lo que ofrece el proveedor. Junto al selector de proveedor informa la fecha de su última planilla importada y su antigüedad, y la resalta como desactualizada si supera los 30 días. |
| **IU-06** | **Compras** | Registro de facturas de distribuidores con detalle de artículos, cantidades y costos unitarios, recalculando automáticamente los precios de venta de los artículos ingresados. Permite **importar un pedido emitido** del proveedor seleccionado y ajustar sus renglones a lo que trae la factura (RF-19, RF-29). |
| **IU-07** | **Consola Fiscal** | Panel exclusivo del Gerente que lista los comprobantes no autorizados (`PendienteDeEmision`, `Incierto` y `Rechazado`) con su estado, la venta, la fecha y el último motivo de error. Permite el **reintento en lote secuencial** (ordenado por talonario y número) con barra de progreso y cancelable, y la reimpresión de la factura que se autoriza desde la consola. Cada fila ofrece *Ver venta*, que abre la venta en la pantalla de Ventas (IU-15). Las ventas que se cobraron sin facturar no aparecen: no son un error. Incluye un indicador de salud del servicio fiscal. |
| **IU-08** | **Usuarios** | Panel para alta, baja lógica, asignación de roles (Cajero, Encargado, Gerente, Administrador), email de recuperación y blanqueo de contraseñas. El Administrador solo gestiona Cajeros y Encargados. |
| **IU-09** | **Clientes y Cuentas Corrientes** | Vista para gestión del padrón de clientes: CUIT/DNI, Razón Social, Condición IVA (un Responsable Inscripto debe identificarse con CUIT), domicilio, límite de crédito, consulta de saldo, botón **Consultar en ARCA** junto al número de documento (con un mensaje de estado: datos precargados, advertencia, no encontrado o ARCA no disponible) y botón modal para **Registrar Cobranza Multimedio** (efectivo, tarjeta, transferencia/QR) con emisión de recibo. |
| **IU-10** | **Respaldo y Restauración** | Panel gerencial con el historial de copias de seguridad (fecha, tipo, usuario, tamaño, estado), botón de **backup manual** y asistente de **restauración** con confirmación explícita, ambos previa reautenticación del Gerente. El Administrador accede en modo de solo lectura. |
| **IU-11** | **Tablero Gerencial y Reportes** | Panel exclusivo del Gerente con tarjetas de indicadores y su variación frente al período anterior, gráficos de evolución de ventas y de rentabilidad por categoría, selector de reporte, panel de filtros (rango de fechas, agrupación, categoría, marca, cajero según el reporte), grilla de resultados y acciones **Exportar a Excel** y **Exportar a PDF**. La consulta y la exportación se ejecutan en segundo plano con indicador de progreso. |
| **IU-12** | **Pedidos a Proveedores** | Bandeja de pedidos con filtros por estado (borrador, emitido, recibido, cancelado) y proveedor, fecha, cantidad de productos y total estimado. Panel de detalle con los renglones. En un borrador permite editar cantidades, quitar renglones, emitir y cancelar; en un pedido emitido, cancelar con motivo; en uno recibido, **volver a pedir los faltantes**. |
| **IU-13** | **Presupuestos** | Listado de los presupuestos emitidos: número, título, fecha de emisión, vencimiento, cliente, total y estado. Búsqueda por número, título o cliente y filtro por vigencia y estado (vigentes, vencidos, convertidos, anulados, reemplazados). Acción **Nuevo presupuesto**, que abre un formulario con título interno, cliente, buscador de artículos, cantidades, descuento, vigencia y total; también se confecciona desde el POS (IU-02). Por fila: ver detalle (con el título interno editable), reimprimir el ticket, exportar a PDF, y, en un presupuesto pendiente, **corregir** (el mismo formulario precargado con los precios del día, que emite uno nuevo y deja el original como *Reemplazado por N.º X*) y anular. |
| **IU-14** | **Listas** | Pestaña de la sección Ventas con el listado paginado de las listas de artículos activas: nombre, cantidad de artículos, total estimado con el precio de hoy, cantidad de ventas que partieron de la lista y fecha de modificación. Búsqueda por nombre y acción **Nueva lista**. Por fila: editar (renombrar, agregar artículos con un buscador, cambiar cantidades y quitar renglones, con el total de hoy en vivo y los artículos dados de baja marcados), imprimir el ticket, exportar a PDF y dar de baja con confirmación. |
| **IU-15** | **Ventas** | Pestaña de la sección Ventas con el listado paginado de las ventas: número, fecha y hora, cliente, total, medios de pago y **estado fiscal** (*No facturada*, *Pendiente*, *Incierta*, *Rechazada* o el tipo y número de la factura autorizada). El Cajero ve solo las ventas del turno abierto en su terminal; el Gerente filtra por rango de fechas, turno, estado fiscal y cliente, y busca por número de venta. Por fila: **Facturar esta venta** (si no está facturada y la facturación está activa, con la opción de elegir otro cliente como receptor), **Descargar factura (PDF)** (si está autorizada), reimprimir el ticket y ver la venta en la Consola Fiscal cuando su comprobante falló. Se abre también desde Caja y turnos (*Ver ventas del turno*) y desde la Consola Fiscal (*Ver venta*). |

---

### 3.1.2. Interfaces de Software (IS) {#312-interfaces-de-software-is}

| ID | Nombre | Descripción |
| :--- | :--- | :--- |
| **IS-01** | **Servicios de Aplicación C#** | Contratos de interfaz tipados expuestos a los ViewModels (`IVentaService`, `IPresupuestoService`, `IClienteService`, `ICajaService`, `IInventarioService`, `ICompraService`, `IPedidoService`, `IFiscalService`, `IAuthService`, `IBackupService`, `IReporteService`). |
| **IS-02** | **Acceso a Datos EF Core 8** | Interfaz `IRetailDbContext` e `IUnitOfWork` que coordina transacciones ACID en Microsoft SQL Server. |
| **IS-03** | **Servicio Fiscal (Sidecar)** | Cliente HTTP tipado (`IArcaClient`) hacia el sidecar fiscal en `http://127.0.0.1:8085`, con cinco operaciones: salud, último número autorizado, facturar (con número explícito, elegido por Retail), consultar comprobante y consultar el padrón (constancia de inscripción). Aplica un timeout por solicitud y un presupuesto de tiempo total por emisión (12 s por defecto). Retail lanza el sidecar al iniciar; con `UseMockArca` usa un cliente simulado. |
| **IS-04** | **Herramienta de Comandos `Retail.Cli`** | Ejecutable de consola que reutiliza los servicios de aplicación para administrar la base fuera de la interfaz gráfica: `migrar` (con backup previo), `inicializar` (primer Gerente), `datos-demo`, `historial-demo`, `backup`, `restaurar` y `estado`. Ningún comando otorga acceso a una cuenta existente. Invocable por el Programador de tareas de Windows mediante scripts PowerShell. |
| **IS-05** | **Generación de Documentos Exportables** | Componentes de infraestructura que escriben los reportes en archivos locales elegidos por el usuario: libros Excel (.xlsx) mediante `MiniExcel` y documentos PDF mediante una biblioteca de composición de PDF, con los gráficos renderizados fuera de pantalla. La misma biblioteca compone el PDF A4 de los presupuestos (RF-11). La capa de Aplicación entrega los datos del reporte o del presupuesto y desconoce el formato de salida. |

---

### 3.1.3. Interfaces de Comunicación (IC) {#313-interfaces-de-comunicación-ic}

| ID | Nombre | Descripción |
| :--- | :--- | :--- |
| **IC-01** | **Comunicación en Memoria** | Llamadas asíncronas C# (`async/await`) en el mismo proceso de sistema operativo. |
| **IC-02** | **Conexión TDS Local** | Conexión local a SQL Server Express (instancia `.\SQLEXPRESS`) vía memoria compartida o `127.0.0.1:1433`. |

---

## 3.2. Requisitos Funcionales (RF) {#32-requisitos-funcionales-rf}

| ID | Nombre | Descripción |
| :--- | :--- | :--- |
| **RF-01** | **Autenticación y Sesión** | El sistema debe validar usuario y contraseña contra el hash BCrypt/PBKDF2 en la base local, inicializando el contexto de usuario en memoria con sus permisos asignados. |
| **RF-02** | **Gestión de Sesión Local** | El sistema debe permitir el cambio rápido de usuario o cierre de sesión desde la ventana principal sin reiniciar la aplicación. |
| **RF-03** | **Administración de Usuarios** | El sistema debe permitir al Gerente crear, modificar, aplicar baja lógica y restablecer contraseñas de usuarios, asignando roles (Cajero, Encargado, Gerente, Administrador). El Administrador puede realizar las mismas operaciones solo sobre Cajeros y Encargados. Toda cuenta creada o blanqueada por otro usuario queda marcada para cambio obligatorio de contraseña en su próximo inicio de sesión. El email de recuperación es obligatorio para el rol Gerente. Solo un Gerente desbloquea una cuenta de Administrador bloqueada (RF-22). |
| **RF-04** | **Mantenimiento de Artículos y de su Clasificación** | Registro y modificación de artículos propios y servicios (fotocopias, anillados), requiriendo: descripción, código de barras (opcional/nulable, admitiendo múltiples productos artesanales con `NULL` mediante índice filtrado), categoría, marca (opcional), stock actual, stock mínimo, precio de venta y **tratamiento de IVA** (21 % por defecto, 10,5 % o exento; una presentación derivada lo hereda de su artículo de origen). La clasificación se define en dos niveles, **Rubro → Categoría**: el artículo se asigna a una categoría, nunca a un rubro, y su rubro se deriva a través de ella; no existen más niveles. Un artículo sin marca (`IdMarca` nulo) es válido y se informa como "Sin marca". El sistema permite administrar, desde el catálogo de artículos, los **rubros**, las **categorías** (cada una pertenece a un único rubro) y las **marcas**: alta, renombrado, listado con filtro de texto y cantidad de artículos de cada ítem, y baja lógica. El nombre de un rubro, categoría o marca es obligatorio, de hasta 100 caracteres, y **único entre los registros activos**, sin distinguir mayúsculas ni acentos. Renombrar es libre, porque todo se referencia por identificador. La baja lógica se **bloquea** si el rubro tiene categorías activas, o si la categoría o la marca tienen artículos asignados (incluidos los dados de baja, para preservar los reportes históricos). Pueden administrar la clasificación el Gerente y el Encargado; el Cajero no, y la restricción se valida en la capa de aplicación y no solo en la interfaz. |
| **RF-05** | **Vinculación con Catálogos y Curaduría** | Enlace opcional de un artículo propio a uno o más registros de `CATALOGOS_PROVEEDORES` (sus *fuentes de abastecimiento*, normalmente de distintos proveedores), con un *Markup %*. Exactamente una de las fuentes de un artículo vinculado puede ser la **fuente principal**, elegida por el usuario: solo al actualizarse su costo mediante planillas se recalcula automáticamente el precio de venta sugerido. Las demás fuentes sirven para comparar costos (RF-28) y para pedir (RF-29). Si se desvincula la fuente principal, el artículo queda sin principal hasta que el usuario elija otra. El sistema no verifica que las fuentes de un artículo se vendan en la misma unidad: es una decisión del usuario. Permite incorporar nuevos artículos a la tienda directamente desde el catálogo del proveedor (individualmente o en lote) o asociar ítems del proveedor a artículos propios preexistentes (con sugerencia automática por coincidencia de código de barras). Cada ítem del catálogo se vincula, como máximo, a un único artículo de compra; al actualizarse el costo de la fuente principal, el nuevo valor se propaga también a las presentaciones derivadas de ese artículo (RF-21). La clasificación sugerida al incorporar se rige por RF-27. |
| **RF-06** | **Baja Lógica de Artículos** | Aplicar borrado lógico (`deleted_at IS NOT NULL`) para ocultar artículos en el POS conservando intacto su historial. |
| **RF-07** | **Importación Masiva en Segundo Plano** | Carga de archivos locales Excel (.xlsx) o CSV mapeando columnas de distribuidor (Código, Descripción, Costo y, opcionalmente, rubro, categoría y marca del proveedor, que se conservan como texto del proveedor) sin congelar la UI mediante `MiniExcel` (`Task.Run`). La ingesta alimenta la base de referencia `CATALOGOS_PROVEEDORES` (evitando sobrecargar el inventario propio), actualiza atómicamente los costos y precios de los artículos de los que el ítem es fuente principal (RF-05), y deja disponibles los registros restantes para su incorporación selectiva. |
| **RF-08** | **Alertas de Stock Mínimo** | Disparar advertencias visuales en catálogo y panel del Encargado cuando $\text{StockActual} \le \text{StockMinimo}$. |
| **RF-09** | **Ventas y Cobros Multimedio** | Registrar ventas ágiles en mostrador permitiendo asociar un cliente (Consumidor Final por defecto) y cobrar mediante efectivo, tarjetas, transferencias o Cuenta Corriente (si el cliente está habilitado y tiene saldo disponible). |
| **RF-10** | **Descuento Atómico de Stock** | Al confirmarse el cobro, el sistema debe descontar de forma síncrona el stock de los artículos vendidos dentro de una transacción ACID local. Cada presentación descuenta su propio stock. Si el stock de una presentación derivada no alcanza para la venta, el POS ofrece fraccionar su artículo de origen (RF-21), sin ejecutarlo de forma automática. |
| **RF-11** | **Emisión de Presupuestos Independientes** | Guardar el ticket del POS como cotización en la entidad `PRESUPUESTOS`, o confeccionarla desde la pantalla de Presupuestos (IU-13) con un buscador de artículos, con un **título opcional de uso interno** de hasta 100 caracteres (se muestra y se busca solo dentro del sistema: no se imprime en el ticket ni se incluye en el PDF), el cliente del ticket (Consumidor Final por defecto), el descuento y una vigencia de 1 a 90 días (15 por defecto, editable al emitir), válida hasta el último día inclusive. Los precios unitarios son los vigentes del catálogo al emitir y se congelan como `precio_unitario_pactado` en `DETALLE_PRESUPUESTOS`, junto con la descripción del artículo. **No descuenta stock ni afecta la caja**, por lo que no requiere turno abierto. El contenido de un presupuesto emitido no se modifica, porque es un documento entregado al cliente. Mientras esté pendiente se puede anular, o **corregir**: la corrección emite, en una única transacción, un presupuesto nuevo precargado, con los precios del catálogo de ese día y una vigencia que empieza ese día, y deja el original en estado *Reemplazado* con la referencia al nuevo. Un presupuesto se reemplaza una sola vez y no puede reemplazarse si otra terminal lo cobró al mismo tiempo. El título interno sí puede cambiarse en cualquier momento, porque no figura en ningún documento entregado. Se imprime en el ticket de mostrador y se exporta a PDF A4 con los datos del comercio, el número, las fechas de emisión y validez, los renglones, los totales y la leyenda "Documento no válido como factura". |
| **RF-12** | **Conversión de Presupuesto a Venta y Conciliación Adaptativa** | Recuperar en el POS un presupuesto pendiente, eligiéndolo de una lista con búsqueda por número, título interno o cliente (prefiltrada por el cliente del ticket). Si está vigente, cobra los precios pactados (aunque el catálogo haya bajado); si venció, no bloquea la operación: muestra las diferencias contra el catálogo y, al confirmar el cajero, cobra todos los renglones a precio vigente. En ambos casos audita stock físico ($\text{StockActual} \ge \text{CantidadPresupuestada}$) y los artículos dados de baja. El cajero puede quitar renglones, reducir cantidades y agregar artículos nuevos a precio de catálogo; con el presupuesto vigente, un artículo presupuestado no puede superar la cantidad presupuestada. Al confirmarse el cobro, registra la nueva venta en el turno activo y marca el presupuesto como `CONVERTIDO` **en la misma transacción**; un presupuesto genera como máximo una venta. El cliente de la venta es el del ticket, que se precarga con el del presupuesto y el cajero puede cambiar. Si el presupuesto está vigente, fue emitido para un cliente concreto y se cobra a otro (incluido Consumidor Final), el sistema pide confirmación antes de cobrar, porque el otro cliente recibe los precios pactados y el presupuesto se consume. |
| **RF-13** | **Apertura de Turno de Caja** | Exigir al cajero ingresar el saldo inicial de efectivo en `TURNOS_CAJA` antes de habilitar cobros en el POS. |
| **RF-14** | **Movimientos Varios de Caja** | Registrar ingresos y retiros justificados de efectivo durante el turno (`MOVIMIENTOS_CAJA`). |
| **RF-15** | **Arqueo Ciego de Efectivo y Cierre** | Al cerrar turno, el cajero declara a ciegas únicamente el efectivo físico contado. El sistema calcula la diferencia ($\text{declarado} - \text{teórico}$) y exhibe el total de operaciones electrónicas para cotejar con el cierre de lote del POS físico. El turno es de un cajero en una terminal: un cambio de cajero exige cerrarlo. Si el cajero sale sin cerrarlo (o la PC se apaga), el turno queda en pausa y solo ese cajero puede retomarlo; un Gerente puede cerrarlo con arqueo ciego, también desde otra terminal. |
| **RF-16** | **Emisión Fiscal ARCA** | Emitir el comprobante de cada venta que se elige facturar (RF-31) a través del sidecar fiscal. El tipo depende de la condición fiscal del comercio, parametrizable por el Gerente (Responsable Inscripto o Monotributo), y de la del cliente: un comercio Monotributo emite **Factura C**; un Responsable Inscripto emite **Factura A** si el cliente es Responsable Inscripto y **Factura B** en cualquier otro caso. El IVA se desglosa según el tratamiento de cada artículo (21 %, 10,5 % o exento), con el descuento prorrateado. Cada terminal tiene su **punto de venta**, asignado por el Gerente, y una terminal sin él no puede cobrar. Retail reserva y guarda el número de comprobante antes de pedir el CAE. Un consumidor final anónimo no puede alcanzar un tope configurable por el Gerente (por defecto $10.000.000): el cobro se bloquea hasta identificar al cliente. Un cliente Responsable Inscripto requiere CUIT. El ticket fiscal incluye tipo y número, CAE y vencimiento, QR (RG 4892) y, en la Factura B, el IVA contenido (Ley 27.743). |
| **RF-17** | **Contingencia Fiscal Resiliente** | La venta siempre se confirma primero (descuenta stock y registra la caja) y la emisión ocurre a continuación, dentro de un presupuesto de tiempo. Estados del comprobante: `PendienteDeEmision` (sin número: es seguro que no se emitió), `Incierto` (con número reservado: no se sabe si ARCA lo autorizó), `Autorizado` y `Rechazado` (ARCA dijo que no; el número se libera). Ante un resultado incierto se **concilia consultando el número** antes de reintentar, de modo que nunca se emite dos veces la misma venta. Si no hay CAE, se guardan el último motivo de error y la cantidad de intentos, y se imprime un comprobante interno "No válido como factura". |
| **RF-18** | **Consola de Reintentos Fiscales** | Panel exclusivo para el Gerente que lista los comprobantes no autorizados con su estado y motivo, y permite reintentar su emisión en lote de forma secuencial por talonario y número, con progreso y cancelación. Permite reimprimir la factura que se autoriza desde la consola; cualquier otra factura autorizada se reimprime o descarga desde la pantalla de Ventas (RF-32, RF-33). No se pueden cambiar la condición fiscal ni el CUIT del comercio mientras haya comprobantes sin autorizar. |
| **RF-19** | **Registro de Compras y Recálculo Automático de Precios** | Registro de facturas de distribuidores incrementando el stock físico y actualizando el costo de reposición. **Requisito de negocio fundamental:** Si el costo unitario de compra se incrementa, el sistema recalculará automáticamente el `precio_venta` según la fórmula $\text{CostoReposicion} \times (1 + \frac{\text{Markup}}{100})$. El stock ingresado incrementa el artículo de compra; las presentaciones derivadas reciben unidades exclusivamente mediante fraccionamiento (RF-21). La actualización del costo se aplica sea o no el proveedor la fuente principal del artículo. Un mismo comprobante (proveedor, tipo y número) no puede registrarse dos veces, ni un artículo repetirse en dos renglones. La compra puede **originarse en un pedido emitido** del mismo proveedor (RF-29): sus renglones se precargan con las cantidades y los costos pactados, y el usuario los ajusta libremente a lo que trae la factura, que es el único respaldo del stock ingresado. La compra conserva su pedido de origen, y el pedido pasa a *Recibido* en la misma transacción ACID en que se registra la compra. |
| **RF-20** | **Gestión Integral de Clientes y Cobranza Multimedio** | ABM de clientes con CUIT/DNI, Razón Social, Condición IVA, límite de crédito comercial y registro de cobranzas de cuentas corrientes (`COBRANZAS_CLIENTES`) admitiendo pagos en efectivo (suman a la gaveta de caja) o electrónicos (transferencia/tarjeta), reduciendo la deuda y emitiendo recibo de pago. |
| **RF-21** | **Presentaciones de Venta y Fraccionamiento** | Permitir definir una presentación derivada de un artículo de compra indicando las unidades que contiene cada origen (entero ≥ 1). Cada derivado tiene un único origen y la derivación es de un solo nivel: un derivado no puede ser origen de otro ni vincularse a un catálogo de proveedor. El costo de reposición del derivado es $\frac{\text{Costo del origen}}{\text{Unidades por origen}}$, redondeado a 2 decimales, y se recalcula cada vez que cambia el costo del origen (planilla o compra), aplicando el *markup* propio de cada presentación. Fraccionar $n$ unidades del origen resta $n$ de su stock y suma $n \times \text{Unidades por origen}$ al derivado en una única transacción ACID; la operación se rechaza si el origen no tiene stock suficiente. |
| **RF-22** | **Respaldo y Restauración de la Base de Datos** | El sistema debe generar copias completas de la base (`.bak`) de forma manual, por decisión del Gerente o del Administrador previa reautenticación, y de forma automática y periódica. Cada operación queda registrada en la entidad `REGISTROS_BACKUP` con fecha, tipo (manual, automático, previo a restauración, previo a migración), usuario responsable, archivo, tamaño, hash SHA-256 y estado. Toda copia se verifica (`CHECKSUM` + `VERIFYONLY`). La restauración la ejecuta un Gerente con su contraseña, o un Administrador que reingresa su propia contraseña y cuenta con la autorización de un Gerente que ingresa su usuario y contraseña en ese momento (control dual); el registro conserva a ambos. Genera antes una copia de seguridad del estado actual, conserva el historial de respaldos y advierte sobre la conciliación de numeración fiscal con ARCA. Muestra al Gerente y al Administrador el historial de restauraciones, con quién las ejecutó y quién las autorizó. Tras tres autorizaciones fallidas consecutivas, la cuenta del Administrador queda bloqueada hasta que un Gerente la desbloquee. |
| **RF-23** | **Administración de la Base por Comandos** | La actualización del esquema (migraciones), la creación del primer Gerente (solo si no existe ninguno), la carga opcional de datos de demostración, la carga de la taxonomía semilla y de los diccionarios de clasificación (RF-27), los respaldos automáticos fuera de horario y la restauración ante desastres se ejecutan con una herramienta de línea de comandos independiente de la interfaz gráfica. Al iniciar, la aplicación verifica que el esquema esté al día y que exista al menos un Gerente; si no, bloquea el acceso con un mensaje accionable. |
| **RF-24** | **Tablero Gerencial de Indicadores** | Exclusivo del Gerente. Muestra para el período elegido (por defecto, el mes en curso): total vendido, cantidad de ventas, margen bruto en pesos y en porcentaje, y la variación porcentual de cada uno frente a un período de comparación **calendario**: si el rango está dentro de un solo mes y empieza el día 1, el mismo tramo del mes anterior (el mes completo si el rango termina el último día del mes); si empieza el 1 de enero y abarca más de un mes del mismo año, el mismo tramo del año anterior; en cualquier otro caso, el período inmediatamente anterior de igual duración. La pantalla informa las fechas del período de comparación. Además, la cantidad de artículos con stock bajo mínimo (RF-08) y la valorización actual del inventario. Incluye un gráfico de evolución de ventas y uno de margen bruto por categoría. Los períodos se interpretan en la hora local del comercio (las ventas se registran en UTC). Si el período anterior no tiene ventas, la variación se informa como no disponible en lugar de calcularse. |
| **RF-25** | **Reportes Gerenciales Parametrizables** | Exclusivo del Gerente. Consideran solo ventas sin baja lógica. (a) **Ventas por período:** total, cantidad de ventas, descuentos y el desglose del total por medio de pago (efectivo, tarjeta de débito, tarjeta de crédito, transferencia/QR y cuenta corriente), agrupados por día, semana o mes; filtros: rango de fechas y cajero. La suma de los medios de pago de cada período coincide con su total, porque los pagos de una venta cubren exactamente su importe (RF-09). (b) **Ranking de artículos:** los N más y menos vendidos (10 por defecto), por unidades o por importe; filtros: rango, categoría y marca. (c) **Rentabilidad:** ingreso neto, costo y margen bruto ($ y %) agrupados por categoría, marca o artículo; filtros: rango, categoría y marca. El margen de cada ítem es $(\text{SubtotalItem} - \text{Descuento prorrateado}) - \text{CostoUnitario} \times \text{Cantidad}$. Para que el margen histórico no cambie con las actualizaciones de precios (RF-07, RF-19), cada ítem vendido conserva el costo de reposición vigente al momento de la venta (`costo_unitario` en `DETALLE_VENTAS`), igual que conserva su precio. (d) **Stock crítico y valorización:** artículos con $\text{StockActual} \le \text{StockMinimo}$, su faltante y la valorización del inventario a costo de reposición y a precio de venta; filtros: categoría y marca. (e) **Artículos sin movimiento:** artículos con stock mayor a cero sin ventas en los últimos N días (90 por defecto), con su última fecha de venta y el capital inmovilizado. Los reportes (d) y (e) excluyen los servicios. Los filtros se validan: fecha desde ≤ fecha hasta, fecha hasta no posterior a hoy, fecha desde no anterior a la primera venta registrada (sin ventas, el primer día del mes en curso) y N positivo. Para acotar el volumen de resultados sin paginar datos ya agregados, el rango tiene un largo máximo: 366 días al agrupar por día, 5 años por semana y 10 años por mes o en los demás reportes con período. Los importes se redondean a 2 decimales con el criterio monetario único del sistema. |
| **RF-26** | **Exportación de Reportes** | El Gerente puede exportar el tablero y cada reporte a Excel (.xlsx) y a PDF con exactamente los datos y filtros visibles en pantalla. Todo archivo incluye un encabezado con el nombre del reporte, los filtros aplicados, la fecha y hora de generación y el usuario que lo generó. En Excel, los importes y cantidades se escriben como valores numéricos (no como texto) para poder operar con ellos; el PDF incluye las tablas y los gráficos del reporte en formato A4 apto para impresión. El usuario elige la ubicación con el diálogo de guardado del sistema operativo, con un nombre sugerido `Reporte-<tipo>-<desde>-<hasta>`. Si el archivo no puede escribirse (por ejemplo, porque está abierto en otra aplicación), el sistema informa el motivo y permite reintentar sin perder el reporte generado. |
| **RF-27** | **Sugerencia de Clasificación** | Al incorporar artículos del catálogo de un proveedor, el sistema sugiere para cada uno una categoría y una marca a partir de la descripción y del código de barras, aplicando diccionarios de clasificación administrables (términos, pares de palabras, marcas, alias, prefijos y equivalencias por proveedor), e indica el motivo de cada sugerencia. Cuando ninguna regla aplica, el sistema no sugiere. Las mismas reglas pueden clasificar el catálogo completo de un proveedor, a pedido del usuario o al reimportar su planilla si el proveedor lo tiene activado, para filtrarlo por las categorías y marcas del comercio sin incorporar sus artículos; esa clasificación del catálogo se guarda como sugerencia, distingue los ítems pendientes de los que no tienen categoría, vuelve a pendiente cuando cambian los datos del ítem y no crea reglas nuevas. Ninguna sugerencia se aplica a un artículo sin confirmación del usuario. A partir de los artículos confirmados, el sistema propone reglas nuevas, que se aplican solo después de que el usuario las aprueba. Funciona sin conexión a Internet. |
| **RF-28** | **Comparación de Costos entre Proveedores** | Para un artículo con varias fuentes de abastecimiento (RF-05), el sistema muestra cada fuente con su proveedor, código, descripción del proveedor, costo de reposición y fecha de actualización de la lista, ordenadas por costo, e indica cuál es la fuente principal. La comparación se muestra en la sección *Fuentes* del formulario de artículo (IU-04), que se abre desde el Catálogo de Artículos y desde el importador (IU-05); ahí se agregan y quitan fuentes y se elige la principal, y los cambios se aplican juntos al guardar el artículo. El pedido a una fuente elegida se hace desde el modal de pedido, que permite elegir la fuente de cada renglón (RF-29). |
| **RF-29** | **Pedidos a Proveedores** | El usuario arma pedidos agregando ítems del catálogo de un proveedor con una cantidad, de a uno o en lote, desde el Catálogo de Artículos (con la fuente principal de cada artículo, o la fuente que elija entre las suyas) o desde el importador. El destino de cada renglón no se elige: es el borrador del proveedor de su fuente, y la pantalla lo informa antes de confirmar. Un lote se guarda en una única transacción. Cada proveedor tiene como máximo un pedido en *Borrador*, que se crea al agregarle el primer ítem; si el ítem ya está en el pedido, se suma la cantidad. Solo pueden pedirse ítems vinculados a un artículo de compra: un ítem sin vincular se incorpora antes (RF-05). Cada renglón conserva el código, la descripción y el costo del proveedor al momento de agregarlo (costo pactado). Ciclo de vida: *Borrador* → *Emitido* → *Recibido*, y *Borrador* o *Emitido* → *Cancelado* (con motivo obligatorio); los renglones solo se modifican en *Borrador* y un pedido sin renglones no se emite. Un pedido pasa a *Recibido* exclusivamente al registrarse la compra que lo importa (RF-19); un pedido es recibido por una única compra. El pedido **no modifica el stock**. Para un pedido recibido, el usuario puede **volver a pedir los faltantes**: la diferencia entre lo pedido y lo comprado se agrega al borrador del proveedor con el costo vigente de su catálogo. |
| **RF-30** | **Listas de Artículos** | Los operadores (Cajero y Gerente) guardan listas reutilizables con un **nombre** obligatorio de hasta 100 caracteres, único entre las listas activas sin distinguir mayúsculas ni tildes, y al menos un renglón de artículo y cantidad (entero ≥ 1); un artículo repetido se agrupa sumando cantidades. La lista **no guarda precios ni vence**: el precio es siempre el de catálogo al momento de imprimir o vender, por lo que las actualizaciones de precios (RF-07, RF-19) se reflejan sin intervención del usuario. Se crea desde el POS (*Guardar como → Lista*) o desde su pantalla (IU-14), donde también se edita, y puede corregirse desde el POS reemplazando sus renglones por los del ticket. Si otro usuario la modificó mientras se editaba, el guardado se rechaza en lugar de pisar sus cambios. Cargarla en el POS genera renglones a precio de catálogo: con el ticket no vacío, el usuario elige reemplazarlo o agregar los artículos (sumando cantidades), salvo que el ticket provenga de un presupuesto, en cuyo caso solo puede reemplazarlo. Los artículos dados de baja se omiten con un aviso. La venta resultante es una venta común (sin tope de cantidad ni precio pactado) que conserva la **primera** lista cargada como referencia (`id_lista_origen`), con la que el listado cuenta cuántas ventas partieron de cada lista; la lista no se consume y admite usos ilimitados. Se imprime en el ticket y se exporta a PDF A4 con su nombre, los renglones y el total del día, la leyenda "Precios al dd/mm/aaaa, sujetos a modificación" y "Documento no válido como factura". La baja es lógica y las ventas pasadas conservan su referencia. |
| **RF-31** | **Facturación Opcional por Venta** | Con la facturación activa, el cajero elige en el cobro si la venta se factura (check **Facturar**). El valor inicial del check lo sugiere la **política de facturación** que configura el Gerente: *Facturar siempre* (valor de fábrica) o *Según el medio de pago*, que lo deja desmarcado solo si todos los pagos son en efectivo o por transferencia. Si el cliente es Responsable Inscripto, el check se sugiere siempre marcado. El check es una sugerencia: si el cajero lo cambia, cambiar después el medio de pago no lo vuelve a calcular. Una venta que no se factura se registra sin comprobante fiscal, sin validar punto de venta, tope de Consumidor Final ni CUIT del receptor, y sin comunicarse con ARCA. El check **Imprimir ticket** decide si se imprime el ticket de la venta. |
| **RF-32** | **Facturación Posterior de una Venta** | Una venta sin comprobante fiscal, con importe mayor que cero y con la facturación activa, puede facturarse después desde la pantalla de Ventas (IU-15). El usuario puede elegir otro cliente como **receptor** de la factura, salvo que la venta tenga un pago en cuenta corriente, en cuyo caso el receptor es siempre el cliente de la venta; la venta conserva su cliente original. Valen contra el receptor las reglas de RF-16 (tope de Consumidor Final anónimo y CUIT del Responsable Inscripto). La factura lleva la fecha del día en que se emite y el punto de venta de la terminal desde la que se factura, y sigue el mismo camino de emisión, contingencia y reintento que el cobro (RF-17, RF-18). Una venta se factura una sola vez, aunque dos terminales lo intenten a la vez. El Cajero solo factura ventas del turno abierto en su terminal; el Gerente, cualquier venta. |
| **RF-33** | **Factura en PDF** | Toda factura autorizada se descarga en PDF A4 desde la pantalla de Ventas, con los datos que exige la RG 1415: letra y código del comprobante, copia *Original*, datos del emisor (razón social, domicilio comercial, condición frente al IVA, CUIT, Ingresos Brutos e inicio de actividades), punto de venta, número y fecha, datos del receptor, renglones, totales y CAE con su vencimiento y el código QR (RG 4892). La Factura A discrimina neto gravado, IVA por alícuota y exento; la B informa el IVA contenido (Ley 27.743); la C, el total. Los datos del emisor los carga el Gerente en Ajustes: no son necesarios para emitir, pero sí para descargar el PDF. |
| **RF-34** | **Consulta del Padrón de ARCA** | En el alta y la modificación de un cliente (IU-09), con tipo de documento CUIT y un CUIT válido (dígito verificador), y con la facturación activa (CUIT del comercio cargado), el usuario (Cajero o Gerente) puede consultar la constancia de inscripción de ARCA. La consulta precarga razón social o nombre, domicilio fiscal y condición frente al IVA, que el usuario revisa y confirma con Guardar; nunca guarda sola. Si ARCA no responde, el formulario sigue editable y la carga es manual. La condición se interpreta así: adherido al monotributo → Monotributo; IVA activo (impuesto 30) → Responsable Inscripto; IVA exento (impuesto 32) → Exento; ninguno → Consumidor Final. |

---

## 3.3. Requisitos No Funcionales (RNF) {#33-requisitos-no-funcionales-rnf}

* **RNF-01 (Rendimiento POS):** Respuesta en mostrador (búsqueda y adición de ítems) $< 50$ ms (típico $< 15$ ms in-process).
* **RNF-02 (Responsividad de UI):** Operaciones pesadas en segundo plano con `Task.Run` para no bloquear el Dispatcher de WPF.
* **RNF-03 (Estabilidad y Memoria):** Consumo de RAM $\le 300$ MB y ausencia de fugas de memoria en jornadas continuas.
* **RNF-04 (Criptografía):** Hashing seguro de contraseñas con PBKDF2 o BCrypt con salt.
* **RNF-05 (Seguridad de Persistencia):** Instancia de SQL Server en red, a la que las terminales se conectan con un login de aplicación de permisos mínimos (sin permisos para modificar el esquema, crear bases ni restaurar), cuya contraseña se guarda cifrada en cada PC. El mantenimiento (respaldo, restauración y migraciones) se ejecuta solo en la PC servidor.
* **RNF-06 (Control de Acceso RBAC):** Restricción de vistas y acciones según el rol del usuario autenticado en memoria.
* **RNF-07 (Tolerancia a Fallos Fiscales):** Continuidad operativa total de ventas ante cortes de Internet o caída del sidecar fiscal (Contingencia RF-17).
* **RNF-08 (Integridad ACID y Respaldos):** Transacciones atómicas locales. Respaldo completo diario automático y bajo demanda (RF-22), en un directorio dedicado fuera del perfil de usuario, con verificación de integridad y política de retención configurable.
* **RNF-09 (Rendimiento de Reportes):** Filtrado, agrupación y agregación de los reportes se ejecutan en el motor de base de datos, sin materializar ventas en memoria. El tablero y cada reporte responden en menos de 2 s con un año de operación (referencia: 50.000 ventas y 200.000 ítems vendidos) y la exportación se ejecuta en segundo plano, respetando RNF-02 y RNF-03.
* **RNF-10 (Operación Multiterminal):** Varias terminales operan a la vez sobre una única base de datos sin actualizaciones perdidas: toda modificación concurrente de un mismo turno, cliente, artículo, pedido, presupuesto o lista se detecta y se informa al usuario, y ninguna operación se confirma sobre un turno cerrado. Cada terminal se identifica de forma explícita, activada por un Gerente.
* **RNF-11 (Sesión Única):** Un usuario no puede tener sesión abierta en dos terminales a la vez. Una sesión sin actividad durante 3 minutos (medidos con el reloj del servidor) se considera vencida y puede retomarse desde otra terminal.
* **RNF-12 (Instancia Única):** En cada PC se ejecuta una sola instancia de la aplicación, en todas las sesiones de Windows.

---

# 4. Apéndice {#4-apéndice}

## 4.1. Diagrama Entidad-Relación (DER) {#41-diagrama-entidad-relación-der}

*(Consulte el archivo [DER.mmd](file:///c:/Users/lucas/Proyectos/retail/DER.mmd) para la especificación formal en Mermaid).*

---

## 4.2. Matriz de Trazabilidad de Requisitos {#42-matriz-de-trazabilidad-de-requisitos}

| Requisito Funcional | Interfaz de Usuario | Interfaz de Software | Tablas Principales Afectadas |
| :--- | :--- | :--- | :--- |
| **RF-01, RF-02** | `IU-01` (Autenticación) | `IS-01` (`IAuthService`) | `USUARIOS`, `ROLES` |
| **RF-03** | `IU-08` (Gestión Usuarios) | `IS-01` (`IAuthService`) | `USUARIOS`, `ROLES` |
| **RF-04, RF-05, RF-06** | `IU-04` (Catálogo Propio) | `IS-01` (`IInventarioService`, `IRubroService`, `ICategoriaService`, `IMarcaService`) | `ARTICULOS`, `CATALOGOS_PROVEEDORES`, `RUBROS`, `CATEGORIAS`, `MARCAS` |
| **RF-07** | `IU-05` (Importador Masivo) | `IS-01` (`IInventarioService`), `IS-02` | `CATALOGOS_PROVEEDORES`, `ARTICULOS` |
| **RF-08** | `IU-04` (Catálogo / Dashboard) | `IS-01` (`IInventarioService`) | `ARTICULOS` |
| **RF-09, RF-10** | `IU-02` (Punto de Venta) | `IS-01` (`IVentaService`), `IS-03` | `VENTAS`, `DETALLE_VENTAS`, `PAGOS_VENTA`, `ARTICULOS`, `CLIENTES` |
| **RF-11, RF-12** | `IU-02` (Punto de Venta: guardar y recuperar), `IU-13` (Presupuestos) | `IS-01` (`IPresupuestoService`, `IVentaService`), `IS-05` (PDF) | `PRESUPUESTOS`, `DETALLE_PRESUPUESTOS`, `VENTAS`, `ARTICULOS` |
| **RF-13, RF-14, RF-15** | `IU-03` (Turnos y Arqueo Ciego) | `IS-01` (`ICajaService`) | `TURNOS_CAJA`, `MOVIMIENTOS_CAJA`, `COBRANZAS_CLIENTES` |
| **RF-16, RF-17, RF-18** | `IU-07` (Consola Fiscal), `IU-02` (Punto de Venta) | `IS-01` (`IFiscalService`), `IS-03` | `COMPROBANTES_FISCALES`, `VENTAS`, `DETALLE_VENTAS`, `ARTICULOS`, `CLIENTES`, `TERMINALES`, `CONFIGURACION_COMERCIAL` |
| **RF-19** | `IU-06` (Compras) | `IS-01` (`ICompraService`, `IPedidoService`) | `COMPRAS`, `DETALLE_COMPRAS`, `ARTICULOS`, `PROVEEDORES`, `PEDIDOS` |
| **RF-20** | `IU-09` (Clientes y Cobranzas) | `IS-01` (`IClienteService`) | `CLIENTES`, `COBRANZAS_CLIENTES`, `TURNOS_CAJA` |
| **RF-21** | `IU-04` (Catálogo Propio), `IU-02` (Punto de Venta) | `IS-01` (`IInventarioService`) | `ARTICULOS` |
| **RF-22** | `IU-10` (Respaldo y Restauración) | `IS-01` (`IBackupService`), `IS-04` | `REGISTROS_BACKUP`, `USUARIOS` |
| **RF-23** | — (línea de comandos) | `IS-04` | `__EFMigrationsHistory`, `USUARIOS`, `ROLES`, `RUBROS`, `CATEGORIAS`, `MARCAS`, `PROVEEDORES` |
| **RF-24, RF-25, RF-26** | `IU-11` (Tablero Gerencial y Reportes) | `IS-01` (`IReporteService`), `IS-05` | `VENTAS`, `DETALLE_VENTAS`, `ARTICULOS`, `CATEGORIAS`, `MARCAS`, `USUARIOS` |
| **RF-27** | `IU-05` (Proveedores e Importador: modal de incorporación), `IU-04` (Catálogo Propio: administración de la clasificación) | `IS-01` (`IClasificacionService`, `IClasificacionCatalogoService`, `ITerminoClasificacionService`) | `ARTICULOS`, `CATALOGOS_PROVEEDORES`, `PROVEEDORES`, `CATEGORIAS`, `MARCAS`, `TERMINOS_CLASIFICACION`, `PARES_CLASIFICACION`, `ALIAS_MARCAS`, `PREFIJOS_EAN_MARCAS`, `EQUIVALENCIAS_CLASIFICACION` |
| **RF-28** | `IU-04` (Catálogo Propio: modal de fuentes del artículo), `IU-05` (Proveedores e Importador: aviso que abre el mismo modal) | `IS-01` (`IProveedorService`) | `CATALOGOS_PROVEEDORES`, `ARTICULOS`, `PROVEEDORES` |
| **RF-29** | `IU-12` (Pedidos a Proveedores), `IU-04` y `IU-05` (Agregar al pedido, por fila o en lote), `IU-06` (Importar pedido) | `IS-01` (`IPedidoService`) | `PEDIDOS`, `DETALLE_PEDIDOS`, `CATALOGOS_PROVEEDORES`, `ARTICULOS`, `COMPRAS`, `DETALLE_COMPRAS` |
| **RF-30** | `IU-14` (Listas), `IU-02` (Punto de Venta: guardar como lista y cargar lista) | `IS-01` (`IListaService`, `IVentaService`), `IS-05` (PDF) | `LISTAS_ARTICULOS`, `RENGLONES_LISTA`, `VENTAS`, `ARTICULOS` |
| **RF-31, RF-32, RF-33** | `IU-02` (Punto de Venta: checks del cobro), `IU-15` (Ventas), `IU-07` (Consola Fiscal: ver venta), `IU-03` (Turnos: ver ventas del turno) | `IS-01` (`IVentaService`, `IFiscalService`, `IVentaConsultaService`, `IConfiguracionComercialService`), `IS-03`, `IS-05` (PDF) | `VENTAS`, `PAGOS_VENTA`, `DETALLE_VENTAS`, `COMPROBANTES_FISCALES`, `CLIENTES`, `TERMINALES`, `TURNOS_CAJA`, `CONFIGURACION_COMERCIAL` |
| **RF-34** | `IU-09` (Clientes: formulario) | `IS-01` (`IPadronService`), `IS-03` | `CLIENTES`, `CONFIGURACION_COMERCIAL` |
