# Guía del Gerente: puesta en marcha de la facturación electrónica (ARCA)

**Audiencia:** el Gerente de la librería (o quien lo asiste en la instalación).
**Alcance:** módulo 5.2. Tipos de comprobante A, B y C con CAE, un punto de venta por terminal y facturación en contingencia.
**Referencias técnicas:** [`etapa-5-modulo-5.2-facturacion.md`](roadmap/etapa-5-modulo-5.2-facturacion.md) (decisiones FE-xx) y [`SISTEMA_DE_CI_CD.md`](SISTEMA_DE_CI_CD.md) (cómo viaja el servicio fiscal en el paquete).

> **Importante.** Los nombres de los menús y de los servicios de ARCA cambian de tanto en tanto. Esta guía describe el recorrido general; si una pantalla de ARCA no coincide, busque el servicio por su nombre en el buscador de su Clave Fiscal. Haga **siempre primero la prueba completa en homologación** (el entorno de pruebas, sin validez fiscal) y recién después pase a producción.

## 1. Cómo funciona, en pocas líneas

```mermaid
flowchart LR
    POS[Retail POS] -->|HTTP local 127.0.0.1:8085| SC[Servicio fiscal<br/>sidecar.bundle.js + node.exe]
    SC -->|firma con certificado| ARCA[ARCA<br/>WSAA + WSFEv1]
    SC -. "no responde" .-> CONT[Contingencia:<br/>la venta se confirma igual<br/>y se factura después]
```

* Cada PC con Retail lanza **su propio** servicio fiscal al abrir la aplicación y lo cierra al salir. No hay nada que instalar ni ningún servicio de Windows que registrar; Node.js viaja dentro del paquete (carpeta `sidecar`).
* La venta **siempre se confirma**: si ARCA o el servicio fiscal no responden, el comprobante queda pendiente y se reintenta desde la **Consola Fiscal** (RF-17).
* El servicio fiscal no guarda secretos: el certificado se lee de su carpeta en cada solicitud.

## 2. Alta del certificado digital

El certificado identifica a su comercio ante ARCA. Hay uno para **homologación** y otro para **producción**; son distintos y se tramitan por separado. Se necesita Clave Fiscal nivel 3 o superior.

### 2.1 Generar la clave privada y el pedido de certificado (CSR) con OpenSSL

En una consola (PowerShell) con OpenSSL instalado. Reemplace los valores entre `<>`:

```powershell
# 1. Clave privada: NO se comparte con nadie y nunca se sube a ARCA.
openssl genrsa -out retail-homologacion.key 2048

# 2. Pedido de certificado (CSR). CN = alias que usted elige; serialNumber = "CUIT " + su CUIT sin guiones.
openssl req -new -key retail-homologacion.key `
  -subj "/C=AR/O=<Razon social>/CN=<alias>/serialNumber=CUIT <CUIT sin guiones>" `
  -out retail-homologacion.csr
```

Para producción repita los dos pasos con otros nombres de archivo (por ejemplo `retail-produccion.key` y `retail-produccion.csr`), **con una clave privada nueva**.

### 2.2 Homologación (WSASS)

1. Ingrese con su Clave Fiscal y adhiera el servicio **WSASS – Autogestión Certificados Homologación**.
2. En WSASS, **Nuevo certificado**: ingrese el alias y pegue el contenido del `.csr`. ARCA devuelve el certificado (`.crt`); guárdelo junto a su clave.
3. En el mismo servicio, **Crear autorización a servicio**: elija el alias, el servicio **`wsfe`** (Facturación Electrónica) y confirme. Sin este paso el certificado existe pero **no está autorizado** a facturar.
4. Para la **consulta del padrón** (botón *Consultar en ARCA* del formulario de cliente), cree una segunda autorización para el **mismo certificado**: servicio **`ws_sr_constancia_inscripcion`** (Consulta de constancia de inscripción). Si no está autorizado, el formulario muestra el error de ARCA y la carga del cliente sigue siendo manual; la facturación no se ve afectada.

### 2.3 Producción

1. Adhiera el servicio **Administración de Certificados Digitales**, cree el alias y suba el `.csr`; descargue el `.crt`.
2. Entre a **Administrador de Relaciones de Clave Fiscal** y cree una **Nueva relación**: servicio **ARCA – WebServices – Facturación Electrónica (`wsfe`)**, y como representante, el alias/certificado recién creado.
3. Para la **consulta del padrón**, cree otra **Nueva relación** con el servicio **`ws_sr_constancia_inscripcion`** (Consulta de constancia de inscripción) y el **mismo certificado** como representante. Sin esta relación, el formulario de cliente muestra el error de ARCA y la carga sigue siendo manual.

> **Regla práctica:** certificado y clave son un par. Si pierde la clave privada, el certificado no sirve: hay que repetir el trámite.

## 3. Alta de los puntos de venta (uno por terminal)

Cada caja necesita **su propio punto de venta**, para que dos terminales no compitan por la misma numeración (error 10016 de ARCA).

1. En ARCA, adhiera **Administración de puntos de venta y domicilios**.
2. **A/B/M de puntos de venta → Agregar.** Elija el sistema **«RECE para aplicativo y web services»** (RECE – Web Services). **No** use «Factura en línea» ni «Comprobantes en línea»: esos puntos de venta no se pueden usar desde un sistema.
3. Repita para cada terminal y anote el número que ARCA asigna a cada una.
4. Hágalo en **homologación y en producción**: los puntos de venta de uno no existen en el otro.

## 4. Dónde guardar el certificado y la clave

Guárdelos **fuera de la carpeta de la aplicación y fuera del repositorio**, en una carpeta propia del equipo:

```
C:\RetailData\Fiscal\
    retail-produccion.crt
    retail-produccion.key
```

* **Permisos:** que solo puedan leer la carpeta el usuario de Windows que usa Retail y los administradores. En PowerShell, como administrador:

  ```powershell
  icacls C:\RetailData\Fiscal /inheritance:r /grant:r "Administradores:(OI)(CI)F" "<USUARIO_DE_WINDOWS>:(OI)(CI)R"
  ```
* **Nunca** los copie a una carpeta compartida, a un correo, a un chat ni al repositorio de código. Si sospecha que se filtró la clave, revoque el certificado en ARCA y genere uno nuevo.
* Haga una copia de respaldo cifrada en un lugar seguro: sin la clave hay que repetir el trámite.
* Cada PC con terminal necesita su copia del par `.crt`/`.key` en su propio `C:\RetailData\Fiscal\`.

## 5. Configuración de `ArcaSettings`

El archivo `appsettings.json` viaja con la aplicación y **se pisa en cada actualización**. La configuración propia de cada PC va en `%ProgramData%\Retail\appsettings.local.json`, que se carga después y gana sobre el anterior (ver [`INSTALACION_MULTITERMINAL.md`](INSTALACION_MULTITERMINAL.md)). Ejemplo para **producción**:

```json
{
  "ArcaSettings": {
    "UseMockArca": false,
    "Produccion": true,
    "RutaCertificado": "C:\\RetailData\\Fiscal\\retail-produccion.crt",
    "RutaClavePrivada": "C:\\RetailData\\Fiscal\\retail-produccion.key"
  }
}
```

| Clave | Valor | Para qué sirve |
| :--- | :--- | :--- |
| `UseMockArca` | `false` | Con `true` (valor de fábrica) se usa un emulador y los CAE **no son reales**. Pase a `false` para facturar de verdad. |
| `Produccion` | `false` / `true` | `false` = homologación (pruebas); `true` = producción. |
| `RutaCertificado`, `RutaClavePrivada` | rutas **absolutas** | El par de la sección 4. Use `\\` dentro del JSON. |
| `RutaNode`, `RutaSidecar` | `sidecar\node.exe`, `sidecar\sidecar.bundle.js` | Ya vienen correctas en el paquete (relativas a la carpeta de la aplicación). No las toque. |
| `BaseUrl` | `http://127.0.0.1:8085` | Dirección local del servicio fiscal. Cambie el puerto solo si otro programa ya usa el 8085. |
| `EsperaArranqueSegundos` | `20` | Cuánto espera la aplicación a que el servicio fiscal responda al abrirse. |

Cierre y vuelva a abrir Retail para que tome los cambios.

## 6. Activar la facturación en Ajustes

La facturación **se activa cuando el Gerente carga el CUIT del comercio** (FE-31). Antes, las ventas se registran sin comprobante, como siempre.

1. **Ajustes → Datos fiscales** (solo el Gerente).
2. Cargue el **CUIT del emisor** y la **condición frente al IVA** (Responsable Inscripto, Monotributo, etc.). De la condición depende si se emiten facturas A/B o C.
3. Revise el **tope de Consumidor Final** (por defecto $ 10.000.000): por encima de ese total la factura exige identificar al cliente.
4. Guarde. Desde ese momento rigen las reglas de punto de venta por terminal, de tope y de CUIT del cliente.

> **Cambios posteriores:** mientras haya comprobantes sin autorizar (pendientes, inciertos o rechazados) no se puede cambiar el CUIT ni la condición (FE-04). Regularice primero la Consola Fiscal.

## 7. Asignar el punto de venta de cada terminal

En el lugar donde se administran las terminales, asigne a cada una el número de punto de venta dado de alta en la sección 3 (de 1 a 99999, **distinto para cada terminal**). **Una terminal sin punto de venta no puede cobrar** una vez activada la facturación: el sistema lo avisa antes de confirmar la venta.

## 8. Aviso: el IVA de los artículos tras la actualización (R-5)

Al actualizar a este módulo, **todos los artículos quedaron con IVA 21 %**. Los **libros y publicaciones exentos o con otra alícuota** deben corregirse **antes de facturar**, o las facturas saldrán con un impuesto equivocado:

1. Filtre el catálogo por rubro (libros, revistas, etc.) y revise la alícuota de cada artículo.
2. Corrija el IVA en la ficha de cada artículo (o con la acción masiva «Cambiar IVA», si su versión la incluye).
3. Consulte a su contador qué alícuota corresponde a cada rubro antes de cambiarla.

## 9. Diagnóstico

| Síntoma | Qué hacer |
| :--- | :--- |
| Las ventas quedan «Pendientes» y el indicador fiscal muestra que no hay conexión | El servicio fiscal no responde (o ARCA no está disponible). **Las ventas no se pierden:** siguen en contingencia. Verifique la sección siguiente y reintente desde la **Consola Fiscal**. |
| El servicio fiscal no arranca | Compruebe que existen `sidecar\node.exe` y `sidecar\sidecar.bundle.js` junto a `Retail.App.exe`, que `UseMockArca` es `false` y que ningún otro programa usa el puerto 8085. Revise los registros (logs) de la aplicación: busque las líneas que empiezan con `Sidecar fiscal:` y `[sidecar]`. |
| El servicio fiscal se detuvo con Retail abierto | Retail lo vigila cada 15 s y lo vuelve a lanzar solo; si una venta falla por falta de conexión, el chequeo se adelanta. En los registros aparece `Sidecar fiscal: relanzado`. Los comprobantes que quedaron «Pendientes» se emiten desde la Consola Fiscal. Si se relanza una y otra vez, Retail espera cada vez más entre intentos (hasta 5 minutos): revise las líneas `[sidecar]` del registro. |
| El antivirus bloquea `node.exe` | Agregue una excepción para la carpeta `sidecar` de la aplicación. |
| Comprobantes «Rechazados» | Lea el motivo en la Consola Fiscal: suele ser el CUIT o la condición del cliente, o el punto de venta mal dado de alta. |
| Comprobantes «Inciertos» | La solicitud se envió pero no se recibió respuesta. En la Consola Fiscal use «Reintentar»: Retail consulta primero a ARCA y **no emite duplicados**. |
| Error de certificado o de autorización | Verifique que el certificado corresponde al entorno (`Produccion`), que no venció, que la relación con el servicio `wsfe` existe y que el par `.crt`/`.key` es el mismo. |
| Error 10016 | Dos terminales con el mismo punto de venta, o un punto de venta usado también por otro sistema. Asigne uno exclusivo a cada terminal. |

**Prueba rápida del servicio fiscal:** con Retail abierto, en un navegador de la misma PC abra `http://127.0.0.1:8085/health`. Debe responder `{"status":"UP", ...}`. Si no abre, el servicio no está corriendo.

Si el servicio fiscal no responde, **no detenga las ventas**: siga cobrando. Cuando se restablezca, los comprobantes pendientes se emiten desde la Consola Fiscal, en orden.
