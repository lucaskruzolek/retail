# Módulo 5.6: Plan de Diseño — Consulta del Padrón de ARCA

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Etapa:** 5 (Presupuestos y ARCA) | **Responsable:** Lucas Kruzolek | **Rama propuesta:** `feat/consulta-padron`, que sale de `main` después del merge del PR #89
**Depende de:** Módulo 5.2 (sidecar, `IArcaClient`, `ConfiguracionComercial` con CUIT, FE-31) | **Decisiones:** PA-01 a PA-16 | **Fases:** N0 a N6
**Requisitos nuevos (propuestos):** RF-34 | **Requisitos modificados:** IS-03, IU-09

> **Estado del documento:** las decisiones PA-01 a PA-16 fueron aprobadas por el estudiante el 2026-12-01 (PA-05 queda a confirmar con el contador).

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| N0 | Documentación: este plan, revisión de FE-01, ERS (RF-34, IS-03, IU-09), roadmap de la etapa, mapa, CI/CD y guía de facturación | ✅ Hecha (2026-12-01) |
| N1 | Sidecar 1.2.0: endpoint `/v1/padron` y prueba manual en homologación con un CUIT real | ✅ Hecha (2026-12-01); falta la prueba en homologación (requiere autorizar `ws_sr_constancia_inscripcion` en WSASS) |
| N2 | Aplicación: `IPadronService`, `PadronService`, DTOs y nuevo método de `IArcaClient` | ✅ Hecha (2026-12-01) |
| N3 | Infraestructura: `ArcaClient.ConsultarPadronAsync`, traductor de la respuesta y `MockArcaClient` | ✅ Hecha (2026-12-01) |
| N4 | UI: botón **Consultar en ARCA** en `ClienteFormDialog` y estado de la consulta | ✅ Hecha (2026-12-01) |
| N5 | Cierre: verificación selectiva, capturas, mapa y PR | ✅ Hecha (2026-12-01): auditoría XAML, Release 0 advertencias, Dominio 1163, Aplicación 1482, App 2147, Integración 836 (sin Backups ni Rendimiento), format limpio; PR a pedido del estudiante |

N2 y N3 se entregan **juntas** por la misma razón que FE-32: N2 agrega un método a `IArcaClient`, y sin N3 la solución no compila.

---

## 2. Problema

Hoy el formulario de cliente (IU-09) se completa **a mano**: razón social, domicilio fiscal y condición frente al IVA. Esa condición decide el tipo de factura (FE-05: un Responsable Inscripto recibe **A**; cualquier otro, **B**). Un error de tipeo o un dato desactualizado tiene consecuencias fiscales:

| Error de carga | Consecuencia |
| :--- | :--- |
| Se carga como Consumidor Final a un Responsable Inscripto | Se emite una Factura B a quien necesitaba una A: no puede computar el crédito fiscal y pide otra factura |
| Se carga como Responsable Inscripto a un monotributista | Se emite una Factura A indebida |
| CUIT con un dígito cambiado que igual pasa el módulo 11 | ARCA rechaza el comprobante y la venta queda en la Consola Fiscal (FE-17) |
| El cliente cambió de categoría (monotributo → RI) | El sistema sigue facturando con la condición vieja |

FE-21 detecta parte de esto, pero **recién en el cobro**. La consulta del padrón lleva la verificación al **momento de la carga**, que es donde corresponde: el dato se valida en la frontera, no cuando ya hay un cliente esperando en el mostrador.

### Qué cambió respecto del análisis de viabilidad

El análisis anterior encontraba un bloqueo en **FE-01**: el sidecar figuraba como componente externo y Retail no lo modificaba. El estudiante aclaró que el sidecar es un **microservicio propio**, desarrollado para otro proyecto, y que `src/Retail.Sidecar` es **una copia adaptada a Retail**. Por eso se puede modificar (PA-01) y la alternativa de llamar a ARCA directamente desde .NET deja de tener sentido.

---

## 3. Diagnóstico del Andamiaje Existente

| Pieza | Estado actual | Qué se hace |
| :--- | :--- | :--- |
| [`src/Retail.Sidecar/src/index.ts`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Sidecar/src/index.ts) | 4 endpoints (`/health`, `/v1/facturar`, `/v1/ultimo-autorizado`, `/v1/consultar-comprobante`). `crearArca` y `responderError` son reutilizables | Se agrega `/v1/padron` (PA-04) |
| `@arcasdk/core` 1.3.1 | Ya trae `registerInscriptionProofService.getTaxpayerDetails(cuit)` (constancia de inscripción) y los servicios del padrón A4, A5, A10 y A13 | **Sin dependencias nuevas**: solo se usa lo que ya está instalado |
| [`IArcaClient`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Application/Interfaces/Infrastructure/IArcaClient.cs) | Puerto hacia el sidecar; nunca lanza por fallas de red y distingue lo cierto de lo incierto | Suma `ConsultarPadronAsync` (PA-08) |
| [`ArcaClient`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/ExternalServices/ArcaSdk/ArcaClient.cs) | Envía certificado, clave y entorno en cada pedido; usa `PostAsync<T>` y `TimeoutSeconds` | Implementa el método nuevo con la misma mecánica |
| [`MockArcaClient`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/ExternalServices/ArcaSdk/MockArcaClient.cs) | Emula talonarios y escenarios de falla | Suma un padrón en memoria (PA-12) |
| [`ReglasDocumento.EsCuitValido`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Common/ReglasDocumento.cs) | Valida prefijo y dígito verificador (módulo 11) | Se reutiliza antes de consultar (PA-07) |
| [`CondicionIvaEnum`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Domain/Enums/CondicionIvaEnum.cs) | `ConsumidorFinal`, `ResponsableInscripto`, `Monotributo`, `Exento` | Sin cambios: es el destino de la traducción (PA-05) |
| [`ClienteFormViewModel`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/ViewModels/Clientes/ClienteFormViewModel.cs) | Sin servicios: lo crea `ClienteDialogService` con `new` y guarda por un callback `OnGuardarAsync` | Recibe `IPadronService` por constructor (PA-13) |
| [`ClienteFormDialog.xaml`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Views/Dialogs/ClienteFormDialog.xaml) | Campos de tipo y número de documento, razón social, condición de IVA y domicilio | Botón y mensaje de estado junto al documento (PA-14) |
| `Retail.Domain` | — | **Sin cambios**, sin migración y sin tablas nuevas (PA-11) |

---

## 4. Decisiones

| ID | Decisión | Estado | Fundamento |
| :--- | :--- | :---: | :--- |
| PA-01 | **Se revisa FE-01.** El sidecar es un microservicio del estudiante; `src/Retail.Sidecar` es una copia adaptada a Retail que **se modifica en este repositorio**, con versión propia (pasa a **1.2.0**). Su rol arquitectónico no cambia: sigue siendo la **capa anticorrupción** entre Retail y ARCA | Cerrada (2026-12-01) | La restricción de FE-01 partía de un supuesto equivocado (proveedor externo). Lo que se conserva es el **límite**, no la propiedad: Retail habla HTTP con su contrato y no conoce SOAP, WSAA ni certificados |
| PA-02 | Servicio de ARCA: **constancia de inscripción** (`ws_sr_constancia_inscripcion`, `registerInscriptionProofService`) | Cerrada (2026-12-01) | Es el único que informa **impuestos y régimen de monotributo**, que es lo que define la condición de IVA. El A13 solo devuelve datos de identidad y domicilio; el A5 es su antecesor |
| PA-03 | **Separación de responsabilidades en la traducción:** el sidecar **aplana** la respuesta del SDK (sin reglas de negocio) y `ArcaClient` (C#) la **interpreta** y la traduce a enums del dominio | Cerrada (2026-12-01) | Mismo criterio que FE-27. Además, la interpretación queda en C# y se prueba con xUnit; el sidecar no tiene suite de pruebas y agregarle una sumaría dependencias |
| PA-04 | **Contrato del endpoint** `POST /v1/padron` (sección 6). Sin cola en serie: es una lectura que no toca la numeración | Cerrada (2026-12-01) | `enSerie` existe para proteger los talonarios; una consulta del padrón no compite con ninguno |
| PA-05 | **Reglas de interpretación de la condición de IVA** (orden de precedencia): (1) adherido al monotributo → `Monotributo`; (2) impuesto 30 (IVA) activo → `ResponsableInscripto`; (3) impuesto 32 (IVA exento) activo → `Exento`; (4) ninguno → `ConsumidorFinal` | Cerrada (2026-12-01), a confirmar con el contador, igual que FE-05 | Un monotributista no tiene el impuesto 30. Quien no está inscripto en IVA ni en el monotributo es, para la factura, un consumidor final (Factura B). Cada regla queda con su test |
| PA-06 | **Razón social y domicilio:** una persona jurídica usa `razonSocial`; una persona física, `apellido, nombre`. El domicilio es el **fiscal**, con el formato `dirección, localidad, provincia` y recortado a la longitud máxima de `Cliente` | Cerrada (2026-12-01) | Es lo que exige la factura A (RG 1415) y lo que el cliente espera ver impreso |
| PA-07 | **La consulta solo se habilita con tipo de documento CUIT y un CUIT válido** según `ReglasDocumento.EsCuitValido`. DNI y CUIL quedan fuera (sección 11) | Cerrada (2026-12-01) | Validar el dígito verificador **antes** de salir a la red evita consultas inútiles y da un mensaje inmediato. Se reutiliza la regla del dominio en lugar de duplicarla en un validador de un solo campo |
| PA-08 | Se suma `ConsultarPadronAsync` al puerto **existente** `IArcaClient`, en lugar de crear un puerto nuevo | Cerrada (2026-12-01) | Un puerto por sistema externo: comparte `HttpClient`, opciones, supervisor del sidecar y la regla "nunca lanza por fallas de red". **Alternativa descartada:** `IPadronClient` separado por ISP; agrega una interfaz y un registro de DI para un único método, contra la regla de cero abstracciones no pedidas |
| PA-09 | **Servicio de aplicación propio**, `PadronService : IPadronService`, y no un método más en `ClienteService` | Cerrada (2026-12-01) | Necesita el CUIT del comercio (`ConfiguracionComercial`) y el `IArcaClient`, dos dependencias que `ClienteService` no tiene ni necesita para el ABM. Responsabilidad única |
| PA-10 | **La consulta sugiere, nunca guarda:** precarga el formulario y el usuario confirma con **Guardar**, que sigue el camino de siempre (`ClienteService` + `FluentValidation` + invariantes de `Cliente`) | Cerrada (2026-12-01) | ARCA es una fuente de datos, no la fuente de verdad del sistema. El usuario puede corregir lo que llegó y cancelar el diálogo para descartar todo |
| PA-11 | **Sin persistencia**: no se guarda la fecha de verificación ni una caché de consultas, y no hay migración | Cerrada (2026-12-01) | YAGNI. Ningún RF pide auditar la verificación. Si después se quiere, es una columna en `Cliente` |
| PA-12 | **`MockArcaClient` con padrón en memoria:** algunos CUIT de muestra (un RI, un monotributista, un exento, una clave inactiva) y los escenarios **no encontrado** y **caído** | Cerrada (2026-12-01) | Permite probar la UI y la demo sin certificados (Ley 6) |
| PA-13 | `ClienteFormViewModel` recibe `IPadronService` por constructor desde `ClienteDialogService`, con el mismo patrón de *scope* que usa para el modal de cobranza | Cerrada (2026-12-01) | El VM sigue siendo instanciable en tests con un sustituto (NSubstitute). **Alternativa descartada:** un callback `Func<...>` como `OnGuardarAsync`; con dos resultados posibles y un estado de disponibilidad se vuelve más difícil de leer que la interfaz |
| PA-14 | **UI:** botón **Consultar en ARCA** junto al número de documento y un mensaje de estado debajo: éxito (con la condición y el estado de la clave), advertencia (clave inactiva o datos parciales) o error (ARCA no disponible). Se muestra también al **modificar** un cliente, para actualizar una condición vieja | Cerrada (2026-12-01) | El caso "el cliente cambió de categoría" de la sección 2 solo se resuelve si la consulta existe también en la edición |
| PA-15 | **ARCA nunca bloquea la carga:** sin conexión, sin certificado o con el sidecar caído, el formulario sigue editable y el mensaje sugiere cargar los datos a mano. La consulta usa `ArcaOptions.TimeoutSeconds` y se cancela si se cierra el diálogo | Cerrada (2026-12-01) | Mismo principio que RF-17 para la venta. La espera es `async` (Ley 4) |
| PA-16 | **Disponibilidad:** el botón aparece solo con la facturación activa (CUIT del comercio cargado, FE-31). Lo usan el Cajero y el Gerente | Cerrada (2026-12-01) | Sin CUIT del comercio no hay en nombre de quién consultar. El Cajero da de alta clientes en el mostrador (ERS, roles), que es justo donde el dato importa |

---

## 5. Flujo

```mermaid
sequenceDiagram
    actor U as Cajero / Gerente
    participant VM as ClienteFormViewModel
    participant PS as PadronService (Aplicación)
    participant CFG as ConfiguracionComercial
    participant AC as ArcaClient (Infraestructura)
    participant SC as Sidecar /v1/padron
    participant ARCA as ws_sr_constancia_inscripcion

    U->>VM: Elige CUIT, tipea el número
    VM->>VM: ReglasDocumento.EsCuitValido (PA-07)
    U->>VM: Consultar en ARCA
    VM->>PS: ConsultarAsync(cuit, ct)
    PS->>CFG: CUIT del comercio (FE-31)
    PS->>AC: ConsultarPadronAsync(cuitEmisor, cuit, ct)
    AC->>SC: POST JSON (cert, key, production, cuitConsultado)
    SC->>ARCA: getTaxpayerDetails(cuit) (SOAP + WSAA)
    ARCA-->>SC: datosGenerales, datosRegimenGeneral, datosMonotributo
    SC-->>AC: respuesta aplanada (PA-03)
    AC->>AC: Traduce a CondicionIvaEnum y arma razón social y domicilio (PA-05, PA-06)
    AC-->>PS: ResultadoConsultaPadronDto
    PS-->>VM: resultado
    alt Encontrado
        VM-->>U: Precarga el formulario y muestra la condición (PA-10)
    else No encontrado
        VM-->>U: "ARCA no tiene registrado ese CUIT"
    else No disponible
        VM-->>U: "No se pudo consultar ARCA; cargá los datos a mano" (PA-15)
    end
    U->>VM: Guardar (camino de siempre)
```

### Estados de la consulta en el formulario

```mermaid
stateDiagram-v2
    [*] --> Deshabilitada: tipo ≠ CUIT, CUIT inválido o facturación inactiva
    Deshabilitada --> Lista: CUIT válido
    Lista --> Consultando: clic en Consultar en ARCA
    Consultando --> Precargado: Encontrado
    Consultando --> ConAdvertencia: Encontrado con clave inactiva o datos parciales
    Consultando --> SinResultado: No encontrado
    Consultando --> Error: No disponible
    Precargado --> Lista: se edita el CUIT
    ConAdvertencia --> Lista: se edita el CUIT
    SinResultado --> Lista: se edita el CUIT
    Error --> Consultando: reintentar
```

---

## 6. Contrato del Sidecar (1.2.0)

### `POST /v1/padron`

**Pedido** (igual que los demás endpoints, más el CUIT consultado):

```json
{
  "cuit": "20111111112",
  "cert": "C:\\RetailData\\Fiscal\\cert.crt",
  "key": "C:\\RetailData\\Fiscal\\clave.key",
  "production": false,
  "cuitConsultado": "30712345678"
}
```

**Respuestas:**

| Caso | HTTP | Cuerpo |
| :--- | :---: | :--- |
| Encontrado | 200 | `{ "success": true, "encontrado": true, "contribuyente": { ... } }` |
| ARCA responde que no existe | 200 | `{ "success": true, "encontrado": false, "motivo": "..." }` |
| Parámetros inválidos | 400 | `responderError` con `HttpError` |
| Red, WSAA, SOAP o certificado | 500 | `responderError` (con `resultadoCierto: false`, inofensivo en una lectura) |

**`contribuyente`** (aplanado, sin interpretación, PA-03):

```json
{
  "tipoPersona": "JURIDICA",
  "estadoClave": "ACTIVO",
  "razonSocial": "LIBRERIA EJEMPLO SRL",
  "nombre": null,
  "apellido": null,
  "domicilioFiscal": { "direccion": "SAN MARTIN 456", "localidad": "CORDOBA", "codigoPostal": "5000", "provincia": "CORDOBA" },
  "idImpuestosActivos": [30, 10, 11],
  "esMonotributista": false,
  "errores": []
}
```

`errores` refleja `errorConstancia`. ARCA lo informa también cuando la persona existe pero tiene inscripciones incompletas; en ese caso sale `encontrado: true` con advertencias, y `ArcaClient` lo muestra como **ConAdvertencia**.

> **A verificar en N1:** la forma exacta de `datosRegimenGeneral` y `datosMonotributo` que devuelve `@arcasdk/core` 1.3.1, porque el SDK los tipa como `any`. N1 guarda una respuesta real anonimizada como **fixture** para las pruebas de N3.

---

## 7. Contratos de Aplicación (N2)

| Archivo | Contenido |
| :--- | :--- |
| `Interfaces/Services/IPadronService.cs` (nuevo) | `Task<bool> EstaDisponibleAsync(ct)` (PA-16) y `Task<ResultadoConsultaPadronDto> ConsultarAsync(string cuit, ct)` |
| `Services/PadronService.cs` (nuevo) | Normaliza y valida el CUIT con `ReglasDocumento`, lee el CUIT del comercio, delega en `IArcaClient`. Si la facturación está inactiva, devuelve *No disponible* sin salir a la red |
| `DTOs/Fiscal/ResultadoConsultaPadronDto.cs` (nuevo) | `Estado` (`Encontrado`, `NoEncontrado`, `NoDisponible`), `Datos` (`DatosPadronDto?`), `Advertencias`, `Motivo` |
| `DTOs/Fiscal/DatosPadronDto.cs` (nuevo) | `RazonSocialONombre`, `CondicionIva` (`CondicionIvaEnum`), `DomicilioFiscal`, `ClaveActiva` |
| `DTOs/Fiscal/EstadoConsultaPadronEnum.cs` (nuevo) | Los tres estados |
| `Interfaces/Infrastructure/IArcaClient.cs` (modificado) | `Task<ResultadoConsultaPadronDto> ConsultarPadronAsync(string cuitEmisor, string cuitConsultado, ct)` (PA-08) |
| `DependencyInjection` de Aplicación (modificado) | Registro de `IPadronService` |

---

## 8. Plan por Fase

### N0 — Documentación
- Este plan.
- `etapa-5-modulo-5.2-facturacion.md`: nota en FE-01 que remite a PA-01.
- [`SISTEMA_DE_CI_CD.md`](file:///c:/Users/lucas/Proyectos/retail/docs/SISTEMA_DE_CI_CD.md) §sidecar: quitar "se modifica solo por su mantenedor (FE-01)" y describir cómo versionar la copia.
- ERS: **RF-34** (consulta del padrón al cargar o modificar un cliente), **IS-03** (cinco operaciones: suma la consulta del padrón), **IU-09** (botón y estado) y la fila de la matriz de trazabilidad.
- `etapa-5-presupuestos-arca.md`: sección del Módulo 5.6.
- [`guia-facturacion-arca.md`](file:///c:/Users/lucas/Proyectos/retail/docs/guia-facturacion-arca.md): autorizar `ws_sr_constancia_inscripcion` en WSASS (homologación) y en el Administrador de Relaciones (producción) para el mismo certificado.
- `MAPA_DEL_PROYECTO.md`: los archivos nuevos.

### N1 — Sidecar (`src/Retail.Sidecar`)
1. `index.ts`: función `aplanarContribuyente(info)` y endpoint `/v1/padron` reutilizando `crearArca`, `enteroRequerido` (o una validación de 11 dígitos) y `responderError`.
2. `package.json`: versión 1.2.0; `npm install` para regenerar `package-lock.json`.
3. `npm run bundle` (lo verifica también `ci.yml`).
4. **Prueba manual en homologación** con el certificado de la PC: un CUIT RI, uno monotributista y uno inexistente. Se guarda una respuesta anonimizada como fixture.

### N2 + N3 — Aplicación e Infraestructura (entrega conjunta)
- N2: archivos de la sección 7.
- N3:
  - `ArcaClient.ConsultarPadronAsync`: `PostAsync<RespuestaPadron>("v1/padron", ...)`, y ante timeout o 5xx, *No disponible*.
  - `TraductorPadronArca.cs` (nuevo, `internal static`, en `ExternalServices/ArcaSdk/`): PA-05 y PA-06. Es el único lugar que conoce los códigos de impuesto de ARCA, igual que `CodigosArca.cs`.
  - `MockArcaClient`: padrón en memoria (PA-12).

**Pruebas:**

| Suite | Pruebas |
| :--- | :--- |
| `Retail.Application.UnitTests` | `PadronServiceTests`: CUIT inválido → *No disponible* sin llamar al cliente; facturación inactiva → *No disponible*; delega con el CUIT del comercio; normaliza `30-71234567-8` |
| `Retail.Infrastructure.IntegrationTests` | `TraductorPadronArcaTests`: una prueba por regla de PA-05 y PA-06, incluida la precedencia del monotributo sobre el impuesto 30 y el recorte del domicilio. `ArcaClientTests`: cuerpo enviado (`production` como booleano JSON, M-4), 200 encontrado y no encontrado, 500 y timeout → *No disponible*. `MockArcaClientTests`: los escenarios de PA-12 |

### N4 — UI (`Retail.App`)
Antes de maquetar: leer [`SISTEMA_DE_DISENO.md`](file:///c:/Users/lucas/Proyectos/retail/docs/SISTEMA_DE_DISENO.md) y [`StyleGalleryView.xaml`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Views/Dev/StyleGalleryView.xaml) (Ley 9). Ícono de BoxIcons.
- `ClienteFormViewModel`: constructor con `IPadronService`; `ConsultarArcaCommand` (`AsyncRelayCommand` con `CanExecute` según PA-07 y PA-16); propiedades `EstadoConsultaArca` y `MensajeConsultaArca`; al recibir *Encontrado*, completa razón social, condición de IVA y domicilio.
- `ClienteDialogService`: resuelve `IPadronService` en un *scope* y lo pasa al VM (crear y modificar).
- `ClienteFormDialog.xaml`: botón y mensaje de estado con los estilos de severidad existentes.

**Pruebas:**

| Suite | Pruebas |
| :--- | :--- |
| `Retail.App.UnitTests` | `ClienteFormViewModelTests`: el comando está deshabilitado con DNI o CUIT inválido; *Encontrado* precarga los tres campos; *No disponible* no toca lo tipeado; editar el CUIT vuelve a *Lista*. **Cuidado:** `AsyncRelayCommand.ExecuteAsync` no consulta `CanExecute`; probar `CanExecute` por separado |
| `AppSmokeTests` | El diálogo sigue instanciándose (ahora con el sustituto de `IPadronService`) |
| `VistaSnapshotTests` | Capturas del formulario con el estado *Precargado* y *Error*, en Light y Dark |

Más `scripts/audit-xaml.ps1`.

### N5 — Cierre
Verificación selectiva según el diff (tabla de AGENTS.md): Dominio y Aplicación, App con `audit-xaml.ps1`, e Integración sin Backups ni Rendimiento. `dotnet format --verify-no-changes`. Mapa actualizado. PR solo a pedido del estudiante.

---

## 9. Riesgos

| ID | Riesgo | Mitigación |
| :--- | :--- | :--- |
| R-1 | El certificado no tiene autorizado `ws_sr_constancia_inscripcion` | El error de ARCA se muestra tal cual (como M-2) y la guía explica cómo autorizarlo |
| R-2 | En homologación, la constancia solo responde para algunos CUIT | Probar con los CUIT que respondan en N1; la UI y la demo usan `MockArcaClient` |
| R-3 | La interpretación de PA-05 no coincide con un caso real (por ejemplo, IVA no alcanzado) | Reglas aisladas en `TraductorPadronArca` con un test por caso; confirmarlas con el contador |
| R-4 | **H-1** del sidecar: dos pedidos simultáneos que piden un ticket WSAA a la vez | Afecta poco: la constancia usa un ticket WSAA **distinto** al de `wsfe`. Si falla, sale *No disponible* y se reintenta |
| R-5 | **H-2** del sidecar: una llamada sin timeout queda colgada | El `HttpClient` de `ArcaClient` corta a los `TimeoutSeconds`. La consulta no usa `enSerie`, así que no bloquea talonarios |
| R-6 | La respuesta del SDK cambia de forma (está tipada como `any`) | Fixture real en N1 y `package-lock.json` fijado |

Con PA-01, H-1 y H-2 dejan de ser "informar al mantenedor" y pasan a ser **mejoras posibles del propio sidecar**. Quedan fuera de este módulo (sección 11) para no mezclar el cambio con la emisión de facturas.

---

## 10. Archivos Afectados

| Capa | Nuevos | Modificados |
| :--- | :--- | :--- |
| Sidecar | — | `src/index.ts`, `package.json`, `package-lock.json` |
| Dominio | — | — |
| Aplicación | `IPadronService`, `PadronService`, `ResultadoConsultaPadronDto`, `DatosPadronDto`, `EstadoConsultaPadronEnum` | `IArcaClient`, registro de DI |
| Infraestructura | `TraductorPadronArca` | `ArcaClient`, `MockArcaClient` |
| App | — | `ClienteFormViewModel`, `ClienteDialogService`, `ClienteFormDialog.xaml` |
| Tests | `PadronServiceTests`, `TraductorPadronArcaTests`, fixture JSON | `ArcaClientTests`, `MockArcaClientTests`, `ClienteFormViewModelTests`, `AppSmokeTests`, `VistaSnapshotTests` |
| Docs | Este plan | ERS, roadmap de la etapa, plan 5.2 (FE-01), CI/CD, guía ARCA, mapa |

---

## 11. Fuera de Alcance

- **Búsqueda por DNI** (`getTaxIDByDocument` del padrón A13): exige autorizar otro servicio y puede devolver varios CUIT.
- **Verificación masiva** de los clientes ya cargados (`getTaxpayersDetails` en lote).
- **Guardar la fecha de verificación** en `Cliente` (PA-11).
- **Consulta del padrón para proveedores**: sería útil para el Libro IVA Compras, que también está fuera de alcance.
- **Endurecimiento del sidecar** (H-1: una instancia de `Arca` compartida por CUIT; H-2: timeout de transporte): mejoras propias para un módulo aparte.

---

## 12. Preguntas de Defensa Anticipadas

1. **¿Por qué la consulta no guarda el cliente directamente?** Porque ARCA es una fuente de datos externa y no la fuente de verdad del sistema. El guardado pasa siempre por `FluentValidation` y por las invariantes de `Cliente` (PA-10).
2. **¿Por qué la traducción de códigos de impuesto está en Infraestructura y no en el Dominio?** Porque son vocabulario de ARCA. El dominio solo conoce `CondicionIvaEnum`; si ARCA cambia sus códigos, cambia un archivo de la capa anticorrupción (FE-27, PA-03).
3. **¿Por qué el sidecar aplana la respuesta y C# la interpreta?** Porque la interpretación es la parte con reglas, y debe tener pruebas en la misma suite xUnit que el resto del sistema.
4. **Si ahora el sidecar se puede modificar, ¿sigue siendo una capa anticorrupción?** Sí. Ser la capa anticorrupción es un **rol**, no depende de quién la mantenga: aísla el modelo de Retail del protocolo SOAP, de WSAA y de los certificados (PA-01).
5. **¿Por qué no se reusa `enSerie` en el endpoint nuevo?** Porque protege la numeración correlativa de un talonario, y una consulta del padrón no toca ninguna.
6. **¿Qué pasa si ARCA no responde?** El formulario queda editable y la carga sigue siendo manual, con el mismo principio de RF-17: un servicio externo nunca detiene la operación del comercio (PA-15).
7. **¿Por qué un método más en `IArcaClient` y no un puerto nuevo, si ISP recomienda interfaces chicas?** Es un *trade-off*. El puerto representa a un sistema externo y comparte la infraestructura de conexión. Partirlo agregaría una abstracción para un solo método, y ningún cliente actual sufre por la interfaz más grande (PA-08).
