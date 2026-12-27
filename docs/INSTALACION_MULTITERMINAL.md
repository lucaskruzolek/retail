# Instalación de Retail POS en red (varias cajas)

Guía para la persona que instala el sistema en el local. No hace falta saber programar: son pasos para copiar y pegar en
PowerShell. Si el local tiene **una sola PC**, no necesita esta guía: alcanza con instalar SQL Server Express, descomprimir
el ZIP, ejecutar `Retail.Cli migrar` y `Retail.Cli inicializar`, y abrir la aplicación.

## 1. Cómo queda armado

Una PC del local es **el servidor**: tiene la base de datos (SQL Server Express), el servicio de facturación electrónica
(`arcasdk`) y hace las copias de seguridad. Las demás PC son **terminales**: tienen la aplicación y se conectan al servidor
por la red del local. La PC servidor también puede usarse como caja.

```mermaid
flowchart LR
    subgraph SRV["PC servidor"]
        APPS["Retail POS<br/>(también como caja)"]
        SQL[("SQL Server Express<br/>RetailDb · puerto 1433")]
        ARCA["arcasdk<br/>facturación · puerto 8080"]
        TAREA["Copia diaria 21:00<br/>(tarea programada)"]
        APPS --> SQL
        TAREA --> SQL
    end
    T1["Terminal 1<br/>Retail POS"] -->|"login retail_app · 1433"| SQL
    T2["Terminal 2<br/>Retail POS"] -->|"login retail_app · 1433"| SQL
    T1 -->|"HTTP · 8080"| ARCA
    T2 -->|"HTTP · 8080"| ARCA
    ARCA -->|"Internet"| FISCO["ARCA"]
```

Qué se hace dónde:

| Tarea | Dónde |
| :--- | :--- |
| Base de datos, copias de seguridad, restauración, actualizar la base (`Retail.Cli migrar`) | **Solo en la PC servidor** |
| Facturación electrónica (`arcasdk`) | **Solo en la PC servidor** |
| Vender, cobrar, cerrar caja, consultar el historial de copias | Cualquier PC |

Desde una terminal, la pantalla de copias muestra el historial pero no permite crear ni restaurar copias: lo explica con un
aviso. Es a propósito: restaurar reemplaza la base de **todas** las cajas.

## 2. Qué necesita antes de empezar

* El ZIP de la versión (`Retail-POS-win-x64.zip`) descargado de la página de versiones del proyecto.
* Una cuenta de **administrador de Windows** en cada PC.
* Las PC conectadas a la misma red del local, con la red marcada como **Privada** (Configuración > Red e Internet).
* En la PC servidor: el instalador de SQL Server Express (2019 o 2022) y el certificado fiscal de ARCA.
* Un nombre para cada PC que no cambie (el servidor sobre todo). Para ver el de una PC: `hostname`.
* Una **contraseña para la aplicación** (la va a pedir varias veces; anótela en un lugar seguro). Tiene que ser larga y
  tener mayúsculas, minúsculas y números.

Todos los comandos se escriben en PowerShell abierto con **Ejecutar como administrador**. Si Windows no deja ejecutar los
scripts, antes escriba en esa misma ventana: `Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass`.

## 3. Orden de la instalación

```mermaid
flowchart TD
    subgraph S["PC servidor (una sola vez)"]
        S1["1. Instalar SQL Server Express"] --> S2["2. Habilitar TCP/IP y abrir el puerto 1433"]
        S2 --> S3["3. Descomprimir el ZIP y convertir-instalacion.ps1"]
        S3 --> S4["4. Retail.Cli migrar e inicializar"]
        S4 --> S5["5. crear-login-aplicacion.ps1"]
        S5 --> S6["6. configurar-terminal.ps1 -ConexionMantenimiento"]
        S6 --> S7["7. Instalar arcasdk y abrir el puerto 8080"]
        S7 --> S8["8. registrar-tarea-backup.ps1"]
        S8 --> S9["9. registrar-tarea-actualizacion.ps1"]
    end
    subgraph T["Cada terminal"]
        T1["1. Descomprimir el ZIP y convertir-instalacion.ps1"] --> T2["2. configurar-terminal.ps1"]
        T2 --> T3["3. registrar-tarea-actualizacion.ps1"]
        T3 --> T4["4. Abrir Retail POS"]
        T4 --> T5["5. Un Gerente activa la PC"]
    end
    S --> T
```

## 4. PC servidor (una sola vez)

### 4.1 Instalar SQL Server Express

Ejecute el instalador de SQL Server Express (instalación **Básica**) con el nombre de instancia por defecto `SQLEXPRESS`.
Al terminar, el servicio de Windows se llama `MSSQL$SQLEXPRESS`. Hágalo con la cuenta de administrador que va a usar para
instalar todo lo demás: esa cuenta queda como administradora de la base.

### 4.2 Habilitar TCP/IP y abrir el puerto 1433

Por defecto SQL Server Express solo acepta conexiones desde la propia PC. Estos comandos lo abren a la red del local con el
puerto fijo 1433:

```powershell
# 1. Habilitar TCP/IP con el puerto fijo 1433
$instancia = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL').SQLEXPRESS
$tcp = "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\$instancia\MSSQLServer\SuperSocketNetLib\Tcp"
Set-ItemProperty -Path $tcp -Name Enabled -Value 1
Set-ItemProperty -Path "$tcp\IPAll" -Name TcpPort -Value "1433"
Set-ItemProperty -Path "$tcp\IPAll" -Name TcpDynamicPorts -Value ""

# 2. Reiniciar el servicio para que rija
Restart-Service -Name 'MSSQL$SQLEXPRESS' -Force

# 3. Permitir el puerto 1433 en el Firewall de Windows (solo redes Privadas y de dominio)
New-NetFirewallRule -DisplayName "Retail POS - SQL Server (1433)" -Direction Inbound -Protocol TCP -LocalPort 1433 -Action Allow -Profile Private,Domain
```

Lo mismo se puede hacer con el programa **SQL Server Configuration Manager**: Configuración de red de SQL Server >
Protocolos de SQLEXPRESS > TCP/IP > Habilitado; en la pestaña *Direcciones IP*, en **IPAll**, dejar vacío *Puertos
dinámicos TCP* y poner `1433` en *Puerto TCP*; reiniciar el servicio.

Comprobación (desde la propia PC servidor): `Test-NetConnection -ComputerName localhost -Port 1433` debe decir
`TcpTestSucceeded : True`.

### 4.3 Descomprimir la aplicación y convertir la instalación

Descomprima el ZIP en `C:\Program Files\Retail POS` **como administrador** (clic derecho en PowerShell > Ejecutar como
administrador, y luego `Expand-Archive`). Después ejecute `convertir-instalacion.ps1`, que acomoda los archivos para que la
aplicación se pueda actualizar sola:

```powershell
Expand-Archive -Path "$env:USERPROFILE\Downloads\Retail-POS-win-x64.zip" -DestinationPath "C:\Program Files\Retail POS" -Force
cd "C:\Program Files\Retail POS"
.\convertir-instalacion.ps1
cd "C:\Program Files\Retail POS\actual"
```

La conversión mueve todo el contenido del ZIP a `versiones\<versión>\` (por ejemplo `versiones\1.3.0\`), crea la carpeta
`descargas\` y el enlace `actual`, que apunta a la versión vigente. **De ahí en adelante, la aplicación y los scripts se
ejecutan siempre desde `C:\Program Files\Retail POS\actual`**: el acceso directo «Retail POS» que el script crea en el
Escritorio y en el Menú Inicio ya apunta ahí. Si algo falla a mitad de camino, el script deja la instalación como estaba.
Volver a ejecutarlo es seguro: si ya está convertida, lo avisa y no hace nada.

```text
C:\Program Files\Retail POS\
├── versiones\1.3.0\   Retail.App.exe, Retail.Cli.exe, scripts, ...
├── descargas\         ZIP en curso (lo usa la tarea de actualización)
└── actual  ─────────► versiones\1.3.0
```

Debe ser una carpeta que solo los administradores puedan modificar: las tareas programadas corren con máximos privilegios y
los scripts se niegan a seguir si cualquiera puede cambiar los archivos. El script también se niega si Retail POS (o la
herramienta o el servicio de facturación) está en ejecución. Los pasos siguientes se ejecutan desde `actual`.

### 4.4 Crear la base y el primer Gerente

```powershell
.\Retail.Cli.exe migrar
.\Retail.Cli.exe inicializar
.\Retail.Cli.exe cargar-diccionarios
```

`migrar` crea la base `RetailDb` y le aplica el esquema. `inicializar` crea la cuenta del primer Gerente (pide usuario y
contraseña; anótelas). `cargar-diccionarios` carga las listas de clasificación del catálogo. Esto va **antes** de crear el
login de la aplicación porque ese login necesita que la base ya exista.

### 4.5 Crear el login de la aplicación

```powershell
.\crear-login-aplicacion.ps1 -ReiniciarServicio
```

El script pide la contraseña de la aplicación dos veces (sin mostrarla). Hace tres cosas:

1. Activa la autenticación **mixta** ("SQL Server y Windows") y, con `-ReiniciarServicio`, reinicia SQL Server para que
   rija. Si prefiere reiniciarlo usted fuera del horario de venta, ejecútelo sin ese parámetro y reinicie el servicio
   después.
2. Crea el login `retail_app`.
3. Le da **solo** lo que la aplicación necesita (leer y escribir datos, y ejecutar los procedimientos). No puede cambiar
   la estructura de la base, ni hacer ni restaurar copias: si una terminal se viera comprometida, no alcanza para borrar la
   base.

Se puede volver a ejecutar sin problema (por ejemplo, para cambiar la contraseña o después de restaurar una copia antigua).

### 4.6 Configurar el propio servidor

```powershell
.\configurar-terminal.ps1 -Servidor ".\SQLEXPRESS" -ConexionMantenimiento -ProbarConexion
```

Pide la contraseña del paso anterior. Escribe `C:\ProgramData\Retail\appsettings.local.json` con la conexión de la
aplicación (con el login `retail_app`; la contraseña se guarda **cifrada** y solo sirve en esta PC) y, por el parámetro
`-ConexionMantenimiento`, una segunda conexión local con su usuario de Windows que se usa **solo** para las copias bajo
demanda, la restauración y la actualización de la base. `-ProbarConexion` verifica que todo funcione: debe decir
«Prueba de conexión: correcta».

### 4.7 Facturación electrónica (`arcasdk`)

El servicio `arcasdk` se instala **solo en la PC servidor**, con el certificado fiscal de ARCA, según su propia
documentación. Dos requisitos para que las terminales lo usen:

* Tiene que escuchar en el puerto **8080** y aceptar conexiones de la red (no solo de `localhost`).
* Abra el puerto en el Firewall de Windows:

```powershell
New-NetFirewallRule -DisplayName "Retail POS - Facturación (8080)" -Direction Inbound -Protocol TCP -LocalPort 8080 -Action Allow -Profile Private,Domain
```

El certificado fiscal **nunca** se copia a las terminales: ellas le piden las facturas al servidor.

### 4.8 Registrar la copia de seguridad diaria

```powershell
.\registrar-tarea-backup.ps1
```

Crea la tarea «Retail POS - Copia de seguridad diaria» (todos los días a las 21:00; si la PC estaba apagada, corre al
encenderla). Solo funciona en la PC servidor: si lo ejecuta en una terminal se niega y le indica qué hacer. Detalles en la
guía de copias de seguridad del manual.

### 4.9 Registrar la actualización automática

```powershell
.\registrar-tarea-actualizacion.ps1 -Canal estable
```

Crea la tarea «Retail - Actualización automática»: corre como `SYSTEM`, al iniciar Windows (con 2 minutos de demora) y
**cada 5 minutos en el servidor** (cada 60 en las terminales), y ejecuta `Retail.Cli actualizar` desde `actual`. Si no
hay una versión nueva no hace nada. Además les da a los usuarios de la PC permiso para **iniciarla** (no para modificarla): así
Retail POS la pide al aprobar una versión y al cerrarse, sin esperar al ciclo. En una PC que ya tenía la tarea, vuelva a
ejecutar el script una vez. `-Canal` escribe `Actualizaciones:Canal` en `C:\ProgramData\Retail\appsettings.local.json`
(sin tocar el resto del archivo): use **`estable`** en las PC del local y `piloto` solo en la PC de desarrollo. Ese archivo
lo crea `configurar-terminal.ps1`, que por eso va antes.

En el servidor, el script además le da a la cuenta `SYSTEM` el rol `db_owner` **solo sobre la base de Retail** (nunca
`sysadmin`): la tarea necesita migrar la base al instalar una versión nueva. También le da `ALTER ANY DATABASE`, para restaurar la copia
previa si la actualización falla. Las terminales no reciben permisos de SQL Server.
Para quitar la tarea: `.\registrar-tarea-actualizacion.ps1 -Quitar` (no revierte esos permisos).

## 5. Cada terminal

1. **Descomprima el ZIP y convierta la instalación**, igual que en el servidor (paso 4.3). No ejecute `migrar`,
   `inicializar` ni el registro de la copia de seguridad: eso es solo del servidor.
2. **Configure la PC.** En PowerShell como administrador, en `C:\Program Files\Retail POS\actual` (reemplace `PCSERVIDOR`
   por el nombre de la PC servidor):

   ```powershell
   .\configurar-terminal.ps1 -Servidor "PCSERVIDOR,1433" -ProbarConexion
   ```

   Pide la contraseña de la aplicación. Si la prueba de conexión dice «correcta», está lista. Usa el puerto 1433 directo
   (`PCSERVIDOR,1433`) para no depender del servicio *SQL Server Browser*; la dirección de facturación queda en
   `http://PCSERVIDOR:8080`. Si en el servidor usó otro puerto de facturación, agregue `-UrlFiscal "http://PCSERVIDOR:PUERTO"`.
3. **Registre la actualización automática** (paso 4.9; en una terminal no toca SQL Server):

   ```powershell
   .\registrar-tarea-actualizacion.ps1 -Canal estable
   ```

4. **Abra Retail POS** con el acceso directo «Retail POS» del Escritorio (abre `actual\Retail.App.exe`).
5. **Un Gerente activa la PC.** En el primer arranque, la aplicación avisa que la PC no está activada como terminal. Un
   Gerente inicia sesión en esa PC y, en la ventana «Activar esta PC», elige si es una terminal nueva o reemplaza a una
   existente. Desde ese momento cualquier usuario puede iniciar sesión.

## 6. Actualizar la aplicación

### 6.1 Cómo funciona la actualización automática

Cuando se publica una versión nueva, **no hay que descomprimir nada a mano**. Cada PC tiene la tarea «Retail - Actualización
automática» (paso 4.9) que consulta, con el canal de esa PC, si hay una versión nueva firmada. El orden es siempre el mismo:
primero el servidor, después las terminales.

```mermaid
sequenceDiagram
    autonumber
    participant G as Gerente (Ajustes)
    participant S as Tarea del servidor (cada 5 min)
    participant DB as Base de datos
    participant T as Tareas de las terminales (cada 60 min)

    S->>S: detecta una versión nueva y la registra como «disponible»
    G->>DB: aprueba: «esta noche a las HH:MM» o «ahora»
    S->>S: descarga, verifica la firma y el SHA-256, instala en versiones\X
    S->>DB: a la hora elegida, cierra las sesiones de todas las PC
    S->>DB: copia de seguridad, migra la base y cambia «actual» (si falla, restaura la copia)
    T->>DB: ¿la base ya tiene la migración de la versión nueva?
    T->>T: sí, y Retail POS cerrado: descarga, verifica y cambia «actual»
```

1. **El servidor primero.** En el canal `estable` la actualización del servidor necesita la aprobación de un Gerente:
   en **Ajustes → Actualizaciones** aparece la versión disponible y se elige «esta noche a las HH:MM» o «ahora». Con
   «ahora», **Retail POS se cierra en el momento en todas las PC** (las demás tardan unos segundos en enterarse). Con «esta
   noche», las cajas reciben un aviso, el último minuto muestra una cuenta regresiva y Retail POS se cierra a la hora elegida. En
   los dos casos una venta sin cobrar o un formulario sin guardar se pierden. Si una PC no responde, el servidor cierra su sesión
   a los 2 minutos. Mientras se actualiza nadie puede ingresar.
   La ventana «Actualizando Retail…» muestra el paso y el porcentaje, y se puede minimizar para seguir usando la PC. Si el
   servidor no empieza en 6 minutos, Retail POS se vuelve a abrir y explica qué revisar.
2. **Las terminales después.** Cada terminal se actualiza sola, sin aprobación, pero solo cuando la base ya tiene la
   migración que exige la versión nueva (es decir, cuando el servidor ya terminó) y Retail POS está cerrado en esa PC. Si el
   servidor todavía no terminó, la terminal lo espera mostrando el progreso. Al terminar, Retail POS se abre solo en el
   inicio de sesión.
3. **Si falla, vuelve atrás solo.** El servidor vuelve a la versión anterior y restaura la base desde la copia que tomó justo
   antes de actualizarla. Retail POS se abre con la versión de siempre y la actualización queda `Fallida`, con el motivo, en
   el historial. No se reintenta sola. La base que falló no se borra: queda en SQL Server como `RetailDb_Anterior_<fecha>`.

### 6.2 Dónde ver el resultado

* **Historial:** Retail POS → **Ajustes → Actualizaciones** muestra cada actualización con su estado (`Aprobada`,
  `Aplicada`, `Fallida`, `Cancelada`), quién la aprobó, cuándo y el detalle.
* **Registros de la tarea:** la tarea corre como `SYSTEM`, así que sus registros no están en la carpeta de ningún usuario sino en
  `C:\Windows\System32\config\systemprofile\AppData\Local\Retail POS\logs` (se abren como administrador). Los de la aplicación de
  cada usuario están en `%LOCALAPPDATA%\Retail POS\logs`.
* **Estado de la tarea:** `Get-ScheduledTaskInfo -TaskName "Retail - Actualización automática"`. `LastTaskResult` 0 es éxito o «sin
  novedades»; 3, «postergada» (hay sesiones abiertas o falta que el servidor termine); 1, falló (mire el registro); 2, uso incorrecto.
* **Versión instalada:** en una consola, desde `actual`, `.\Retail.Cli.exe version`.

### 6.3 Canal piloto y estable

El **canal** decide qué versiones ve cada PC. Las PC del local usan `estable`; la PC de desarrollo usa `piloto` y recibe
primero las versiones nuevas (ahí se aplican automáticamente). Lo que se promueve a `estable` es exactamente lo que ya se probó
en `piloto`. Para cambiar el canal de una PC: `.\registrar-tarea-actualizacion.ps1 -Canal estable` (o `piloto`).

### 6.4 Volver atrás en una emergencia

Se conservan la versión vigente y la anterior. Si una versión nueva anda mal y hay que volver **ahora**, en la PC afectada, con
Retail POS cerrado y desde `actual`, como administrador:

```powershell
.\Retail.Cli.exe actualizar --revertir
```

Apunta `actual` de nuevo a la versión anterior (instantáneo). Solo sirve si la versión anterior es compatible con la base,
que es lo normal porque las migraciones solo agregan. Si no lo es, se corrige con una versión nueva: no use `--revertir` como
rutina. La reversión queda en el registro de la herramienta, no en el historial de Ajustes.

### 6.5 Plan B: actualizar a mano

Si la tarea no puede actualizar (por ejemplo, no hay Internet en el local, o la tarea quedó rota), la actualización manual sigue
funcionando y es la misma operación que la instalación inicial:

1. Pida que **cierren Retail POS en todas las PC** (idealmente fuera del horario de venta) y espere a que no haya una
   actualización o copia en curso en la tarea programada.
2. En **cada PC** (servidor primero), descomprima el ZIP nuevo **sobre la carpeta raíz** `C:\Program Files\Retail POS` como
   administrador y vuelva a ejecutar el convertidor:

   ```powershell
   Expand-Archive -Path "$env:USERPROFILE\Downloads\Retail-POS-win-x64.zip" -DestinationPath "C:\Program Files\Retail POS" -Force
   cd "C:\Program Files\Retail POS"
   .\convertir-instalacion.ps1
   cd "C:\Program Files\Retail POS\actual"
   ```

   Como la raíz ya está convertida, los archivos sueltos del ZIP se interpretan como una versión nueva: el script lee su versión
   (`Retail.Cli.exe version`), la mueve a `versiones\<versión nueva>\` y redirige `actual` a ella. Es el camino más simple y
   seguro: no se mueve ni se enlaza nada a mano, la versión anterior queda en `versiones\` para volver atrás, y si algo falla
   el script deja todo como estaba. Si esa versión ya existe en `versiones\`, el script se detiene sin pisar nada.
   **La configuración de la PC no se pierde**: vive en `C:\ProgramData\Retail`, fuera de esa carpeta. No hace falta volver a
   ejecutar `configurar-terminal.ps1` ni `registrar-tarea-actualizacion.ps1`: las tareas apuntan a `actual`.
3. En la **PC servidor**, actualice la base. `migrar` cambia la estructura, y el login `retail_app` a propósito no tiene
   permiso para eso. En la PC servidor `Retail.Cli` usa la **conexión de mantenimiento** (la que escribió
   `configurar-terminal.ps1 -ConexionMantenimiento`, con su usuario de Windows):

   ```powershell
   .\Retail.Cli.exe migrar
   ```

   `migrar` toma antes una copia de seguridad verificada. Después, si la versión agregó tablas que usa la copia de
   seguridad, vuelva a ejecutar `.\registrar-tarea-backup.ps1`, `.\crear-login-aplicacion.ps1` y
   `.\registrar-tarea-actualizacion.ps1` (los permisos viven dentro de la base).
4. Abra primero la PC servidor y después las terminales.

Una terminal con una versión **más vieja** que la base no arranca: la aplicación avisa que hay que actualizarla.

## 7. Cuando algo falla

| Síntoma | Causa probable | Qué hacer |
| :--- | :--- | :--- |
| «Login failed for user 'retail_app'» o la prueba de conexión falla con un error de inicio de sesión | La contraseña no coincide, o SQL Server todavía no se reinició con la autenticación mixta | En el servidor, vuelva a ejecutar `.\crear-login-aplicacion.ps1 -ReiniciarServicio` y en la terminal `.\configurar-terminal.ps1 ...` con **la misma** contraseña |
| «Login failed for user 'NOMBREPC\usuario'» (un usuario de Windows en lugar de `retail_app`) | La terminal no tiene el archivo local: sigue conectando con el usuario de Windows | Ejecute `.\configurar-terminal.ps1` en esa PC. En una red sin dominio, el usuario de Windows de la terminal no existe para el servidor |
| «A network-related or instance-specific error» / no se encuentra el servidor | Nombre mal escrito, el puerto 1433 cerrado o TCP/IP deshabilitado | Desde la terminal: `Test-NetConnection -ComputerName PCSERVIDOR -Port 1433`. Si falla, revise el firewall del servidor (paso 4.2) y que las dos PC estén en red Privada |
| «La contraseña de la base guardada en appsettings.local.json no se puede descifrar en esta PC» | El archivo se copió desde otra PC, o se reinstaló Windows | Vuelva a ejecutar `.\configurar-terminal.ps1` en **esa** PC. Cada PC cifra la contraseña para sí misma |
| «Esta PC no está activada como terminal de la librería» | Primer arranque en una PC nueva (o se borró `C:\ProgramData\Retail\terminal.json`) | Un Gerente inicia sesión en esa PC y la activa (paso 5.5) |
| «… ya tiene una sesión abierta en la terminal «X»» | Cada usuario puede tener una sola sesión a la vez | Cierre la aplicación en esa otra PC, o espere 3 minutos si esa PC se apagó. |
| Las copias y la restauración no se pueden usar en una terminal | Es a propósito: solo se hacen en la PC servidor | Hágalo en la PC servidor. El historial se ve desde cualquier PC |
| Restaurar espera a que se desconecten terminales | La restauración avisa a las otras cajas y espera a que terminen la venta | Pida que cierren la aplicación; pasado el plazo puede elegir «restaurar igual» (las desconecta) |
| `registrar-tarea-backup.ps1` dice «Este script se ejecuta solo en la PC servidor» | Se ejecutó en una terminal | No hace falta: la copia diaria la hace el servidor. En las terminales use `configurar-terminal.ps1` |
| «No se pudo iniciar la tarea de Windows» o «El servidor no empezó la actualización» | En la PC servidor falta la tarea, o se registró con una versión que no dejaba iniciarla a los usuarios | En la PC servidor, PowerShell como administrador en `C:\Program Files\Retail POS\actual`: `.\registrar-tarea-actualizacion.ps1`. Si sigue pendiente, cancélela en Ajustes → Actualizaciones y vuelva a aprobarla |
| La actualización quedó **postergada** (`LastTaskResult` 3; en el historial no pasa de «Aprobada») | Hay sesiones de usuario abiertas en alguna PC, o Retail POS está abierto en esa PC | La tarea reintenta sola (cada 5 minutos en el servidor, cada 60 en las terminales) y al cerrar Retail POS. Una versión aprobada por un Gerente cierra las sesiones a la hora elegida; solo el canal `piloto`, que no pide aprobación, espera a que se cierren |
| La actualización falla con «firma inválida» (historial `Fallida`, `LastTaskResult` 1) | El manifiesto o el ZIP no coinciden con la firma: descarga cortada, o alguien alteró el archivo en el servidor de descargas | No se instaló nada y la aplicación sigue como estaba. Espere al siguiente intento; si se repite, **no instale a mano** ese ZIP: avise a quien publica las versiones |
| `registrar-tarea-actualizacion.ps1` o la tarea dice que la instalación **no está convertida** (falta el enlace `actual`) | La aplicación se descomprimió y nunca se ejecutó `convertir-instalacion.ps1` | Cierre Retail POS, ejecute `.\convertir-instalacion.ps1` como administrador en `C:\Program Files\Retail POS` y después `.\registrar-tarea-actualizacion.ps1` |
| `convertir-instalacion.ps1` se niega: «hay procesos ejecutándose» | Retail POS, la herramienta (por ejemplo, una copia o actualización en curso) o el servicio de facturación están abiertos | Cierre la aplicación en todas las sesiones de usuario de la PC, espere a que termine la tarea programada y vuelva a ejecutarlo |
| Una terminal no se actualiza (tarea «postergada» hora tras hora) | Está esperando al servidor: la base todavía no tiene la migración de la versión nueva | Es normal: se actualiza sola después de que el servidor aplique la versión. Si el servidor no avanza, un Gerente debe aprobarla en Ajustes → Actualizaciones, o aplicar el plan B (§6.5) en el servidor |
| Horarios o avisos que no coinciden entre las cajas | Los relojes de las PC están desfasados | Active la sincronización horaria de Windows en **todas** las PC (Configuración > Hora e idioma > Fecha y hora > Sincronizar ahora, y «Establecer la hora automáticamente»). Las sesiones y los avisos de mantenimiento dependen de la hora |

Los registros de la aplicación están en `%LOCALAPPDATA%\Retail POS\logs` del usuario que la usa; los de las tareas programadas
(copia y actualización), en `C:\Windows\System32\config\systemprofile\AppData\Local\Retail POS\logs`.

## 8. Resumen de comandos

| Dónde | Comando | Cuándo |
| :--- | :--- | :--- |
| Cada PC | `.\convertir-instalacion.ps1` | Una vez por PC, justo después de descomprimir el ZIP (también en el plan B de §6) |
| Servidor | `.\Retail.Cli.exe migrar`, `.\Retail.Cli.exe inicializar` | Una vez al instalar (`migrar` también en una actualización manual) |
| Servidor | `.\crear-login-aplicacion.ps1 -ReiniciarServicio` | Una vez; de nuevo si se restaura una copia antigua |
| Servidor | `.\configurar-terminal.ps1 -Servidor ".\SQLEXPRESS" -ConexionMantenimiento -ProbarConexion` | Una vez |
| Servidor | `.\registrar-tarea-backup.ps1` | Una vez; de nuevo si se restaura una copia antigua |
| Servidor | `.\registrar-tarea-actualizacion.ps1 -Canal estable` | Una vez (de nuevo solo para cambiar el canal) |
| Cada terminal | `.\configurar-terminal.ps1 -Servidor "PCSERVIDOR,1433" -ProbarConexion` | Una vez por PC |
| Cada terminal | `.\registrar-tarea-actualizacion.ps1 -Canal estable` | Una vez por PC |
| Cada PC | `.\Retail.Cli.exe actualizar --revertir` | Solo en una emergencia (§6.4) |

Más información técnica para quien mantiene el sistema: [`SISTEMA_DE_PERSISTENCIA.md`](SISTEMA_DE_PERSISTENCIA.md) (configuración
en capas y contraseña cifrada), [`SISTEMA_DE_CI_CD.md`](SISTEMA_DE_CI_CD.md) (contenido del ZIP) y la
[auditoría de concurrencia multiterminal](auditorias/auditoria-concurrencia-multiterminal.md).
