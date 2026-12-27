# Track 6.8: Plan de Implementación — Actualizaciones Automáticas

### Proyecto: Retail (Sistema ERP & Punto de Venta para Librería)
**Requisitos vinculados:** `RF-22` (copia previa a la migración), `RF-23` (administración de la base por comandos y
verificación del esquema), `RNF-05` (mantenimiento solo en la PC servidor), `RNF-08`, `RNF-10` (multiterminal) y los
requisitos nuevos `RF-36` y `RNF-13` propuestos en la §9.
**Antecedentes:** [`etapa-6-track-6.7-concurrencia-multiterminal.md`](file:///c:/Users/lucas/Proyectos/retail/docs/roadmap/etapa-6-track-6.7-concurrencia-multiterminal.md)
(MT-7, MT-10, MT-12), [`SISTEMA_DE_CI_CD.md`](file:///c:/Users/lucas/Proyectos/retail/docs/SISTEMA_DE_CI_CD.md) y el
procedimiento manual vigente en [`INSTALACION_MULTITERMINAL.md` §6](file:///c:/Users/lucas/Proyectos/retail/docs/INSTALACION_MULTITERMINAL.md).
**Responsable:** Lucas Kruzolek. La Fase 6 modifica `release.yml` (Track 6.2, Pablo) y la Fase 5 agrega una sección a
Ajustes: ambas se coordinan con Pablo antes de empezar (Ley 10).
**Rama:** `feat/actualizaciones-automaticas` (worktree `retail-actualizaciones`).
**Estado:** 🟡 Fases 0 a 6 implementadas el 2026-12-03 en `feat/actualizaciones-automaticas`, sin commit; falta la prueba real (Fase 7).

---

## 1. Estado de Avance

| Fase | Contenido | Estado |
| :--- | :--- | :---: |
| 0 | Plan, decisiones AU-1 a AU-16, ERS (`RF-36`, `RNF-13`) y norma de migraciones aditivas | ✅ 2026-12-03 |
| 1 | Dominio y Aplicación: `RegistroActualizacion`, manifiesto, puertos y `ActualizacionService` | ✅ 2026-12-03 (117 tests unitarios) |
| 2 | Infraestructura: fuente R2, verificador de firma, instalador por carpetas y migración | ✅ 2026-12-03 (migración `RegistrosActualizacion`, 64 tests de integración; el junction se redirige con un proceso en uso) |
| 3 | `Retail.Cli actualizar` (servidor y terminal) y `--revertir` | ✅ 2026-12-03 (más `version`, código de salida 3 = postergada) |
| 4 | Scripts: tarea programada, conversión de instalaciones existentes y guía de instalación | ✅ 2026-12-03 (verificados con el parser de PowerShell 5.1; la ejecución real queda para la Fase 7) |
| 5 | UI: sección *Actualizaciones* en Ajustes | ✅ 2026-12-03 (15 tests de ViewModel, humo STA y capturas) |
| 6 | CI/CD: versión desde la etiqueta, firma del manifiesto, subida a R2 y promoción de canal | ✅ 2026-12-03 (sin ejecutar: faltan los secretos y la variable en GitHub) |
| 7 | Prueba real con dos PC (canal piloto) y acta | ⏳ Requiere el dominio de R2 (AU-12), los secretos y dos PC |
| 8 | Caché del canal de actualizaciones en Cloudflare (§12) | 🟡 Aprobada el 2026-12-08: regla de caché, código (8.3) y documentación (8.5) listos; faltan secretos de purga (8.4) y medición (8.6) |

---

## 2. Problema

Hoy actualizar es un procedimiento manual de cuatro pasos que alguien con permisos de administrador repite **en cada
PC**: cerrar la app en todas, descomprimir el ZIP sobre `C:\Program Files\Retail POS`, ejecutar `Retail.Cli migrar` en
el servidor y volver a abrir (ver `INSTALACION_MULTITERMINAL.md` §6). En una librería sin personal técnico eso significa
que las correcciones no llegan, o llegan en un orden incorrecto (una terminal nueva contra una base vieja).

El objetivo es que una versión etiquetada en GitHub llegue sola a todas las PC del comercio, **sin pedir permisos de
administrador al cajero**, en un momento en que no se esté vendiendo, en el orden correcto (servidor antes que terminales)
y con la posibilidad de volver atrás.

### 2.1 Lo que ya existe y se reutiliza

| Pieza existente | Dónde | Uso en este track |
| :--- | :--- | :--- |
| Paquete ZIP auto-contenido (App, Cli, sidecar, scripts) | [`release.yml`](file:///c:/Users/lucas/Proyectos/retail/.github/workflows/release.yml) | Es la unidad que se distribuye, sin cambios de contenido |
| Configuración de cada PC fuera de la carpeta de la app (MT-7) | `%ProgramData%\Retail\appsettings.local.json` | Reemplazar binarios no pisa la configuración |
| `Retail.Cli migrar` con copia `PreMigracion` verificada | [`ComandoMigrar.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Cli/Comandos/ComandoMigrar.cs) | Paso de migración del servidor, sin reescribirlo |
| Comparación de migraciones aplicadas y compiladas | [`EsquemaBaseDatos.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.Infrastructure/Persistence/Services/EsquemaBaseDatos.cs) | Control de compatibilidad: una terminal no se adelanta al servidor |
| El latido avisa si la base es más nueva que la app (Paquete 6 del Track 6.7) | [`LatidoSesion.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Services/LatidoSesion.cs) | Ya resuelve el aviso en la terminal desactualizada |
| Sesiones activas y mantenimiento programado (MT-12) | `ISesionesActivas`, [`OrquestadorMantenimiento.cs`](file:///c:/Users/lucas/Proyectos/retail/src/Retail.App/Services/OrquestadorMantenimiento.cs) | Saber si alguien está trabajando y bloquear inicios de sesión durante la actualización del servidor |
| Tarea programada como `SYSTEM` con verificación de permisos de carpeta | [`registrar-tarea-backup.ps1`](file:///c:/Users/lucas/Proyectos/retail/scripts/registrar-tarea-backup.ps1), `RetailPermisos.psm1` | Modelo para la tarea de actualización |

---

## 3. Decisiones

| Id | Decisión | Motivo | Estado |
| :--- | :--- | :--- | :---: |
| **AU-1** | **Actualizador propio** sobre Cloudflare R2, en lugar de Velopack, ClickOnce o MSIX | Velopack y ClickOnce instalan por usuario en carpetas modificables por el usuario, lo que rompe la regla de la tarea `SYSTEM` (la carpeta de los ejecutables no puede ser modificable por usuarios sin privilegios). MSIX exige certificado y aísla el sistema de archivos (choca con `%ProgramData%`, la tarea `SYSTEM` y `node.exe`). Ninguno resuelve el orden servidor → terminales, que es la parte difícil | ✅ 2026-12-01 |
| **AU-2** | La actualización la aplica un **agente privilegiado**: una tarea programada por PC que ejecuta `Retail.Cli actualizar`. `Retail.App` nunca escribe en `Program Files` | El cajero no es administrador; elevar desde la app pediría UAC en cada actualización. La tarea corre al iniciar Windows, periódicamente y cuando Retail la pide (AU-21) | ✅ 2026-12-01 |
| **AU-3** | **Una carpeta por versión** y un *junction* `actual` que apunta a la vigente; se conservan la vigente y la anterior | El cambio de versión es redirigir el enlace (instantáneo) y volver atrás es redirigirlo de nuevo. `Retail.Cli` no se reemplaza a sí mismo mientras corre, porque la versión nueva se instala en otra carpeta | ✅ 2026-12-01 |
| **AU-4** | **Manifiesto JSON firmado con ECDSA P-256** y SHA-256 del ZIP. La clave privada vive solo en GitHub Secrets; la pública se compila en `Retail.Cli` | Integridad (el hash) y autenticidad (la firma): quien consiga escribir en el bucket no logra que las PC instalen nada. `System.Security.Cryptography` trae ECDSA: no hay paquete nuevo | ✅ 2026-12-01 |
| **AU-5** | **Anti-downgrade:** nunca se instala por manifiesto una versión menor o igual a la instalada. Volver atrás es solo local (`actualizar --revertir`) | Impide que alguien con acceso al bucket "reinstale" una versión vieja, firmada y legítima, pero con un error ya corregido | ✅ 2026-12-03 |
| **AU-6** | **Dos canales:** `piloto` (PC de desarrollo) y `estable` (comercio). Promover es copiar el mismo manifiesto firmado de un canal al otro, sin recompilar | Lo que se probó en piloto es exactamente lo que se instala en estable (mismos bytes). Por eso el canal no forma parte del contenido firmado | ✅ 2026-12-01 |
| **AU-7** | **Servidor primero.** El servidor aplica la versión y migra; una terminal instala una versión solo si la base ya tiene la `ultimaMigracion` que declara su manifiesto | Las terminales usan `retail_app`, sin permisos de esquema (`RNF-05`). Una app más nueva que la base no puede trabajar (migraciones pendientes) | ✅ 2026-12-01 |
| **AU-8** | **Migraciones aditivas** (*expand/contract*): una versión solo agrega (tablas, columnas que aceptan nulos o con valor por defecto, índices). Lo que se borra o se renombra se elimina en una versión posterior, cuando ninguna terminal usa la anterior | Entre que el servidor migra y la última terminal se actualiza hay terminales viejas trabajando contra una base nueva. Además el latido de la versión vieja ya las avisa (Track 6.7, P6). Se agrega como norma a `SISTEMA_DE_PERSISTENCIA.md` | ✅ 2026-12-03 |
| **AU-9** | **Cuándo:** en el canal `estable`, la actualización del servidor necesita la **aprobación de un Gerente** desde Ajustes ("esta noche a las HH:MM" o "ahora", con el aviso de mantenimiento de MT-12). En `piloto` es automática. Nunca se migra con sesiones vigentes: con aprobación se cierran (AU-20); en `piloto` se espera | El Gerente decide cuándo se corta el servicio. Reutiliza la espera de terminales de la restauración | ✅ 2026-12-01 |
| **AU-10** | La aprobación y el resultado de cada actualización se registran en una entidad nueva **`RegistroActualizacion`** (`REGISTROS_ACTUALIZACION`): versión, quién aprobó, cuándo, estado (`Aprobada → Aplicada`, `Fallida`, `Cancelada`) y detalle | Es un registro de negocio auditable, igual que `REGISTROS_BACKUP`. Es también el canal por el cual la app (que no puede escribir en `Program Files`) le pide a la tarea `SYSTEM` que actúe. `Revertir` es una emergencia local y no se registra en la base: queda en el log de `Retail.Cli` | ✅ 2026-12-03 |
| **AU-11** | **ZIP completo, sin paquetes delta** en la primera versión | Con una actualización al mes, unos 100 a 200 MB por PC no justifican la complejidad de los deltas (YAGNI). Se reevalúa con datos reales | ✅ 2026-12-03 |
| **AU-12** | El bucket se lee por **dominio propio** de Cloudflare (no por `r2.dev`, que tiene límite de solicitudes). El token de escritura de R2 está acotado al bucket y solo existe en GitHub Secrets. La URL es configuración (`Actualizaciones:UrlBase`): **vacía, la función queda deshabilitada** | Las PC solo leen; el único que escribe es el workflow. El código no depende del dominio elegido | ✅ `https://retail.nostos.com.ar/`, cargado en `appsettings.json` el 2026-12-10 |
| **AU-13** | La tarea del servidor corre como `SYSTEM` y migra con la conexión de mantenimiento; `registrar-tarea-actualizacion.ps1` le otorga a `NT AUTHORITY\SYSTEM` el rol **`db_owner` solo sobre la base Retail** (opción a de R-1) | Es la opción con menos piezas. Quien ejecuta código como `SYSTEM` ya controla la PC; el alcance queda acotado a una base, no al servidor (`sysadmin` sigue negado). AU-22 suma `ALTER ANY DATABASE` | ✅ 2026-12-03 |
| **AU-14** | La **versión** del producto sale de la etiqueta Git (`v1.3.0` → `-p:Version=1.3.0`) en lugar del valor fijo `1.0.0-preview` de `Directory.Build.props` | Sin una versión real en el binario no hay con qué comparar el manifiesto | ✅ 2026-12-03 |
| **AU-15** | ~~"Ahora" no cierra sesiones: la tarea aplica en cuanto no quedan sesiones vigentes~~. **Reemplazada por AU-20** | Una PC olvidada abierta bloqueaba los cobros y la actualización por tiempo indefinido | ❌ Eliminada el 2026-12-22 |
| **AU-16** | La sección de Ajustes muestra la versión del **servidor** (la de la PC donde se abre y la disponible), no la de cada terminal | Registrar la versión de cada terminal agrega una escritura por terminal sin un requisito que la pida (YAGNI). El latido ya avisa en la terminal desactualizada | ✅ 2026-12-03 |
| **AU-20** | **Cierre forzado:** a la hora aprobada, Retail se cierra solo en todas las terminales. Aviso al aprobar, cuenta regresiva en el último minuto y, a los 2 minutos de la hora, el servidor borra las sesiones que queden y bloquea los ingresos mientras migra. "Ahora" cierra en el momento (AU-23) | Una venta sin cobrar o un formulario sin guardar se pierden: por eso se avisa antes. Si el servidor estuvo apagado a la hora, vuelve a avisar con 5 minutos. El canal `piloto` no pide aprobación y no fuerza a nadie | ✅ 2026-12-22 |
| **AU-21** | **Tarea a pedido:** Retail inicia la tarea al aprobar, al cerrarse y cuando la base ya es más nueva. `registrar-tarea-actualizacion.ps1` les da a los usuarios permiso para iniciarla, no para modificarla. El ciclo (5 minutos en el servidor, 60 en las terminales) queda como respaldo. La descarga y la prueba de humo se hacen antes de cerrar a nadie | El corte se reduce a migrar y cambiar el enlace. Iniciar la tarea no da privilegios: qué ejecuta lo decide un administrador | ✅ 2026-12-22 |
| **AU-22** | **Vuelta atrás automática:** si falla `migrar` o la verificación posterior, el servidor vuelve a la versión anterior y restaura la copia `PreMigracion` de esa corrida. La base fallida queda apartada como `RetailDb_Anterior_<fecha>`. Al terminar, bien o mal, Retail se abre solo en cada PC | Desde la copia nadie pudo trabajar (sesiones cerradas, ingresos bloqueados), así que restaurar no pierde datos. La tarea recibe `ALTER ANY DATABASE` (crear, renombrar y borrar bases, sin leer sus datos): `db_owner` no alcanza para el intercambio | ✅ 2026-12-22 |
| **AU-23** | **"Ahora" es inmediato y con progreso:** el aviso nace "en curso", así que cada terminal se cierra al leerlo (lo consulta cada 5 segundos) y nadie puede ingresar. El servidor agrega el paso y el porcentaje al motivo del aviso; cada terminal deja el suyo en `descargas\progreso.txt`. Si el servidor no informa nada en 6 minutos, el aviso vence y se vuelve a trabajar. Si se aprueba en el servidor y su tarea no se puede iniciar, no se cierra nada | El margen de "ahora" se percibía como una falla, y la ventana no distinguía un servidor trabajando de uno que nunca empezó. Usar el aviso existente evita una tabla nueva. Costo: el corte de "ahora" incluye la descarga | ✅ 2026-12-27 |

---

## 4. Arquitectura

### 4.1 Contenido del bucket

```
retail-updates/                              (bucket R2, lectura pública por dominio propio)
├── canales/piloto/manifiesto.json
├── canales/piloto/manifiesto.json.sig       firma ECDSA (P-256, SHA-256) de los bytes exactos del manifiesto
├── canales/estable/manifiesto.json
├── canales/estable/manifiesto.json.sig
└── paquetes/1.3.0/Retail-POS-win-x64.zip    inmutable: una versión publicada nunca se reescribe
```

```json
{
  "version": "1.3.0",
  "publicado": "2026-12-01T18:00:00Z",
  "paquete": "paquetes/1.3.0/Retail-POS-win-x64.zip",
  "sha256": "9f2c…",
  "tamanoBytes": 187654321,
  "ultimaMigracion": "20261128153000_AgregarCondicionIva",
  "notas": "Facturación ARCA: …"
}
```

`ultimaMigracion` es la última migración compilada en esa versión (la genera el workflow). Con ella una terminal sabe,
leyendo `__EFMigrationsHistory` con `retail_app` (`db_datareader` alcanza), si el servidor ya migró.

### 4.2 Carpetas en cada PC

```
C:\Program Files\Retail POS\
├── versiones\1.2.0\        Retail.App.exe, Retail.Cli.exe, sidecar\, scripts
├── versiones\1.3.0\
├── descargas\              ZIP en curso (se borra al terminar)
└── actual  ─────────────►  junction a versiones\1.3.0
```

Los accesos directos, la tarea de copia de seguridad y la propia tarea de actualización apuntan a `actual\…`. Toda la
carpeta conserva los permisos actuales: modificable solo por administradores y `SYSTEM`.

### 4.3 Flujo

```mermaid
sequenceDiagram
    autonumber
    participant GH as GitHub Actions (etiqueta v*)
    participant R2 as Bucket R2
    participant G as Gerente (Ajustes)
    participant SRV as Tarea · PC servidor
    participant DB as SQL Server
    participant TER as Tarea SYSTEM · terminal

    GH->>R2: ZIP + manifiesto firmado (canal piloto)
    Note over GH,R2: promoción manual: copia del manifiesto a estable
    SRV->>R2: manifiesto + firma
    SRV->>SRV: verifica firma, versión > instalada (AU-5)
    SRV->>DB: registra "disponible"
    G->>DB: aprueba RegistroActualizacion (hora o ahora)
    G->>DB: programa el aviso (MT-12) y pide la tarea (AU-21)
    SRV->>DB: ¿aprobada?
    SRV->>R2: descarga ZIP → SHA-256 → versiones\1.3.0
    SRV->>SRV: versiones\1.3.0\Retail.Cli.exe version (prueba de humo antes de tocar la base)
    SRV->>DB: a la hora, espera 2 min y cierra las sesiones que queden (AU-20)
    SRV->>DB: versiones\1.3.0\Retail.Cli.exe migrar (copia PreMigracion + migraciones)
    SRV->>SRV: actual → 1.3.0 · Retail.Cli estado = 0
    SRV->>DB: RegistroActualizacion → Aplicada
    TER->>R2: manifiesto + firma
    TER->>DB: ¿__EFMigrationsHistory contiene ultimaMigracion?
    alt el servidor todavía no migró
        TER-->>TER: espera a la próxima ejecución
    else base compatible y Retail.App cerrada
        TER->>TER: descarga, verifica, actual → 1.3.0
    end
```

**Por qué la prueba de humo va antes de migrar:** si el binario nuevo no arranca y la base ya fue migrada, volver atrás el
enlace deja una app vieja frente a una base nueva (que no abre). Probar antes reduce ese caso a fallas que solo aparecen
con la base migrada; para esas queda la copia `PreMigracion` (§4.5).

### 4.4 Compatibilidad entre versión instalada y base

```mermaid
stateDiagram-v2
    [*] --> Compatible: sin pendientes ni desconocidas
    [*] --> AppVieja: MigracionesDesconocidas (el servidor ya migró)
    [*] --> AppNueva: MigracionesPendientes (el servidor no migró)
    AppVieja --> Compatible: la tarea de la terminal actualiza
    AppNueva --> Compatible: el servidor migra
    note right of AppVieja: el latido ya avisa (Track 6.7, P6)
    note right of AppNueva: no debería ocurrir (AU-7); RF-23 bloquea el acceso
```

### 4.5 Volver atrás

| Falla | Dónde | Respuesta |
| :--- | :--- | :--- |
| Firma, hash o tamaño no coinciden | Cualquier PC | Se descarta la descarga, `RegistroActualizacion → Fallida` (en el servidor) y log. Nada cambió |
| La prueba de humo del binario nuevo falla | Cualquier PC | Se borra `versiones\nueva`. Nada cambió |
| `migrar` falla | Servidor | EF aplica cada migración en su transacción: la base queda en la última migración completa y se restaura la copia previa (AU-22). El enlace no se mueve. `Fallida` con el detalle |
| `estado` falla después del cambio de enlace | Terminal | El enlace vuelve a la versión anterior automáticamente |
| `estado` falla después del cambio de enlace | Servidor | El enlace vuelve a la versión anterior y se restaura la copia `PreMigracion` (AU-22). `Fallida` con el detalle. Si la restauración también falla, el detalle indica el procedimiento manual (`restore-retail.ps1`) |
| Un error funcional detectado días después | Cualquier PC | Se corrige con una versión nueva (hacia adelante). `actualizar --revertir` existe para emergencias y solo vale si la versión anterior es compatible con la base (AU-8 lo hace probable) |

---

## 5. Seguridad

| Amenaza | Control |
| :--- | :--- |
| Alguien sube un ZIP malicioso al bucket | La firma del manifiesto no coincide (AU-4): la clave privada no está en el bucket ni en las PC |
| ZIP alterado o truncado en el camino | SHA-256 y tamaño declarados en el manifiesto firmado |
| Reinstalar una versión vieja y vulnerable | Anti-downgrade (AU-5) |
| Un usuario sin privilegios reemplaza ejecutables que luego corre `SYSTEM` | La carpeta conserva la ACL actual y la tarea se niega a correr si es modificable por usuarios (mismo control que `registrar-tarea-backup.ps1`) |
| Robo del token de escritura de R2 | Token acotado a un único bucket; solo vive en GitHub Secrets; no sirve sin la clave de firma |
| Robo de la clave privada de firma | Rotación: una versión nueva incluye la clave pública nueva y acepta las dos durante una transición. Se documenta, no se automatiza |
| *Man in the middle* | HTTPS al dominio de R2, más la firma, que no depende del transporte |

---

## 6. Fases

Cada fase es un PR revisado por Pablo, capa por capa, con los tests antes de la implementación (rojo → verde).

### Fase 0 — Plan, ERS y norma (sin código)
* 0.1 Este documento y la entrada del Track 6.8 en el roadmap de la Etapa 6 y en el mapa.
* 0.2 ERS: agregar `RF-36` y `RNF-13` (§9.1 y §9.2), después de la revisión.
* 0.3 Norma de migraciones aditivas en `SISTEMA_DE_PERSISTENCIA.md` (§9.3).
* 0.4 Cerrar AU-12 (dominio) y AU-13 (identidad SQL).

### Fase 1 — Dominio y Aplicación
| Capa | Archivos | Tests |
| :--- | :--- | :--- |
| Dominio | `Entities/RegistroActualizacion.cs` (raíz de agregado: `Disponible → Aprobada → Aplicada`, `Fallida`, `Revertida`; transiciones inválidas con su excepción), `Enums/EstadoActualizacion.cs`, `ValueObjects/VersionProducto.cs` (comparación SemVer con preliminares) | Transiciones válidas e inválidas; orden de versiones (`1.10.0 > 1.9.0`, `1.3.0-rc.1 < 1.3.0`) |
| Aplicación | `DTOs/Actualizaciones/ManifiestoActualizacionDto.cs` + validador FluentValidation; puertos `IFuenteActualizaciones`, `IVerificadorFirma`, `IInstaladorVersiones`; `Services/ActualizacionService.cs` (decide: firma, anti-downgrade, aprobación, sesiones vigentes, compatibilidad de esquema) | Con NSubstitute: firma inválida, versión menor, sin aprobación, sesiones vigentes, terminal adelantada al servidor, servidor sin migraciones |

### Fase 2 — Infraestructura
* `Actualizaciones/FuenteActualizacionesR2.cs` (`HttpClient`, descarga en streaming con hash incremental, sin cargar el ZIP en memoria: `RNF-03`).
* `Actualizaciones/VerificadorFirmaEcdsa.cs` (clave pública como recurso embebido).
* `Actualizaciones/InstaladorVersiones.cs` (descomprimir en `versiones\X`, crear y redirigir el *junction*, retención de dos versiones, revertir).
* Configuración EF de `RegistroActualizacion` y **migración aditiva** `RegistrosActualizacion`.
* Tests de integración: ZIP de prueba firmado con una clave de test, carpeta temporal, cambio de enlace y vuelta atrás.

### Fase 3 — `Retail.Cli`
* `actualizar [--canal piloto|estable]`: detecta si la PC es servidor o terminal (mismo criterio que `registrar-tarea-backup.ps1`) y sigue el flujo de la §4.3.
* `actualizar --revertir`, `version`.
* Códigos de salida distintos para "nada que hacer", "postergada" y "falló", para que la tarea los registre.

### Fase 4 — Scripts y guía
* `registrar-tarea-actualizacion.ps1` (servidor y terminal; al iniciar Windows y cada hora; importa `RetailPermisos.psm1`).
* Conversión única de una instalación existente (carpeta plana → `versiones\X` + `actual`) y nuevo registro de la tarea de copia contra `actual\Retail.Cli.exe`.
* Permisos de la identidad de la tarea sobre `REGISTROS_ACTUALIZACION` (igual que `REGISTROS_BACKUP`).
* Reescribir `INSTALACION_MULTITERMINAL.md` §6.

### Fase 5 — UI
* Sección *Actualizaciones* en Ajustes (solo Gerente): versión instalada en cada terminal, versión disponible y sus notas, aprobar "esta noche" o "ahora" (con la espera de terminales de MT-12) e historial.
* Aviso en la barra de estado cuando hay una versión aprobada pendiente.
* Test de ViewModel, prueba de humo STA, capturas claro y oscuro, `audit-xaml.ps1`.

### Fase 6 — CI/CD
* `release.yml`: `-p:Version` desde la etiqueta (AU-14), cálculo de `ultimaMigracion`, generación y firma del manifiesto (PowerShell 7 del runner con `ECDsa.ImportFromPem`) y subida a R2 con `aws s3 cp --endpoint-url https://<cuenta>.r2.cloudflarestorage.com` (la AWS CLI ya está en el runner) al canal `piloto`.
* `promover-version.yml` (`workflow_dispatch`): copia el manifiesto y su firma de `piloto` a `estable`.
* Secretos: `R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `FIRMA_ACTUALIZACIONES_PEM`.
* Actualizar `SISTEMA_DE_CI_CD.md`.

### Fase 7 — Prueba real
Acta con dos PC en el canal piloto: actualización sin migración, con migración, con una terminal abierta durante la
ventana, firma adulterada, ZIP truncado, corte de red a mitad de la descarga, `--revertir`, y una terminal apagada
durante una semana que se pone al día al encenderse.

---

## 7. Riesgos

| Id | Riesgo | Mitigación |
| :--- | :--- | :--- |
| **R-1** | La tarea `SYSTEM` del servidor no puede migrar: la conexión de mantenimiento usa autenticación de Windows y, con `SYSTEM`, solo tiene los permisos de copia que otorga `registrar-tarea-backup.ps1` | Decisión AU-13. Opciones: **(a)** dar a `NT AUTHORITY\SYSTEM` `db_owner` solo sobre la base Retail (quien ejecuta código como `SYSTEM` ya controla la PC, pero SQL Server deja de darle `sysadmin` desde 2012 a propósito); **(b)** una cuenta local dedicada `RetailMantenimiento` con contraseña guardada en la tarea; **(c)** la tarea del servidor instala los binarios y `migrar` lo dispara un administrador. Recomendación: (a), por ser la de menos piezas, documentando el alcance |
| R-2 | Una migración no aditiva se cuela y rompe las terminales viejas durante la ventana | Norma AU-8 + checklist en la plantilla de PR + revisión cruzada |
| R-3 | `node.exe` del sidecar queda huérfano y bloquea archivos | El cambio es de enlace, no de archivos: la carpeta vieja puede seguir en uso. Se limpia en la siguiente ejecución |
| R-4 | Antivirus o SmartScreen bloquean el ejecutable nuevo | Al no descargarse con un navegador, no lleva la marca de "descargado de internet". Un certificado de firma de código queda como mejora |
| R-5 | El servidor queda apagado y las terminales nunca se actualizan | Es lo correcto (AU-7). El aviso del Gerente muestra la versión de cada terminal |
| R-6 | Cambio de reloj o de zona horaria afecta "esta noche a las HH:MM" | La hora de la aprobación se guarda en UTC y se compara con la hora del servidor de base, como el latido |

---

## 8. Alternativas descartadas

| Alternativa | Por qué no |
| :--- | :--- |
| Velopack | Instala por usuario en `%LocalAppData%` (modificable por el usuario); su MSI por equipo pide elevación en cada actualización; no ordena servidor → terminales |
| ClickOnce | Por usuario; no admite `PublishSingleFile`; difícil de combinar con `Retail.Cli` y el sidecar |
| MSIX + App Installer | Certificado obligatorio; sistema de archivos virtualizado incompatible con la tarea `SYSTEM`, `%ProgramData%` y `node.exe` |
| Que la app se actualice al abrir | El cajero no es administrador (UAC) y la app ya no tiene permisos de esquema (`RNF-05`) |
| GitHub Releases como origen en lugar de R2 | Límite de solicitudes de la API sin autenticación y dependencia de la visibilidad del repositorio |
| Servicio de Windows permanente | Más piezas (instalación, ciclo de vida, logs) para lo mismo que una tarea programada cada hora |

---

## 9. Propuestas de texto (se aplican en la Fase 0 después de la revisión)

### 9.1 ERS — `RF-36` Actualización de la Aplicación
> El sistema obtiene de forma automática las versiones nuevas publicadas por el equipo de desarrollo y las instala en
> cada PC sin requerir permisos de administrador del usuario. En la PC servidor, la instalación de una versión del canal
> de producción requiere la aprobación de un Gerente, que elige aplicarla en un horario o de inmediato con aviso previo
> a las terminales conectadas; antes de actualizar el esquema se toma la copia previa a la migración (RF-22). Una
> terminal instala una versión solo cuando la base ya fue actualizada por el servidor. Nunca se actualiza una PC con
> sesiones abiertas. Cada actualización queda registrada con su versión, quién la aprobó, cuándo se aplicó y su
> resultado, y una falla deja la PC en la versión anterior.

### 9.2 ERS — `RNF-13` Integridad de las Actualizaciones
> Toda versión se distribuye con un manifiesto firmado digitalmente y el hash SHA-256 de su paquete; una PC rechaza un
> paquete cuya firma o hash no coincidan y nunca instala por esta vía una versión anterior a la instalada. Los ejecutables
> se instalan en una carpeta que solo pueden modificar los administradores.

### 9.3 `SISTEMA_DE_PERSISTENCIA.md` — Migraciones aditivas
> Una migración de una versión publicada **solo agrega**: tablas, columnas que aceptan nulos o con valor por defecto,
> índices y restricciones que los datos existentes ya cumplen. Quitar o renombrar una columna o tabla se hace en dos
> versiones: la primera deja de usarla y la segunda la elimina. Motivo: durante una actualización, las terminales que
> todavía no se actualizaron trabajan con la versión anterior contra la base ya migrada (Track 6.8, AU-8).

---

## 10. Preguntas de defensa previstas

* ¿Por qué no usar una herramienta existente como Velopack o ClickOnce? (AU-1, §8)
* ¿Qué garantiza que lo que se instala es lo que publicó el equipo, y no otra cosa? ¿Qué diferencia hay entre el hash y la firma? (AU-4, §5)
* ¿Por qué el servidor se actualiza antes que las terminales y qué pasa en el intervalo? (AU-7, AU-8, §4.4)
* ¿Cómo se vuelve atrás una migración ya aplicada? ¿Por qué no se automatiza? (§4.5)
* ¿Por qué un *junction* y no copiar los archivos encima? (AU-3)
* ¿Dónde queda la regla de negocio "solo con aprobación del Gerente y sin sesiones": en el dominio, en la aplicación o en el script? (AU-10, Fase 1)

---

## 11. Contratos compartidos entre fases

Fijados el 2026-12-03, antes de repartir el trabajo, para que cada fase pueda implementarse por separado. Un cambio a
esta sección se acuerda antes de tocar el código.

### 11.1 Dominio (`Retail.Domain`)

| Tipo | Archivo | Contrato |
| :--- | :--- | :--- |
| `VersionProducto` | `ValueObjects/VersionProducto.cs` | Clase sellada inmutable, `IComparable<VersionProducto>` e `IEquatable<VersionProducto>`. `Mayor`, `Menor`, `Parche` (`int` ≥ 0) y `Preliminar` (`string?`). `Parse(string)` lanza `DomainException`; `TryParse(string?, out VersionProducto?)`. Acepta una `v` inicial y descarta el sufijo `+compilación`. Orden de SemVer 2.0 (los identificadores numéricos del preliminar se comparan como números y van antes que los alfanuméricos; una versión sin preliminar es mayor que la misma con preliminar). Operadores `<`, `>`, `<=`, `>=`, `==`, `!=`. `ToString()` canónico (`1.3.0-rc.1`) |
| `EstadoActualizacionEnum` | `Enums/EstadoActualizacionEnum.cs` | `Aprobada = 1`, `Aplicada = 2`, `Fallida = 3`, `Cancelada = 4` |
| `TransicionActualizacionInvalidaException` | `Exceptions/TransicionActualizacionInvalidaException.cs` | Hereda de `DomainException`, igual que `TransicionBackupInvalidaException` |
| `RegistroActualizacion` | `Entities/RegistroActualizacion.cs` | Raíz de agregado (`BaseEntity, IAggregateRoot`). Propiedades: `Version` (texto canónico, ≤ 50), `Estado`, `FechaProgramadaUtc`, `IdUsuarioAprobo` (`int?`, foto sin clave foránea, como en `RegistroBackup`), `NombreUsuarioAprobo` (≤ 100), `FechaAprobacionUtc`, `FechaFinUtc?`, `VersionAnterior?` (≤ 50), `Detalle?` (≤ 1000, se trunca). Fábricas: `Aprobar(VersionProducto, DateTime fechaProgramadaUtc, int idUsuario, string nombreUsuario, DateTime ahoraUtc)` (rechaza una fecha anterior a `ahoraUtc` menos un minuto) y `AprobarAutomaticamente(VersionProducto, DateTime ahoraUtc)` (canal piloto: sin usuario, nombre `NombreSistema`). Métodos: `EstaListaParaAplicar(DateTime ahoraUtc)`, `RegistrarAplicada(VersionProducto? versionAnterior, DateTime ahoraUtc)`, `RegistrarFallo(string detalle, DateTime ahoraUtc)` y `Cancelar(DateTime ahoraUtc)`, los tres solo desde `Aprobada`. `ObtenerVersion()` y `static string MotivoMantenimientoPara(VersionProducto)` (`"Actualización a la versión X"`), que usan la UI al programar el aviso y la tarea al levantarlo |

### 11.2 Aplicación (`Retail.Application`)

**DTOs** (`DTOs/Actualizaciones/`): `ManifiestoActualizacionDto` (`Version`, `Publicado` como `DateTimeOffset`,
`Paquete`, `Sha256`, `TamanoBytes`, `UltimaMigracion?`, `Notas?`; JSON en camelCase), `ManifiestoFirmadoDto`
(`byte[] Contenido`, `byte[] Firma`), `DescargaPaqueteDto` (`Sha256`, `TamanoBytes`), `ActualizacionDisponibleDto`
(`VersionInstalada`, `VersionDisponible`, `Publicado`, `Notas?`, `RequiereMigrar`, `HayVersionNueva`),
`RegistroActualizacionDto` (espejo de la entidad), `ResultadoActualizacionDto` (`Resultado`, `Mensaje`, `Version?`),
el enumerado `ResultadoActualizacion` (`NoConfigurada`, `SinNovedades`, `Postergada`, `Aplicada`, `Fallida`) y
`PoliticaActualizaciones` (`Canal`, `Habilitada`), que construye Infraestructura desde la configuración, como
`PoliticaBackup`.

**Validador:** `Validators/ManifiestoActualizacionValidator.cs`: versión válida, `Paquete` relativo (sin `..`, sin `/`
ni `\` inicial, termina en `.zip`), `Sha256` de 64 hexadecimales en minúsculas, `TamanoBytes` entre 1 byte y 1 GiB,
`UltimaMigracion` de hasta 150 caracteres.

**Puertos** (`Interfaces/Infrastructure/`):

```csharp
public interface IFuenteActualizaciones
{
    Task<ManifiestoFirmadoDto> ObtenerManifiestoAsync(string canal, CancellationToken cancellationToken = default);
    Task<DescargaPaqueteDto> DescargarPaqueteAsync(string rutaRelativa, string rutaDestino, CancellationToken cancellationToken = default);
}

public interface IVerificadorFirma
{
    bool EsValida(byte[] contenido, byte[] firma);
}

public interface IInstaladorVersiones
{
    VersionProducto? ObtenerVersionActiva();           // null: instalación plana, sin convertir
    VersionProducto? ObtenerVersionAnterior();         // la mayor instalada por debajo de la activa
    string ObtenerRutaDescarga(VersionProducto version);
    Task InstalarAsync(VersionProducto version, string rutaZip, CancellationToken cancellationToken = default);
    void Activar(VersionProducto version);             // redirige el junction "actual"
    void PurgarVersiones(int cantidadAConservar);      // nunca borra la activa
    bool HayInstanciasEnEjecucion();                   // Retail.App.exe de esta instalación
    Task<int> EjecutarCliAsync(VersionProducto version, string argumentos, CancellationToken cancellationToken = default);
}
```

`IEsquemaBaseDatos` suma `Task<bool> MigracionAplicadaAsync(string idMigracion, CancellationToken cancellationToken = default)`.

**Servicios:**

| Servicio | Lo usa | Operaciones |
| :--- | :--- | :--- |
| `LectorManifiesto` (clase concreta, sin interfaz) | Los dos servicios siguientes | Descarga el manifiesto del canal, verifica la firma **antes** de deserializar, deserializa y valida. Una firma inválida o un manifiesto inválido lanzan `ManifiestoInvalidoException` (Aplicación) |
| `IActualizacionService` / `ActualizacionService` | Ajustes (Fase 5) | `ConsultarAsync` (`null` si la función está deshabilitada), `AprobarAsync(idActor, version, fechaProgramadaUtc)`, `CancelarAsync(idActor, idRegistro)`, `ListarAsync(cantidad)`. Aprobar y cancelar son exclusivos del Gerente (`OperacionNoAutorizadaException`); aprobar exige que la versión coincida con la del manifiesto vigente, que sea mayor que la instalada y que no haya otra aprobación pendiente |
| `IAgenteActualizacion` / `AgenteActualizacion` | `Retail.Cli actualizar` (Fase 3) | `EjecutarAsync` (flujo de la §4.3, servidor o terminal según `IEquipoServidor`) y `RevertirAsync`. No lanza por fallas esperables: devuelve un `ResultadoActualizacionDto`. Se registra en `AddAdministracionSistema` |

### 11.3 Infraestructura, `Retail.Cli` y configuración

* Sección `Actualizaciones` de `appsettings.json`: `UrlBase` (`https://retail.nostos.com.ar/`; vacía, la función queda deshabilitada en esa PC), `Canal` (`estable`
  por defecto; cada PC lo cambia en `appsettings.local.json`) y `RutaInstalacion` (vacía: se deduce de
  `AppContext.BaseDirectory` cuando la app corre desde `versiones\X\`).
* Clave pública: `src/Retail.Infrastructure/Actualizaciones/clave-publica-actualizaciones.pem`, recurso embebido. La
  clave privada no se versiona nunca.
* Tabla `REGISTROS_ACTUALIZACION` (migración aditiva `RegistrosActualizacion`).
* `Retail.Cli`: `actualizar`, `actualizar --revertir` y `version` (no construye el host ni toca la base: es la prueba
  de humo del binario nuevo). Códigos de salida nuevos: `Postergada = 3`. `NoConfigurada` y `SinNovedades` salen con
  `Exito`; `Fallida` con `Fallo`.
---

## 12. Caché del canal de actualizaciones (Fase 8, AU-17 a AU-19)

**Aprobada el 2026-12-08; pasos 8.0 a 8.3 y 8.5 hechos (ver §12.5); faltan 8.4 y 8.6.** Motivo: el plan gratuito de R2 limita las operaciones de
lectura (clase B, 10 millones por mes). El diseño de la §4.3 lee el manifiesto y su firma en cada ejecución de la
tarea (≈ 10.000 lecturas por mes con un servidor y tres terminales). Con la caché de Cloudflare delante del bucket,
solo llegan a R2 los *cache miss*: unos 2 cada hora por centro de datos, sin importar cuántas PC consulten.

### 12.1 Decisiones

| Id | Decisión | Motivo | Estado |
| :--- | :--- | :--- | :---: |
| **AU-17** | Una **regla de caché** del dominio propio hace cacheables `manifiesto.json` y `manifiesto.json.sig` (ruta `/canales/*`) con una **vigencia en el borde de 1 hora**, ignorando el `Cache-Control` del objeto. El ZIP (`/paquetes/*`) se cachea respetando su `immutable` de un año. Al publicar o promover una versión, el workflow **purga** el manifiesto y la firma del canal en la misma llamada | Cloudflare no cachea JSON sin una regla. La purga hace visible la versión nueva al instante y renueva juntos manifiesto y firma: si la caché tuviera uno nuevo y otro viejo, la PC rechazaría la combinación hasta que venza la copia | ✅ Aprobada |
| **AU-18** | La configuración de Cloudflare se revisa y se aplica con el **servidor MCP oficial unificado** (`https://mcp.cloudflare.com/mcp`, OAuth). Primero solo lectura; cada escritura se muestra y se aplica recién con la aprobación del estudiante | Es la integración oficial y cubre la API completa (reglas de caché incluidas). El dominio ya tiene políticas propias: hay que conocerlas antes de agregar una regla, para no pisarlas ni quedar detrás de una que las anule | ✅ Aprobada |
| **AU-19** | **No** se rediseña el agente para leer R2 "solo cuando hace falta" (descubrir al arrancar Retail y aplicar consultando la base) | Con la caché, el consumo baja a ≈ 1.400 lecturas por mes, el 0,014 % del plan gratuito. Rediseñar el agente cambia el flujo y sus 35 tests para ahorrar casi nada. Se reevalúa si las métricas del bucket muestran otra cosa | ✅ Aprobada |

### 12.2 Pasos

| Paso | Quién | Qué | Resultado esperado |
| :--- | :--- | :--- | :--- |
| **8.0 Conectar el MCP** | Estudiante | `claude mcp add --transport http cloudflare https://mcp.cloudflare.com/mcp` (en el ámbito del usuario, no del proyecto) y autorizar en el navegador con la **cuenta y la zona del dominio**, con los permisos mínimos que ofrezca la pantalla de OAuth (lectura de zona, reglas de caché y R2). Reiniciar la sesión de Claude Code | Las herramientas `mcp__cloudflare__*` aparecen en la sesión |
| **8.1 Relevamiento (solo lectura)** | Agente | Listar la zona, las reglas de caché existentes (fase `http_request_cache_settings`), otras reglas que afecten a ese host (*Page Rules*, *Transform Rules*, reglas de configuración), el dominio propio vinculado al bucket y el estado actual: `curl -sI https://<dominio>/canales/piloto/manifiesto.json` dos veces, mirando `cf-cache-status` y `cache-control` | Informe con lo que hay, qué regla se agregaría, en qué posición y por qué no choca con las existentes |
| **8.2 Aplicar la regla** | Agente, **después de la aprobación** | Agregar la regla al final del conjunto de la zona (o en la posición acordada en 8.1). Expresión: `http.host eq "<dominio>" and starts_with(http.request.uri.path, "/canales/")`, acción *Eligible for cache*, *Edge TTL* = 1 h ignorando el origen, y sin tocar la vigencia en el navegador (el `HttpClient` no cachea). `/paquetes/` no necesita regla: `.zip` se cachea por defecto | `cf-cache-status: MISS` en el primer pedido y `HIT` en el segundo |
| **8.3 Código** | Subagente, revisado por el agente | `FuenteActualizacionesR2` deja de enviar `Cache-Control: no-cache` (si no, una PC podría saltearse la caché), con su test. `release.yml` sube manifiesto y firma con `public, max-age=3600` y, al final, **purga** las dos URL del canal `piloto` (`POST /zones/{zone_id}/purge_cache` con `files`). `promover-version.yml` hace lo mismo con `estable`. Si faltan los datos de la purga, `::notice::` y se sigue: la versión igual aparece al vencer la hora | Build, `FuenteActualizacionesR2Tests` y validación del YAML en verde |
| **8.4 Configuración de GitHub** | Estudiante | Secreto `CLOUDFLARE_PURGE_TOKEN` (token propio, **distinto** del OAuth del MCP, con un único permiso: *Zone › Cache Purge › Purge* sobre esa zona), secreto `CLOUDFLARE_ZONE_ID` y variable `ACTUALIZACIONES_URL_BASE` (`https://<dominio>/`) | `release.yml` purga sin avisos |
| **8.5 Documentación** | Agente | Este plan (§4.1, §5 y estado), `SISTEMA_DE_CI_CD.md` (regla de caché, purga, secretos nuevos, filas de diagnóstico: `cf-cache-status: DYNAMIC` = la regla no aplica) | — |
| **8.6 Medición** | Estudiante y agente | A las 24 y 48 h, revisar las métricas del bucket (operaciones clase B) y la analítica de caché de la zona | Lecturas a R2 del orden de 50 por día |

### 12.3 Archivos

| Archivo | Cambio |
| :--- | :--- |
| `src/Retail.Infrastructure/Actualizaciones/FuenteActualizacionesR2.cs` | Quitar el encabezado `Cache-Control: no-cache` del pedido del manifiesto y la firma; actualizar el comentario |
| `tests/Retail.Infrastructure.IntegrationTests/Actualizaciones/FuenteActualizacionesR2Tests.cs` | Un test que verifique que el pedido no fuerza a saltear la caché |
| `.github/workflows/release.yml` | `cache-control` del manifiesto y la firma; paso de purga |
| `.github/workflows/promover-version.yml` | `cache-control` y paso de purga del canal `estable` |
| `docs/SISTEMA_DE_CI_CD.md`, este plan | Documentación |

Sin cambios de Dominio, Aplicación, UI, base de datos ni scripts de instalación. El mapa semántico no cambia (no hay
archivos nuevos).

### 12.4 Riesgos

| Riesgo | Mitigación |
| :--- | :--- |
| El OAuth del MCP da acceso amplio a la cuenta de Cloudflare | Permisos mínimos al autorizar; relevamiento solo de lectura; toda escritura se muestra antes y requiere aprobación explícita; el MCP se registra en el ámbito del usuario, nunca en `.mcp.json` del repositorio |
| La regla nueva queda detrás de una existente que desactiva la caché para ese host | El relevamiento 8.1 revisa el orden y la verificación 8.2 exige `HIT` |
| La caché tiene un manifiesto y una firma de versiones distintas | Purga de ambos en la misma llamada; sin purga, la PC rechaza el par (la firma no coincide) y lo reintenta: nunca instala algo no firmado |
| Cloudflare desaloja la copia por poco uso | Solo implica más *miss* (más lecturas a R2), nunca un error |
| El token de purga se filtra | Solo permite purgar la caché de esa zona: no publica ni modifica nada |
| La versión nueva tarda en verse si la purga falla | Como máximo, la vigencia de 1 hora |
| El token de purga tiene alcance de zona: también podría purgar la caché de las otras apps de `nostos.com.ar` | Cloudflare no limita un token a un subdominio. El peor caso es más lecturas a R2 de esas apps, sin pérdida de datos; el token vive solo en un secreto de GitHub y los workflows purgan por URL, nunca `purge_everything` |
| El OAuth del MCP terminó con acceso total (la pantalla no permitía sumar permisos a una autorización de solo lectura) | Toda escritura se aprueba una por una y se verifica antes y después; al cerrar la Fase 8 se revoca la autorización (`/mcp` → *Clear authentication* y la app autorizada en el panel) |

### 12.5 Relevamiento y cambios aplicados (2026-12-08)

**La zona es compartida.** `nostos.com.ar` (plan Free) sirve cuatro buckets: `tonisoft` (`cdn.`), `storefront-assets`
(`assets.`) y `petthreads` (`cdn-petthreads.`), que son apps en producción, y `retail` (`retail.`). Restricción del
estudiante: **ningún cambio puede afectar a las otras apps**. Por eso todo cambio se limita a
`http.host eq "retail.nostos.com.ar"`, la regla se agrega con `POST …/rulesets/{id}/rules` (nunca reemplazando el
conjunto con `PUT`) y no se toca ningún ajuste global de la zona.

| Hallazgo del relevamiento | Consecuencia |
| :--- | :--- |
| 7 reglas de caché, versión 19: seis filtran por host de otras apps; "R2 - Caché Larga" no filtra host, pero solo actúa sobre `/icons/` y `/fonts/` | Ninguna se cruza con `/canales/` ni `/paquetes/` |
| Límite de tasa "R2 - Límite Global" sin host, sobre `/img/`, `/icons/` y `/fonts/`; reglas de firewall deshabilitadas | No afectan a Retail |
| **Bot Fight Mode** y **Browser Integrity Check** activos en toda la zona | Riesgo para `HttpClient`, que no envía `User-Agent`. Apagarlos afectaría a las otras apps: se descarta. El agente envía `User-Agent: Retail-Actualizador/<versión>` (8.3). Prueba con `curl` sin `User-Agent`: 404, no 403 |
| El dominio `retail.` exigía **TLS 1.3** mínimo | Windows 10 no soporta TLS 1.3 en SChannel. Se bajó a **1.2** (lo hizo el estudiante en el panel; afecta solo a ese dominio) |
| Bucket `retail` vacío, `r2.dev` deshabilitado | Correcto: solo se accede por el dominio propio |

| Cambio aplicado | Verificación |
| :--- | :--- |
| Regla "Retail - canales de actualización (Track 6.8, AU-17)", **posición 8 (última)**: `(http.host eq "retail.nostos.com.ar" and starts_with(http.request.uri.path, "/canales/"))`, *Edge TTL* 3.600 s ignorando el origen, **0 s para 4xx y 5xx**, navegador en *bypass*, *query string* fuera de la clave | El conjunto pasó a la versión 21 con 8 reglas; las 7 originales quedaron idénticas campo por campo. Un 200 se sirve desde el borde (`HIT`); un 404 vuelve como `EXPIRED`, es decir, no queda guardado |
| TLS mínimo de `retail.nostos.com.ar`: 1.3 → 1.2 | Releído: 1.2. Los otros dominios no cambiaron |

**Por qué TTL 0 en errores:** la primera prueba mostró que el 404 de un bucket vacío quedaba en caché una hora. Si R2
devolviera un 503 pasajero, las PC verían ese error durante toda la vigencia. Con TTL 0 solo se guarda la respuesta
correcta, igual que la regla de Petthreads.

