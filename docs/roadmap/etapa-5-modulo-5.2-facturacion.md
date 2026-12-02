# Módulo 5.2: Plan de Diseño — Facturación Electrónica ARCA y Consola Fiscal

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Etapa:** [`etapa-5-presupuestos-arca.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-5-presupuestos-arca.md) | **Responsable:** Lucas Kruzolek | **Rama:** `feat/facturacion-arca`, que sale de `main`, con un commit por fase
**Requisitos:** RF-16, RF-17, RF-18, IU-07, IS-03 (se reescriben en F0) y RF-04, IU-04 (alícuota del artículo). Depende del [Track 6.7](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-6-track-6.7-concurrencia-multiterminal.md) (agregado `Terminal`, turno por terminal MT-1) y de D-38 (`ConfiguracionComercial`).
**Componente externo:** [`src/Retail.Sidecar/`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Sidecar/) (`@tonisoft/sidecar` 1.1.7, Node + `@arcasdk/core`), desarrollado y mantenido aparte (ver PA-01 del módulo 5.6).

> **Propósito de este documento:** permitir que una sesión nueva implemente el módulo sin el contexto de la conversación donde se diseñó (2026-11-20 a 2026-11-28). Las decisiones marcadas **Cerrada** fueron aprobadas por el estudiante; las que surgieron al bajar el diseño al código (antes *Propuesta*) fueron aprobadas el 2026-11-28. Solo FE-30 sigue como **Propuesta**.

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| F0 | Documentación: este plan, ERS, roadmap de la etapa, DER y mapa; aprobación de las decisiones *Propuesta* | ✅ Hecha |
| F1 | Dominio y persistencia del modelo: comprobante, tipos, tratamiento de IVA, desglose, configuración fiscal, punto de venta de la terminal, configuraciones Fluent API y migración `FacturacionElectronica` (FE-29) | ✅ Hecha (2026-11-28; Release verde: Dominio 1104, Aplicación 1282, App 1921, Integración 615, Backups 175); pendiente de revisión |
| F2 | Aplicación: `FiscalService` (emisión, conciliación, reintento en lote), contratos y validaciones (entrega conjunta con F3, FE-32) | ✅ Hecha (2026-11-29; Release verde: Dominio 1105, Aplicación 1363, App 1921, Integración 669); pendiente de revisión |
| F3 | Infraestructura: `ArcaClient` contra el sidecar real, `MockArcaClient` y consulta de la consola (entrega conjunta con F2, FE-32) | ✅ Hecha junto con F2 |
| F4 | Integración en el cobro y ticket fiscal (CAE, QR, IVA contenido) | ✅ Hecha (2026-11-28); pendiente de revisión |
| F5 | UI: IVA del artículo, datos fiscales en Ajustes, punto de venta de la terminal, Consola Fiscal, POS e indicador de salud | ✅ Hecha (2026-11-28), salvo FE-09 (opcional, no implementada); pendiente de revisión |
| F6 | Despliegue del sidecar: arranque desde la App, empaquetado y CI | ✅ Hecha (2026-11-28); pendiente de revisión y de aprobar el paquete `Microsoft.Extensions.Hosting.Abstractions` |
| F7 | Cierre: verificación Release, prueba en homologación ARCA, mapa y PR | 🔶 Verificación Release y mapa hechos; falta la prueba en homologación (requiere certificados reales) y el PR |

---

## 2. Diagnóstico del Andamiaje Existente

Desde la Etapa 0 existen contratos fiscales, pero **nada está conectado**: ninguna venta pide CAE.

| Pieza | Estado | Qué se hace |
| :--- | :--- | :--- |
| [`ComprobanteFiscal.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Entities/ComprobanteFiscal.cs) | *Setters* públicos, sin invariantes; entidad interna de `Venta` | Se reescribe como raíz de agregado con su máquina de estados (FE-15, FE-16) |
| [`EstadoFiscalEnum`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Enums/EstadoFiscalEnum.cs) | `NoAplica`, `Emitido`, `ErrorFiscalReintentable` | Se reemplaza por los cuatro estados de FE-15 |
| `Venta.EstadoFiscal` (columna `VENTAS.estado_fiscal`) | Duplica el estado del comprobante | Se elimina: el estado vive solo en el comprobante (FE-15) |
| [`TipoComprobanteFiscalEnum`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Enums/TipoComprobanteFiscalEnum.cs) | A y B | Suma `FacturaC` (FE-02) |
| [`IFiscalService`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Interfaces/Services/IFiscalService.cs) | Interfaz sin implementación | Se redefine (sección 7) |
| [`IArcaClient`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Interfaces/Infrastructure/IArcaClient.cs), [`ArcaClient`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/ExternalServices/ArcaSdk/ArcaClient.cs) | Escritos contra un servicio imaginario (`:8080`, `api/cae`, `api/health`) | Se reescriben contra el contrato real del sidecar (sección 6) |
| [`MockArcaClient`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/ExternalServices/ArcaSdk/MockArcaClient.cs) | Inventa números a partir del `IdVenta` | Se reescribe para emular la regla de numeración de ARCA (FE-26) |
| DTOs de [`DTOs/Fiscal/`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/DTOs/Fiscal/) | Modelan el contrato imaginario | Se rehacen |
| `TicketPrinterSettings.Cuit` y `.CondicionIva` en `appsettings.json` | Texto libre por equipo | Se quitan: el ticket los toma de `ConfiguracionComercial` (FE-03) |
| `Articulo` | Sin IVA | Suma `TratamientoIva` (FE-06) |
| `Cliente` | `CondicionIva` y documento, sin exigir CUIT al Responsable Inscripto | Suma la invariante de FE-21 |

### Diagnóstico del sidecar 1.1.7

El sidecar es la **capa anticorrupción** (DDD) entre Retail y ARCA: oculta SOAP, la firma con certificado, el ticket de acceso WSAA y los cifrados TLS antiguos de AFIP. Para Retail, ARCA es un HTTP local que reserva, autoriza y consulta números.

| Fortaleza | Por qué importa |
| :--- | :--- |
| Número **explícito** (`CbteDesde`) elegido por Retail | ARCA solo autoriza el próximo número (error 10016 si no lo es): N se autoriza *para esta venta* o no se autoriza. El número es la **clave de idempotencia** |
| Campo `resultadoCierto` | Distingue "ARCA dijo que no" (cierto) de "no se sabe qué pasó" (timeout, red, SOAP) |
| `/v1/consultar-comprobante` y `/v1/ultimo-autorizado` | Permiten conciliar un resultado incierto **sin emitir dos veces** |
| Cola en serie por talonario (`cuit\|pv\|tipo`) | Una consulta nunca corre mientras hay una autorización en vuelo del mismo talonario *en ese proceso* |
| Escucha solo en `127.0.0.1` y no guarda secretos | El certificado viaja en cada request: el sidecar no tiene nada que proteger y no necesita autenticar a quien lo llama |

| Hallazgo | Severidad | Tratamiento en Retail |
| :--- | :---: | :--- |
| H-1: `new Arca(...)` por request; dos talonarios en paralelo pueden pedir el ticket WSAA a la vez y uno falla | Alta | Se informa al mantenedor. Retail lo tolera: sale como resultado incierto y se concilia |
| H-2: sin timeout de transporte; una llamada colgada bloquea la cola del talonario hasta reiniciar | Alta | Se informa al mantenedor. Retail lo tolera: timeouts → incierto; el indicador de salud (F5) lo hace visible |
| M-1: respuestas del SDK leídas como `any`; sin *lockfile* | Media | F6 agrega `package-lock.json`; F7 prueba los cuatro endpoints en homologación |
| M-2: errores de configuración (certificado inválido) salen como inciertos | Media | El motivo se muestra tal cual en la Consola Fiscal |
| M-3: `CondicionIVAReceptorId` por defecto infiere RI para cualquier CUIT | Media | Retail **siempre** lo envía (FE-17) |
| M-4: `production: !!production` convierte `"false"` en `true` | Media | `ArcaClient` envía un booleano JSON; test que lo verifica |

---

## 3. Problema y Decisión de Fondo

Facturar es integrar una **autoridad externa que no participa de la transacción de SQL Server**. Si la factura se pidiera dentro de la transacción de la venta, un corte de Internet impediría vender (viola RF-17), y no hay forma de hacer *rollback* de un CAE ya otorgado.

| Camino | Venta sin Internet | Riesgo de factura duplicada | Decisión |
| :--- | :---: | :---: | :--- |
| A. CAE dentro de la transacción de la venta | ❌ | — | Descartada: RF-17 |
| B. Venta primero; CAE después, el sidecar elige el número (1.1.6) | ✅ | ❌ Un timeout seguido de un reintento emite otra factura | Descartada |
| **C. Venta primero; Retail reserva N, lo guarda y recién entonces pide el CAE (1.1.7)** | ✅ | ✅ Un resultado incierto se resuelve consultando N | ✅ **Elegida** |

C aplica el patrón **registro de intención** (*write-ahead*): antes de una operación externa irreversible se persiste qué se va a hacer. Si la PC se apaga a mitad de camino, al volver queda escrito qué número buscar.

---

## 4. Decisiones

| ID | Decisión | Estado | Fundamento |
| :--- | :--- | :---: | :--- |
| FE-01 | El sidecar 1.1.7 es un **componente externo** (capa anticorrupción). Retail no lo modifica: se adapta a su contrato (sección 6) y comunica H-1, H-2 y M-2 a su mantenedor | Cerrada | Análisis del 2026-11-28. **Revisada por PA-01 (módulo 5.6, 2026-12-01):** el sidecar es un microservicio propio; la copia de `src/Retail.Sidecar` se modifica en este repositorio y conserva su rol de capa anticorrupción. |
| FE-02 | **Condición fiscal del comercio parametrizable**: `CondicionFiscalEmisorEnum { ResponsableInscripto, Monotributo }` en `ConfiguracionComercial`. El emisor Exento queda fuera (YAGNI) | Cerrada (F-01, F-01a) | Es una regla del comercio compartida por todas las terminales (mismo argumento que D-38): dos cajas con valores distintos emitirían A en una y C en la otra |
| FE-03 | El **CUIT del comercio** vive en `ConfiguracionComercial`. El ticket toma de ahí CUIT y condición; se quitan `Cuit` y `CondicionIva` de `TicketPrinterSettings`. Razón social y dirección siguen en `appsettings.json` | Cerrada (F-01b) | Una sola fuente de verdad: lo impreso no puede contradecir el tipo de factura |
| FE-04 | No se puede cambiar la condición fiscal ni el CUIT **mientras haya comprobantes sin autorizar** (`PendienteDeEmision`, `Incierto` o `Rechazado`). Solo el Gerente los cambia, desde Ajustes | Cerrada (F-01c) | El tipo se fija al confirmar la venta: un comprobante A en contingencia no puede reintentarse si el comercio pasó a monotributo |
| FE-05 | **Tipo de comprobante** como regla pura del dominio, `ReglasComprobanteFiscal.DeterminarTipo(emisor, receptor)`: emisor Monotributo → **C**; emisor RI → **A** si el cliente es RI, **B** en cualquier otro caso | Cerrada | RF-16 más FE-02. *A confirmar con el contador:* receptor monotributista de un emisor RI (la ERS dice B). Es un cambio de una línea con su test |
| FE-06 | **IVA por artículo**: `TratamientoIvaEnum { Gravado21 = 1, Gravado10_5 = 2, Exento = 3 }`, `Gravado21` por defecto. Los artículos existentes quedan en 21 % | Cerrada (F-02, F-02a) | Los libros están exentos (Ley de IVA, art. 7). "Exento" no es la alícuota 0 %: ARCA lo informa en `ImpOpEx`, no en `Iva[]` |
| FE-07 | `DetalleVenta` guarda una **foto del tratamiento de IVA**, igual que la del precio y el costo | Cerrada | Inmutabilidad histórica: un reintento días después debe reproducir lo que se cobró, aunque se haya corregido el artículo |
| FE-08 | Una **presentación derivada** (RF-21) hereda el tratamiento de su artículo de origen y no puede tener otro | Cerrada (F-02b) | La unidad suelta de un pack es el mismo bien. Mismo criterio que el costo derivado |
| FE-09 | Acción masiva **Cambiar IVA** en `ArticulosView` (con `BulkActionBar`) | Cerrada, condicional | Último paso opcional de F5: se implementa si la librería tiene muchos libros |
| FE-10 | **Un punto de venta por terminal**: `Terminal.PuntoVenta` (`int?`, 1 a 99999), único entre las terminales activas (índice único filtrado). Lo asigna el Gerente. **Una terminal sin punto de venta no puede cobrar**: el cobro se rechaza antes de confirmar, con un mensaje que indica cómo asignarlo | Cerrada (F-05) | Evita que dos cajas compitan por el mismo talonario (error 10016). Es un error de **configuración**, no una contingencia de red: RF-17 no aplica. Cada punto de venta se da de alta en ARCA como "RECE – Web Services" |
| FE-11 | La **venta se confirma primero** (su `SaveChanges` actual no cambia) y la emisión ocurre a continuación, **dentro del cobro**, con un presupuesto de tiempo total configurable (12 s por defecto). Si se agota, la venta queda en contingencia y se imprime el comprobante no fiscal | Cerrada (F-04) | El cajero necesita el CAE para imprimir la factura; la venta nunca depende de ARCA (RF-17). La espera es `async`: la UI no se congela (Ley 4) |
| FE-12 | **Numeración**: Retail reserva `N = último autorizado + 1` (consultado al sidecar) y **guarda N antes de enviar** la solicitud. Un índice único filtrado `(punto_venta, tipo_comprobante, numero_comprobante) WHERE numero_comprobante IS NOT NULL` impide que dos comprobantes tengan el mismo N | Cerrada | Sección 3. Con el índice, "quién tiene N" lo responde la base, no un parecido de importes |
| FE-13 | **Talonario limpio**: antes de reservar un número nuevo para un talonario (PV + tipo), se concilian sus comprobantes `Incierto`, del más antiguo al más nuevo | Cerrada | ARCA exige numeración correlativa: un N incierto sin resolver haría rechazar con 10016 a todos los siguientes. Con Internet, conciliar es una consulta; sin Internet, todo queda en contingencia de todos modos |
| FE-14 | **Interpretación de cada resultado** según la tabla de la sección 6.2. En particular: un **10016 sobre un N reservado nunca se toma como rechazo** sin antes consultar N, porque otro proceso pudo haber autorizado N *para esta misma venta* | Cerrada | Caso concreto: el timeout del cajero deja N en vuelo en su sidecar y el Gerente reintenta desde otra PC. Uno de los dos gana; el otro recibe 10016, pero N es de esta venta |
| FE-15 | **Estados del comprobante**: `PendienteDeEmision` (sin número: es seguro que no se emitió), `Incierto` (con N: no se sabe), `Autorizado` y `Rechazado` (ARCA dijo que no; N se libera). Se elimina `Venta.EstadoFiscal`: las ventas anteriores al módulo no tienen comprobante y se muestran como "Sin comprobante" | Cerrada | El estado `ErrorFiscalReintentable` mezclaba dos situaciones con tratamientos opuestos: reintentar a ciegas (sin número) o consultar antes (con número). Un dato, un lugar |
| FE-16 | `ComprobanteFiscal` pasa a ser **raíz de agregado**, con repositorio propio, que referencia a la venta **por identidad** (`IdVenta`, FK `Restrict`, índice único) y tiene `rowversion` | Cerrada | Su ciclo de vida es independiente: la venta es inmutable al confirmarse, el comprobante cambia días después desde otra terminal. Mismo criterio de referencia por identidad que PS-19. Respeta la Ley 2 |
| FE-17 | **Foto del receptor** en el comprobante: tipo y número de documento y condición de IVA del receptor (enums del dominio, FE-27); `ArcaClient` siempre envía `DocTipo` y `CondicionIVAReceptorId`. Un `Incierto` se reenvía con datos **idénticos**; un `Rechazado` se **rearma** con los datos actuales del cliente al reintentar (puede cambiar el tipo A ↔ B) | Cerrada | Un rechazo cierto significa que no se emitió nada: es el camino para corregir un CUIT mal cargado. Un incierto puede estar autorizado: cambiar sus datos rompería la conciliación |
| FE-18 | **Fecha del comprobante = día del intento** (hora argentina), también en los reintentos | Cerrada (F-06) | ARCA admite ±5 días para productos y no acepta fechas anteriores al último comprobante del talonario |
| FE-19 | **Concepto 3** (productos y servicios) si algún renglón es servicio, con fechas de servicio y de vencimiento de pago iguales a la fecha del comprobante; si no, concepto 1 | Cerrada (F-07) | Fotocopias y anillados son servicios |
| FE-20 | **Tope de Consumidor Final anónimo** configurable en `ConfiguracionComercial` (lo edita el Gerente), con valor por defecto **$10.000.000** (RG 5700/2025, consolidado por la RG 5866/2026). Si el total lo alcanza y el ticket no tiene un cliente identificado, el cobro se rechaza antes de confirmar y se pide el cliente | Cerrada (ajusta F-10) | F-10 proponía `appsettings.json`; es una regla del comercio y no de un equipo (D-38). Validar *antes* de confirmar evita una venta cobrada cuyo comprobante ARCA va a rechazar |
| FE-21 | Un **cliente Responsable Inscripto debe tener CUIT** (invariante de `Cliente`). Para clientes cargados antes de la regla, el cobro con Factura A se rechaza antes de confirmar, pidiendo completar el CUIT | Cerrada | La Factura A exige `DocTipo` 80. Mismo criterio que FE-20: detectar en el mostrador, no en ARCA |
| FE-22 | **Ticket fiscal**: tipo y número `PPPPP-NNNNNNNN`, CAE y vencimiento, URL del **QR (RG 4892)** y, en la Factura B, **IVA contenido** (Ley 27.743). En contingencia o rechazo: comprobante interno con la leyenda "No válido como factura" | Cerrada (F-08) | `FileDebugTicketPrinterService` imprime la URL del QR como texto (Ley 6) |
| FE-23 | **Consola Fiscal** (IU-07, solo Gerente): lista los comprobantes no autorizados, con estado, motivo y venta; **reintento en lote secuencial** ordenado por talonario y número, con progreso y cancelable; reimpresión de la factura una vez autorizada | Cerrada | RF-18. Secuencial porque la numeración es correlativa por talonario |
| FE-24 | **Arranque del sidecar desde la App**: un `IHostedService` de Infraestructura verifica `/health` al iniciar y, si no responde, lanza `node.exe` portable con el `sidecar.bundle.js`, oculto, y lo detiene al salir. Con `UseMockArca` no lanza nada | Cerrada (F-09) | Un proceso por PC, sin instalar Node ni registrar servicios de Windows |
| FE-25 | **Credenciales y entorno por equipo** en `ArcaSettings`: `BaseUrl` (`http://127.0.0.1:8085`), `TimeoutSeconds`, `PresupuestoEmisionSegundos`, `UseMockArca` (sigue `true` en desarrollo), `Produccion` (`bool`), `RutaCertificado` y `RutaClavePrivada` (absolutas, fuera del repositorio, por ejemplo `C:\RetailData\Fiscal\`), `RutaNode` y `RutaSidecar` | Cerrada | El sidecar no guarda secretos (FE-01); las rutas absolutas evitan su búsqueda heredada del monorepo (B-1) |
| FE-26 | **`MockArcaClient` emula el contrato**: talonarios en memoria con la regla del próximo número (10016) y escenarios configurables: caída, rechazo, y **"autoriza pero no responde"** (incierto con N autorizado) | Cerrada | Sin este último escenario no se puede probar la conciliación, que es el corazón del módulo |
| FE-27 | `ReceptorFiscal` guarda los **enums del dominio** (`TipoDocumentoEnum?`, `CondicionIvaEnum`), no los códigos de ARCA: la traducción a `DocTipo` y `CondicionIVAReceptorId` es exclusiva de `ArcaClient` (capa anticorrupción) | Cerrada | El dominio no debe conocer el vocabulario de ARCA; si ARCA cambia sus códigos, solo cambia `ArcaClient` |
| FE-28 | El **concepto** del comprobante (FE-19) no es una regla del dominio: el servicio de aplicación informa `IncluyeServicios` (algún renglón es servicio) y `ArcaClient` lo traduce a concepto 1 o 3 | Cerrada | Concepto es un código del contrato con ARCA, igual que `DocTipo` |
| FE-29 | La **persistencia del modelo nuevo** (configuraciones Fluent API y migración `FacturacionElectronica`) se adelanta a la entrega de **F1**. F3 conserva `ArcaClient`, `MockArcaClient` y la consulta de la consola | Cerrada | Cada entrega deja la solución compilando y la base coherente con el modelo |
| FE-30 | Una venta con **total 0** (descuento del 100 %) **no genera comprobante fiscal**; `ComprobanteFiscal.Crear` exige importe > 0 | Cerrada (2026-11-28) | No hay operación onerosa que documentar: una venta sin importe no genera débito fiscal |
| FE-31 | **La facturación se activa cuando el Gerente carga el CUIT del comercio** (`ConfiguracionComercial.TieneDatosFiscales`). Antes, las ventas se registran sin comprobante, como las anteriores al módulo; con el CUIT cargado rigen FE-10, FE-20 y FE-21. Ajustes y el indicador de salud (F5) avisan si la facturación está inactiva | Cerrada (2026-11-28) | Tras la migración ninguna terminal tiene punto de venta y la pantalla para asignarlo llega en F5: aplicar FE-10 sin condición impediría vender. Además da un camino de adopción ordenado: primero se configura, después se factura Desde el módulo 5.5 rige solo para las ventas que se eligen facturar (VF-02, VF-06, RF-31) |
| FE-32 | **F2 y F3 se entregan juntas**, como dos capas revisadas por separado | Cerrada (2026-11-28) | F2 redefine `IArcaClient`, que implementan `ArcaClient` y `MockArcaClient`: entregar F2 sola dejaría la solución sin compilar o la app de desarrollo sin poder emitir. Mismo criterio que FE-29 |
| FE-33 | **Venta y comprobante en una transacción explícita con dos `SaveChanges`**: primero la venta (que obtiene su id), después el comprobante, y recién entonces el *commit* | Cerrada (2026-11-28) | El comprobante es otro agregado y referencia a la venta por id (FE-16), que solo existe después del primer guardado. Mismo patrón que T-1 en `TerminoClasificacionService`. Sin la transacción, una caída entre los dos guardados dejaría una venta facturable sin comprobante Desde el módulo 5.5 rige solo para las ventas que se eligen facturar (VF-02, VF-06, RF-31) |
| FE-34 | El **CUIT y la condición del comercio solo se imprimen en el ticket fiscal** (los toma de `DatosFiscalesTicketDto`). Recibos, arqueos, presupuestos y listas llevan nombre y dirección | Cerrada (2026-11-29) | Consecuencia de FE-03: esos documentos no son fiscales, y leer la base desde las impresoras y exportadores *singleton* agregaría acoplamiento sin beneficio |
| FE-35 | Los **guardados que registran una respuesta ya recibida de ARCA no se cancelan** (`CancellationToken.None`); la reserva del número sí | Cerrada (2026-11-29) | Si el presupuesto de tiempo (FE-11) vence justo después de recibir el CAE, cancelar el guardado lo perdería. Se recuperaría al conciliar, pero con una consulta extra y la venta en contingencia sin necesidad |
| FE-36 | El **punto de venta de cada terminal se asigna en Ajustes**, sección "Facturación electrónica" | Cerrada (2026-11-29) | No existe otra pantalla de administración de terminales; agruparlo con el CUIT y la condición deja toda la configuración fiscal en un solo lugar |
| FE-37 | El presupuesto de emisión llega a Aplicación como un valor (`PresupuestoEmisionFiscal`), registrado por Infraestructura desde `ArcaSettings` | Cerrada (2026-11-29) | Aplicación no depende del sistema de opciones ni conoce la configuración del sidecar (Ley 1) |
| FE-38 | **Supervisión periódica del sidecar**: después del arranque, el servicio consulta `/health` cada `IntervaloSupervisionSegundos` (15 s por defecto). Tras **2 fallos consecutivos** actúa: si el sidecar era propio, lo descarta y lanza otro; si era adoptado, lanza uno propio | Cerrada (2026-12-01, `fix/supervision-sidecar`) | Incidente del 2026-12-01: un sidecar adoptado (huérfano de una instancia caída) murió y Retail no lo relanzó; las emisiones fallaron con "conexión denegada" hasta reiniciar. Dos fallos evitan relanzar por un pico de carga |
| FE-39 | La supervisión es una **regla pura** (`DecisionSupervisionSidecar.Evaluar`), con el mismo patrón que `DecisionArranqueSidecar` (FE-24) | Cerrada (2026-12-01) | Se testea sin procesos ni red |
| FE-40 | **Espera creciente entre relanzamientos fallidos**: 15 s, 30 s, 60 s… hasta 5 min; se reinicia cuando el sidecar responde | Cerrada (2026-12-01) | Si el bundle cae al arrancar (certificado ilegible, Node roto), no se lanzan procesos en bucle |
| FE-41 | **Job Object de Windows** con `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`: el sidecar que lanza Retail queda dentro del *job* de ese proceso, y si Retail muere, aun de golpe, Windows mata el `node` | Cerrada (2026-12-01) | Evita huérfanos sin depender de `StopAsync`. Con la instancia única por PC (MT-2), un huérfano es la única forma de adoptar un sidecar ajeno |
| FE-42 | **Aviso inmediato desde `ArcaClient`**: ante una falla de transporte, pide al supervisor un chequeo ya, sin esperar el ciclo. No espera el relanzamiento: la emisión en curso queda *Pendiente* (RF-17) y no se consume el presupuesto de FE-11. Si el chequeo que dispara el aviso también falla, cuenta como el segundo fallo de FE-38 y se relanza enseguida (la falla de transporte fue el primero). Durante la espera creciente de FE-40 los avisos se descartan | Cerrada (2026-12-01) | Acorta la ventana sin servicio de ~30 s a pocos segundos |

---

## 5. Modelo de Dominio

### 5.1 Estados del comprobante (FE-15)

```mermaid
stateDiagram-v2
    [*] --> PendienteDeEmision: venta confirmada (tipo y receptor fijados)
    PendienteDeEmision --> Incierto: ReservarNumero(N) — se guarda antes de enviar
    Incierto --> Autorizado: Autorizar(cae, vto) — CAE recibido o N encontrado al conciliar
    Incierto --> PendienteDeEmision: LiberarNumero() — conciliación: N no existe / no se envió
    Incierto --> Rechazado: Rechazar(motivo) — ARCA rechazó con certeza (N se libera)
    Rechazado --> PendienteDeEmision: Rearmar(receptor, tipo) — reintento tras corregir datos
    Autorizado --> [*]
```

### 5.2 Cambios por elemento

| Elemento | Cambio |
| :--- | :--- |
| `EstadoComprobanteFiscalEnum` (reemplaza a `EstadoFiscalEnum`) | `PendienteDeEmision = 1`, `Incierto = 2`, `Autorizado = 3`, `Rechazado = 4` |
| `TipoComprobanteFiscalEnum` | `FacturaA = 1`, `FacturaB = 2`, `FacturaC = 3` (se quita `NoAplica`) |
| `CondicionFiscalEmisorEnum` (nuevo) | `ResponsableInscripto = 1`, `Monotributo = 2` |
| `TratamientoIvaEnum` (nuevo) | `Gravado21 = 1`, `Gravado10_5 = 2`, `Exento = 3`; el porcentaje lo expone una regla del dominio |
| `ComprobanteFiscal` | Raíz de agregado (FE-16). `Crear(idVenta, tipo, puntoVenta, receptor, total)` en `PendienteDeEmision`; `ReservarNumero`, `Autorizar`, `LiberarNumero`, `Rechazar`, `Rearmar`, `RegistrarIntento(motivo)` (último motivo y cantidad de intentos). Toda transición inválida lanza `TransicionComprobanteFiscalInvalidaException` |
| `ReceptorFiscal` (*value object*, nuevo) | `TipoDocumento` (`TipoDocumentoEnum?`), `NumeroDocumento`, `CondicionIva` (`CondicionIvaEnum`), todos del dominio (FE-27); `ReceptorFiscal.Desde(cliente)` y `ReceptorFiscal.ConsumidorFinalAnonimo` |
| `ReglasComprobanteFiscal` (nuevo, `Common/`) | `DeterminarTipo(emisor, condicionReceptor)` (FE-05), `ExigirIdentificacion(total, tope, cliente)` (FE-20, FE-21) |
| `DesgloseIva` (*value object*, nuevo) | `Calcular(renglones, descuento, tipo)`: sección 5.3 |
| `ConfiguracionComercial` | `CondicionFiscalEmisor`, `CuitEmisor` (validado con `ReglasDocumento`), `TopeConsumidorFinalAnonimo`; `CambiarDatosFiscales(...)` y `CambiarTopeConsumidorFinal(...)` |
| `Articulo` | `TratamientoIva` y `CambiarTratamientoIva(...)`; una derivada lo copia del origen al definirse y lo rechaza si difiere (FE-08) |
| `DetalleVenta` | `TratamientoIva` (foto, FE-07); `Venta.AgregarItem` recibe el tratamiento |
| `Venta` | Se quitan `EstadoFiscal` y la navegación `ComprobanteFiscal` (FE-15, FE-16) |
| `Terminal` | `PuntoVenta` (`int?`) y `AsignarPuntoVenta(int)` (1 a 99999) |
| `Cliente` | Invariante: `CondicionIva == ResponsableInscripto` exige `TipoDocumento == Cuit` (FE-21) |

### 5.3 Desglose de IVA (regla pura del dominio)

1. Agrupar los renglones por tratamiento de IVA y sumar sus subtotales.
2. Prorratear el descuento de la venta en proporción a cada grupo, redondeando a centavos; el residuo se suma al grupo de mayor importe, para que la suma de los grupos sea **exactamente** `Venta.Total`.
3. Por cada grupo gravado: `Neto = round(Total / (1 + alícuota), 2)` e `IVA = Total − Neto`.
4. Factura A o B: `ImpNeto = Σ netos`, `ImpIVA = Σ IVA`, `ImpOpEx = Σ exentos`, `Iva[]` con una fila por alícuota.
5. Factura C: `ImpNeto = Total` y todo lo demás en cero, sin `Iva[]`. El tratamiento se sigue guardando por si el comercio cambia de condición.

**Ejemplo** (caso de test): cuaderno $2.420 (21 %), libro $10.000 (exento), descuento $1.242.

| | Gravado 21 % | Exento | Total |
| :--- | ---: | ---: | ---: |
| Subtotal | 2.420,00 | 10.000,00 | 12.420,00 |
| Descuento prorrateado | −242,00 | −1.000,00 | −1.242,00 |
| Total del grupo | 2.178,00 | 9.000,00 | 11.178,00 |
| Neto / IVA | 1.800,00 / 378,00 | — | |
| **A / B** | `ImpNeto` 1.800 · `ImpIVA` 378 · `ImpOpEx` 9.000 · `ImpTotal` 11.178 | | |
| **C** | `ImpNeto` 11.178 · `ImpTotal` 11.178 | | |

El desglose **no se persiste**: se recalcula a partir de las fotos inmutables de `DetalleVenta` y de `Venta.Descuento`. Es una función pura y determinista sobre datos que no cambian.

### 5.4 Invariantes

- Un comprobante por venta (índice único en `id_venta`).
- `Incierto` siempre tiene número; `PendienteDeEmision` y `Rechazado` nunca; `Autorizado` tiene número, CAE y vencimiento.
- Ningún par de comprobantes comparte `(punto_venta, tipo, numero)` (FE-12).
- El tipo y el receptor solo cambian en `Rearmar`, y solo desde `Rechazado` (FE-17).

---

## 6. Contrato con el Sidecar

### 6.1 Endpoints y su traducción en `IArcaClient`

Todas las solicitudes llevan `cuit` (de `ConfiguracionComercial`), `cert` y `key` (rutas de `ArcaSettings`) y `production` (booleano JSON, M-4).

| Operación de `IArcaClient` | Endpoint | Respuesta relevante |
| :--- | :--- | :--- |
| `VerificarSaludAsync` | `GET /health` | `{ status: "UP" }` |
| `ObtenerUltimoAutorizadoAsync(pv, tipo)` | `POST /v1/ultimo-autorizado` | `{ success, numero }` |
| `SolicitarCaeAsync(SolicitudCaeDto)` | `POST /v1/facturar` con `voucher` en formato AFIP | `{ success, cae, caeVencimiento: "AAAAMMDD", numeroComprobante, resultadoCierto, codes }` |
| `ConsultarComprobanteAsync(pv, tipo, n)` | `POST /v1/consultar-comprobante` | `{ success, existe, ultimo, comprobante: { cae, caeVencimiento, impTotal, docTipo, docNro } }` |

La traducción a códigos AFIP vive **solo** en `ArcaClient` (capa anticorrupción): `CbteTipo` 1, 6 y 11; `DocTipo` 80 (CUIT), 86 (CUIL), 96 (DNI), 94 (pasaporte) y 99 (sin identificar, `DocNro` 0); `CondicionIVAReceptorId` 1 (RI), 4 (exento), 5 (consumidor final) y 6 (monotributo); `AlicIva` 5 (21 %) y 4 (10,5 %).

### 6.2 Interpretación de resultados (FE-14)

`ArcaClient` reduce cada respuesta a `ResultadoSolicitudFiscalEnum`:

| Situación | Resultado | Transición del comprobante |
| :--- | :--- | :--- |
| 200 con CAE | `Autorizado` | `Autorizar` |
| 400 con `resultadoCierto: true`, código ≠ 10016 | `Rechazado` | `Rechazar` (libera N) |
| 400 con código **10016** | `NumeroOcupado` | **Consultar N** antes de decidir (sección 8.2) |
| Conexión rechazada (el sidecar no está escuchando) | `NoEnviado` | `LiberarNumero` → `PendienteDeEmision` |
| 500 con `resultadoCierto: false`, timeout o respuesta ilegible | `Incierto` | Queda `Incierto` con N; `RegistrarIntento(motivo)` |

---

## 7. Contratos de Aplicación

```csharp
public interface IFiscalService
{
    // Emite (o concilia) el comprobante de una venta ya confirmada. Nunca lanza por fallas de ARCA:
    // las refleja en el estado devuelto (RF-17).
    Task<ComprobanteFiscalDto> EmitirAsync(int idVenta, CancellationToken cancellationToken = default);

    // Consola Fiscal (IU-07): comprobantes no autorizados, paginado y filtrable por estado.
    Task<ResultadoPaginadoDto<ComprobanteFiscalDto>> ListarNoAutorizadosAsync(
        ConsultaComprobantesFiscalesDto consulta, CancellationToken cancellationToken = default);

    // RF-18: secuencial por talonario y número, con progreso y cancelación entre comprobantes.
    Task<ReintentoLoteResultadoDto> ReintentarLoteAsync(
        IReadOnlyList<int> idsComprobantes, IProgress<int>? progreso = null, CancellationToken cancellationToken = default);

    Task<bool> VerificarServicioAsync(CancellationToken cancellationToken = default);
}
```

- `IConfiguracionComercialService` suma `ObtenerDatosFiscalesAsync` y `CambiarDatosFiscalesAsync(idActor, dto)` (Gerente; FE-04), validados con `FluentValidation`.
- `ITerminalService` suma `AsignarPuntoVentaAsync(idActor, idTerminal, puntoVenta)` (Gerente).
- `IVentaService.RegistrarVentaAsync`: validaciones de FE-10, FE-20 y FE-21 **antes** de confirmar; crea el `ComprobanteFiscal` en `PendienteDeEmision` en el **mismo** `SaveChanges` de la venta; después llama a `IFiscalService.EmitirAsync` con el presupuesto de tiempo (FE-11) y suma los datos fiscales a `VentaResponseDto` antes de imprimir.

---

## 8. Flujos

### 8.1 Cobro con emisión (RF-16, RF-17)

```mermaid
sequenceDiagram
    actor C as Cajero
    participant VS as VentaService
    participant FS as FiscalService
    participant AC as ArcaClient
    participant SC as Sidecar
    participant DB as SQL Server

    C->>VS: Cobrar (F12)
    VS->>VS: validar PV de la terminal, tope CF, CUIT del RI
    VS->>DB: SaveChanges: venta + stock + caja + comprobante PendienteDeEmision
    VS->>FS: EmitirAsync(idVenta) con presupuesto de 12 s
    FS->>FS: talonario limpio: conciliar Inciertos previos (FE-13)
    FS->>AC: ObtenerUltimoAutorizado(PV, tipo)
    AC->>SC: POST /v1/ultimo-autorizado
    SC-->>FS: 41
    FS->>DB: ReservarNumero(42) → Incierto (commit, índice único)
    FS->>AC: SolicitarCae(N = 42, desglose, receptor)
    AC->>SC: POST /v1/facturar
    alt Autorizado
        FS->>DB: Autorizar(cae, vto)
    else Rechazado
        FS->>DB: Rechazar(motivo)
    else NoEnviado
        FS->>DB: LiberarNumero → PendienteDeEmision
    else Incierto / presupuesto agotado
        FS->>DB: queda Incierto con N = 42
    end
    FS-->>VS: ComprobanteFiscalDto
    VS-->>C: Factura con CAE y QR, o comprobante "No válido como factura"
```

Si `ultimo-autorizado` falla (sin Internet), el comprobante queda en `PendienteDeEmision` sin número: es seguro que no se emitió nada.

### 8.2 Conciliación de un comprobante `Incierto` con número N

```mermaid
flowchart TD
    I["Incierto con N"] --> Q["POST /v1/consultar-comprobante (PV, tipo, N)"]
    Q -->|falla o resultado incierto| K["Sigue Incierto<br/>RegistrarIntento(motivo)"]
    Q -->|existe| V{"impTotal y documento<br/>coinciden con la foto?"}
    V -->|sí| A["Autorizar(cae, vto) — sin emitir de nuevo"]
    V -->|no| X["Sigue Incierto + alerta de anomalía<br/>(N emitido fuera de Retail)"]
    Q -->|no existe| R["Reenviar N con datos idénticos (FE-17)"]
    R -->|Autorizado| A
    R -->|NumeroOcupado 10016| Q
    R -->|Rechazado| J["Rechazar(motivo) — libera N"]
    R -->|NoEnviado| L["LiberarNumero → PendienteDeEmision"]
```

La coincidencia de importe y documento **no identifica** al dueño de N: lo identifica el índice único de la base (FE-12). Es un control de cordura que detecta el caso anómalo de un N emitido a mano desde el portal de ARCA con el mismo punto de venta.

### 8.3 Reintento en lote (RF-18)

El Gerente selecciona comprobantes y presiona **Reintentar lote**. `ReintentarLoteAsync` los ordena por talonario y número (los `Incierto` primero, después los `PendienteDeEmision` por antigüedad) y los procesa **de a uno**: conciliar si son `Incierto`, `Rearmar` y emitir si son `Rechazado`, emitir si son `PendienteDeEmision`. Cada comprobante se guarda en su propio `SaveChanges` y un conflicto de `rowversion` (otra terminal lo procesó al mismo tiempo) se resuelve releyéndolo y reevaluando su estado.

---

## 9. Plan por Fase

### F0 — Documentación
- Aprobación de las decisiones *Propuesta* (hecha el 2026-11-28; queda FE-30).
- ERS: RF-16 (tipos A/B/C según emisor y receptor, punto de venta por terminal), RF-17 (estados de FE-15, conciliación), RF-18 (lote secuencial, reimpresión), RF-04 e IU-04 (tratamiento de IVA), IU-07, IS-03 (sidecar en `127.0.0.1:8085`, cuatro operaciones), nueva regla del tope de Consumidor Final.
- Roadmap de la etapa (enlace a este plan), `DER.mmd` y `MAPA_DEL_PROYECTO.md`.

### F1 — Dominio y persistencia del modelo (`Retail.Domain`, `Retail.Infrastructure`)
- Enums, `ComprobanteFiscal` (raíz), `ReceptorFiscal`, `DesgloseIva`, `ReglasComprobanteFiscal`, `TransicionComprobanteFiscalInvalidaException`, y los cambios de `ConfiguracionComercial`, `Articulo`, `DetalleVenta`, `Venta`, `Terminal` y `Cliente` (sección 5.2).
- **Persistencia del modelo (FE-29):** configuraciones Fluent API: `COMPROBANTES_FISCALES` (estado, foto del receptor, intentos, `rowversion`, índices únicos de FE-12 y de `id_venta`), `ARTICULOS.tratamiento_iva`, `DETALLES_VENTA.tratamiento_iva`, `TERMINALES.punto_venta` (índice único filtrado entre activas), columnas fiscales de `CONFIGURACION_COMERCIAL`; se quita `VENTAS.estado_fiscal`. Migración `FacturacionElectronica` (artículos y renglones existentes en `Gravado21`).
- **Tests:** tabla completa de `DeterminarTipo`; desglose (el ejemplo de 5.3, residuo de centavos, solo exentos, Factura C, descuento total); cada transición válida e inválida; derivadas que heredan el tratamiento; RI sin CUIT; punto de venta fuera de rango; integración con base real (índices únicos, conflicto de `rowversion`, migración sobre datos existentes).

### F2 — Aplicación (`Retail.Application`)
- `FiscalService`, DTOs de `DTOs/Fiscal/` rehechos, validadores de datos fiscales y punto de venta, y los cambios en `VentaService`, `ConfiguracionComercialService`, `TerminalService` y `ArticuloService` (sección 7).
- **Tests** (NSubstitute sobre `IArcaClient`): autorizado; rechazado; no enviado; incierto que la conciliación encuentra; incierto que no existe y se reenvía; 10016 sobre N propio; talonario limpio antes de reservar; rearmado de un rechazado con tipo nuevo; cambio de datos fiscales bloqueado; cobro bloqueado por FE-10, FE-20 y FE-21; la venta se confirma aunque ARCA falle.

### F3 — Infraestructura (`Retail.Infrastructure`)
- `ArcaClient` reescrito (sección 6), `ArcaOptions` (FE-25) y `MockArcaClient` (FE-26).
- Consulta de la consola con `AsNoTracking` y proyección a DTO (Ley 8).
- **Tests:** `ArcaClient` con un `HttpMessageHandler` falso (cada fila de 6.2, `production` booleano, códigos AFIP); `MockArcaClient` (10016 y "autoriza pero no responde").

### F4 — Cobro y ticket
- `VentaService` llama a `EmitirAsync` con el presupuesto de tiempo y arma `VentaResponseDto` con los datos fiscales.
- `FileDebugTicketPrinterService`: encabezado fiscal desde `ConfiguracionComercial` (FE-03), tipo y número, CAE, vencimiento, URL del QR (RG 4892), IVA contenido en la B, leyenda "No válido como factura" en contingencia (FE-22).
- **Tests:** contenido de los tickets en `debug-tickets` para A, B, C y contingencia; una falla de ARCA no impide imprimir.

### F5 — UI (`Retail.App`)
- `ArticuloFormDialog`: selector de IVA (deshabilitado en las derivadas).
- `AjustesView`: sección "Datos fiscales" (Gerente: condición, CUIT, tope de Consumidor Final) junto a la de precios; aviso cuando el cambio está bloqueado (FE-04).
- Asignación del punto de venta de cada terminal (Gerente), en el lugar donde hoy se administran las terminales.
- `ConsolaFiscalView` + `ConsolaFiscalViewModel` (IU-07, FE-23), registrada en la navegación para el Gerente.
- POS: indicador "Autorizando con ARCA…" durante la emisión, mensajes de FE-10, FE-20 y FE-21, y aviso de contingencia al terminar.
- Indicador de salud del servicio fiscal en la barra de estado. Es zona compartida (Ley 10): el cambio a `MainWindow` es mínimo y pasa por `MainViewModel`.
- Opcional (FE-09): acción masiva "Cambiar IVA".
- **Tests:** ViewModels, humo STA, capturas Light/Dark y `audit-xaml.ps1`. Antes, leer `SISTEMA_DE_DISENO.md` y la galería.

### F6 — Despliegue del sidecar
- `package-lock.json` y `.gitignore` (`node_modules/`) en `src/Retail.Sidecar/`.
- `ProcesoSidecarHostedService` (FE-24) en Infraestructura, con tests de la decisión de arranque (sano, caído, *mock*).
- Instalador y CI: `npm ci && npm run bundle` y copia de `node.exe` portable junto a la App. Antes, leer `SISTEMA_DE_CI_CD.md`.
- Guía para el Gerente: alta del certificado y de los puntos de venta en ARCA (homologación y producción).

### F7 — Cierre
- Verificación Release completa (AGENTS.md), prueba manual de la sección 12, mapa y PR.
- Propuesta de nota para `wiki/05-casos-de-uso-y-flujos/` y `wiki/06-vademecum-defensa-tecnica/` (conciliación e idempotencia).

---

## 10. Riesgos

| ID | Riesgo | Mitigación |
| :--- | :--- | :--- |
| R-1 | Dos llamadas a ARCA por venta (último número + CAE) alargan el cobro | Presupuesto de tiempo (FE-11). Alternativa descartada por ahora: una secuencia local por talonario, que duplica la fuente de verdad de la numeración |
| R-2 | Un `Incierto` sin resolver bloquea su talonario (FE-13) | Con Internet se resuelve con una consulta; si persiste, el indicador de salud y la consola lo muestran |
| R-3 | Nombres de propiedades del SDK no verificados (M-1) | Prueba de los cuatro endpoints en homologación antes de F4 |
| R-4 | H-1 y H-2 del sidecar generan contingencias falsas | Se informan al mantenedor; Retail las tolera como `Incierto` y concilia |
| R-5 | Al migrar, todos los artículos quedan en 21 % y los libros facturan mal | Aviso en la guía de F6; acción masiva de FE-09 si hace falta |
| R-6 | Regla del receptor monotributista no confirmada (FE-05) | Regla única con test: cambiarla es una línea |
| R-7 | Certificado o clave privada versionados por error | Rutas absolutas fuera del repositorio (FE-25); `appsettings.json` del repo sin rutas reales |

---

## 11. Fuera de Alcance

- **Notas de crédito.** Hoy no existe anulación ni devolución de ventas. Si se agregan, una venta facturada se anula con nota de crédito (`CbteTipo` 3, 8 o 13 con `CbtesAsoc`), nunca con baja lógica.
- Libros de IVA Ventas y Compras, percepciones y retenciones de Ingresos Brutos.
- Impresión del QR como imagen en una impresora térmica real (Ley 6).
- Factura M, moneda extranjera y emisor Exento (FE-02).

---

## 12. Prueba Manual (homologación ARCA)

1. Certificado de homologación y punto de venta de prueba dados de alta; `UseMockArca: false` y `Produccion: false`.
2. Venta a Consumidor Final con un artículo 21 % y uno exento → Factura B con CAE; comparar el desglose con el comprobante consultado.
3. Venta a un cliente RI → Factura A. Con el emisor Monotributo → Factura C.
4. Desconectar la red y cobrar → venta confirmada, ticket "No válido como factura", estado `PendienteDeEmision`.
5. Detener el sidecar durante una solicitud → `Incierto`; reconectar y reintentar desde la consola → se autoriza **sin duplicar** (verificar el último número en ARCA).
6. Cliente RI con CUIT inválido → `Rechazado`; corregir el cliente y reintentar → autorizado.
7. Dos terminales con puntos de venta distintos cobrando a la vez → ambas autorizadas, sin 10016.

---

## 13. Preguntas de Defensa Anticipadas

* **¿Por qué la venta no espera al CAE para confirmarse?** Porque ARCA no participa de la transacción de SQL Server: no se puede hacer *rollback* de un CAE, y un corte de Internet no puede impedir vender (RF-17).
* **¿Qué pasa si ARCA autoriza pero la respuesta se pierde?** El comprobante queda `Incierto` con su número reservado y guardado. Antes de reintentar se consulta ese número: si existe, se toma su CAE sin emitir otra factura. El número funciona como clave de idempotencia.
* **¿Por qué `ErrorFiscalReintentable` se dividió en dos estados?** Porque "seguro que no se emitió" (se reintenta directamente) y "no se sabe" (hay que consultar primero) piden tratamientos opuestos. Confundirlos produce facturas duplicadas.
* **¿Qué garantiza que dos terminales no usen el mismo número?** La regla del próximo número de ARCA (10016) y el índice único de la base. El punto de venta por terminal no es una garantía de corrección sino de fluidez: evita los rechazos.
* **¿Por qué la condición fiscal está en la base y el certificado en `appsettings.json`?** La condición es una regla del comercio compartida por todas las cajas (D-38); el certificado y el entorno son configuración de cada equipo.
* **¿Por qué el IVA se copia en el renglón de venta?** Por inmutabilidad histórica: un reintento tardío reproduce lo que se cobró, aunque el artículo haya cambiado.
* **¿Por qué `ComprobanteFiscal` dejó de ser parte del agregado `Venta`?** Porque su ciclo de vida es independiente: la venta es inmutable al confirmarse y el comprobante cambia días después, desde otra terminal. Se referencian por identidad.
