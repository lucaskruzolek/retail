# Track 4.3 · Envío del pedido al proveedor (texto, imagen y WhatsApp)

> Rama `feat/envio-pedido-proveedor` · amplía `RF-28`/`RF-29` · Agregado `Pedido` (Track 4.3, L1) y pantalla IU-12.

## 1. Objetivo

Desde el detalle de un pedido **Borrador** o **Emitido**, el operador puede mandarle la lista al proveedor de cinco formas,
agrupadas en un único botón **"Enviar al proveedor ▾"**:

| | Por su cuenta | Por WhatsApp |
| :--- | :--- | :--- |
| **Texto** | Copiar texto | Abrir WhatsApp con el texto escrito |
| **Imagen** | Guardar imagen… · Copiar imagen | Copiar la imagen y abrir el chat (se pega con Ctrl+V) |

## 2. Decisiones

| Id | Decisión | Motivo |
| :--- | :--- | :--- |
| EP-01 | WhatsApp se abre con `https://wa.me/<dígitos>?text=<texto codificado>`. | Mecanismo público de *click-to-chat*; funciona con WhatsApp Web y Desktop sin credenciales. |
| EP-02 | "Enviar como imagen" = copiar la imagen al portapapeles + abrir el chat; el operador pega con Ctrl+V. | `wa.me` solo acepta texto. Se descartan el panel Compartir de Windows (interop COM, sin contacto preseleccionado) y la WhatsApp Business Cloud API (verificación, plantillas, costo). |
| EP-03 | Solo se usa el teléfono si está en **formato internacional** (empieza con `+`); si no, se abre `wa.me` sin número y WhatsApp muestra su selector de contactos. | Convertir un número local (`011 15 …`) a internacional exige una heurística frágil (códigos de área de largo variable, el 15), prohibida por AGENTS.md. |
| EP-04 | El envío **no incluye precios**: código del proveedor, descripción y cantidad. | Decisión del estudiante: evita discusiones de precio por el canal del pedido. |
| EP-05 | Enviar no emite. Si el pedido es Borrador, tras una acción exitosa se pregunta "¿Marcar como emitido?". | La app no puede saber si el mensaje realmente se envió. |
| EP-06 | Las acciones se deshabilitan mientras haya cantidades sin guardar. | Se enviaría lo que está en la base y no lo que se ve en pantalla. |
| EP-07 | Cada imagen lleva como máximo 35 renglones; un pedido más largo se parte en varias PNG ("Imagen 1 de 3"). Copiar solo copia la primera y avisa. | WhatsApp comprime las imágenes muy altas hasta volverlas ilegibles. |
| EP-08 | Si la URL de WhatsApp supera 8000 caracteres, se copia el texto, se abre el chat sin texto y se avisa que hay que pegarlo. | Evita el límite de longitud de la línea de comandos y del navegador. |
| EP-09 | La imagen se dibuja con **QuestPDF** (`GenerateImages`), ya instalado, en Infraestructura, detrás de `IGeneradorImagenPedido`. | Sin NuGet nuevo; mismo patrón que `IExportadorPresupuestoPdf` (Inversión de Dependencias). |
| EP-10 | Portapapeles, `SaveFileDialog` y apertura del navegador pasan por `IPedidoDialogService`. | El ViewModel se prueba sin WPF con NSubstitute. |
| EP-11 | El texto y la imagen llevan **solo los renglones**: sin número de pedido, proveedor, fecha, totales ni nombre del comercio. Con varias imágenes se conserva "Imagen i de n". | Decisión del estudiante tras la revisión manual: el operador saluda en el chat y el proveedor ya sabe quién le escribe. |
| EP-12 | "Enviar al proveedor ▾" va en la fila de acciones, entre "Guardar cambios" y "Emitir pedido"; en un pedido emitido ocupa la fila sola. Usa el ícono `RegularShare` para no confundirse con "Emitir" (`RegularSend`). | Decisión del estudiante tras la revisión manual. |

## 3. Contratos

### Dominio
* `ReglasContacto.TelefonoInternacionalParaWhatsApp(string? telefono) : string?` → dígitos sin `+` si el teléfono es
  válido y empieza con `+`; `null` en cualquier otro caso.

### Aplicación
* `DTOs/Pedidos/PedidoParaEnvioDto`: `IdPedido`, `RazonSocialProveedor`, `TelefonoProveedor?`, `Estado`,
  `Renglones : IReadOnlyList<RenglonPedidoParaEnvioDto>`. El proveedor, el teléfono y el estado los usa la pantalla, no el contenido (EP-11).
* `DTOs/Pedidos/RenglonPedidoParaEnvioDto`: `CodigoProveedor`, `Descripcion`, `Cantidad`.
* `IPedidoQueryService.ObtenerParaEnvioAsync(int idPedido, CancellationToken)` → proyección `AsNoTracking` (Ley 8).
* `IPedidoService.ObtenerParaEnvioAsync(int idPedido, CancellationToken)` y
  `IPedidoService.GenerarImagenesAsync(PedidoParaEnvioDto, CancellationToken) : Task<IReadOnlyList<byte[]>>`.
* `Services/TextoEnvioPedido.Componer(PedidoParaEnvioDto) : string` (función pura):

```text
• [AB-123] Cuaderno Rivadavia 48 h × 10
• Lápiz negro HB × 5
```

* `Interfaces/Infrastructure/IGeneradorImagenPedido.GenerarAsync(PedidoParaEnvioDto, CancellationToken) : Task<IReadOnlyList<byte[]>>`.

### Infraestructura
* `Pedidos/GeneradorImagenPedido` (Singleton): solo la tabla Código · Descripción · Cantidad (EP-11), con "Imagen i de n" si hay
  más de una. Unos 1080 px
  de ancho. QuestPDF corre en `Task.Run` (Ley 4).

### Presentación
* `IPedidoDialogService` suma `MostrarAviso`, `CopiarTexto`, `CopiarImagen`, `ElegirRutaImagen` y `AbrirEnlace`.
* `Helpers/PortapapelesSeguro.TryCopiarImagen(byte[] png)` con los mismos reintentos que `TryCopiar`.
* `Helpers/EnlaceWhatsApp.Crear(string? digitosTelefono, string? texto) : Uri?` (`null` si supera `LongitudMaximaUrl` = 8000).
* `PedidosViewModel`: `CopiarTextoCommand`, `GuardarImagenCommand`, `CopiarImagenCommand`, `EnviarTextoPorWhatsAppCommand`,
  `EnviarImagenPorWhatsAppCommand`; propiedad `PuedeEnviarseAlProveedor`.
* `PedidosView.xaml`: botón "Enviar al proveedor ▾" (`ToggleButton` + `MenuDesplegableHelper`) en el panel de detalle.
* `ProveedorFormDialog.xaml`: el ejemplo del teléfono pasa a `+54 9 11 4321-9876`, con una ayuda que explica que ese formato
  habilita WhatsApp.

## 4. Flujo

```mermaid
sequenceDiagram
    actor Op as Operador
    participant VM as PedidosViewModel
    participant Svc as IPedidoService
    participant Gen as IGeneradorImagenPedido
    participant Dlg as IPedidoDialogService
    Op->>VM: Enviar al proveedor ▸ WhatsApp (imagen)
    VM->>Svc: ObtenerParaEnvioAsync(id)
    Svc-->>VM: PedidoParaEnvioDto
    VM->>Svc: GenerarImagenesAsync(dto)
    Svc->>Gen: GenerarAsync(dto)
    Gen-->>VM: PNG[]
    VM->>Dlg: CopiarImagen(png[0])
    VM->>Dlg: AbrirEnlace(wa.me/549…)
    VM->>Dlg: MostrarAviso("Imagen copiada: pegala con Ctrl+V")
    opt Pedido en Borrador
        VM->>Dlg: Confirmar("¿Marcar como emitido?")
        VM->>Svc: EmitirAsync(id)
    end
```

## 5. Paquetes de trabajo

| Paquete | Capas | Ejecuta |
| :--- | :--- | :--- |
| A | Dominio, Aplicación, Infraestructura + sus tests | Subagente Sonnet |
| B | Presentación (ViewModel, vista, servicios de diálogo, helpers) + sus tests y capturas | Subagente Sonnet, después de A |
| Cierre | Revisión de diffs, compilación Release, tests afectados, `dotnet format`, mapa del proyecto | Orquestador |

## 6. Pruebas

* **Dominio:** `TelefonoInternacionalParaWhatsApp` (nulo, vacío, local, internacional con separadores, inválido).
* **Aplicación:** `TextoEnvioPedido.Componer` (solo renglones, código vacío, sin encabezado ni totales); `PedidoService` delega en la
  consulta y en el generador.
* **Infraestructura:** `PedidoQueryService.ObtenerParaEnvioAsync` (renglones, teléfono, fecha de referencia, inexistente →
  `null`); `GeneradorImagenPedido` (PNG válido, 35 renglones → 1 imagen, 36 → 2).
* **Presentación:** `EnlaceWhatsApp` (codificación de acentos, `&`, `#`, `×`; sin teléfono; tope de longitud); comandos del
  ViewModel (habilitación por estado y cambios sin guardar, avisos, pregunta de emisión, URL corta y larga, varias imágenes);
  captura del panel de detalle con el botón nuevo.
