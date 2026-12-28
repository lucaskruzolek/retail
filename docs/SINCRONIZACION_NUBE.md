# Sincronización con la nube

Retail mantiene en Supabase una copia de la base para que los agentes de Claude consulten el negocio y preparen listas y
presupuestos aunque la PC servidor esté apagada. Cada dato viaja en un solo sentido:

| Dato | Sentido | Cuándo |
| :--- | :--- | :--- |
| Catálogo, precios, stock, ventas y demás tablas | Retail → nube | Cada 5 minutos, desde la PC servidor (`Retail.Cli sincronizar`) |
| Listas y presupuestos creados por agentes | Nube → Retail | Al iniciar Retail, con **Actualizar** y al abrir "Cargar" en el punto de venta |

* No se suben contraseñas ni registros técnicos. La copia **no reemplaza** el backup: un borrado local también llega a la nube.
* Los presupuestos conservan el precio, la fecha y el vencimiento con que se cotizaron. Si algo no se puede importar (por
  ejemplo, una lista con un nombre repetido), Retail avisa y deja el motivo en la nube.
* Sin token configurado, la función está apagada y Retail trabaja como siempre.

## Puesta en marcha

1. En la PC servidor, con esta versión instalada: `.\Retail.Cli.exe generar-tokens-nube`. Muestra tres valores secretos.
2. En Supabase, abrir **Project Settings → JWT Keys** del proyecto. Si lo ofrece, pulsar **Migrate JWT secret**. Crear una
   clave en espera (*standby key*) ES256 importando la **clave de firma** (valor 1) y pulsar **Rotate keys**. Supabase puede
   pedir unos 5 minutos de espera entre un paso y otro.
3. En cada PC que deba traer listas y presupuestos: `.\Retail.Cli.exe cifrar-token-nube`, pegar el **token de Retail**
   (valor 2) y agregar el resultado a `%ProgramData%\Retail\appsettings.local.json`. El cifrado solo sirve en esa PC.
4. En la PC servidor: `.\Retail.Cli.exe sincronizar`. La primera vez sube todo.
5. En la PC servidor, como administrador: `.\registrar-tarea-sincronizacion.ps1`.
6. Guardar el **token de los agentes** (valor 3) como secreto de red del environment de Claude Code, para el host del
   proyecto, en el encabezado `Authorization` con prefijo `Bearer`.
7. Cerrar la ventana de la consola. No conservar la clave de firma: permite crear tokens de cualquier rol.

Los tokens vencen a los 180 días: se repiten los pasos 1, 2, 3 y 6. Para anular los anteriores antes de tiempo, revocar su
clave en el mismo panel de Supabase.

## Uso por los agentes

Todos los pedidos van a `https://gfhozumootgytimsmhmm.supabase.co/rest/v1/` con el encabezado `apikey` (la clave pública de
`Nube:ClavePublica` en `appsettings.json`). El token lo agrega el environment.

```bash
curl -s "$URL/rest/v1/rpc/buscar_lista" -H "apikey: $CLAVE" -H "Content-Type: application/json" \
  -d '{"textos": ["cuaderno tapa dura rayado", "lapiz negro"]}'
```

| Función (`rpc/`) | Para qué |
| :--- | :--- |
| `buscar_lista(textos, opciones)` | Resolver una lista escolar entera en una consulta |
| `buscar_articulos`, `buscar_catalogo_proveedores` | Buscar por texto, marca, categoría, proveedor o código |
| `crear_presupuesto(renglones, titulo, id_cliente, vigencia_dias)` | Cotizar: el precio lo toma la base |
| `crear_lista(nombre, renglones)`, `descartar_pendiente(id)` | Crear una lista o anular algo que Retail todavía no importó |
| `reporte_resumen`, `reporte_ventas_por_periodo`, `reporte_ranking_articulos`, `reporte_rentabilidad`, `reporte_inventario`, `reporte_stock_critico`, `reporte_sin_movimiento` | Estadísticas ya calculadas, con los mismos criterios que el escritorio |
| `consultar(sql, limite)` | Otra consulta de solo lectura, con límite de filas |

`renglones` es `[{"id_articulo": 1, "cantidad": 2}]`. Retail los muestra en ese mismo orden. Antes de informar precios o stock, revisar en la tabla
`sincronizaciones` cuándo se actualizó la copia. No descargar tablas completas.

## Mantenimiento

* **Cambios de tablas:** toda migración de EF Core que agregue tablas o columnas necesita su par en `supabase/migrations/`.
  La prueba `TablaDeLaCopiaTests` falla si falta. Las reglas de compatibilidad están en `AGENTS.md`.
* **Aplicación automática:** cada PR que toca `supabase/` prueba las migraciones en un PostgreSQL vacío (`supabase.yml`). Al
  llegar a `main`, las aplica la integración de Supabase con GitHub, que se activa una vez en **Project Settings →
  Integrations**: repositorio `lucaskruzolek/retail`, directorio `.`, **Deploy to production** y rama `main`. Mientras no
  esté activa, se aplican a mano antes de instalar la versión.
* **`sincronizar --completo`:** vuelve a subir todo, por ejemplo si alguien tocó la copia a mano.
* **Lo ya subido** se recuerda en `%ProgramData%\Retail\sincronizacion-nube.estado`. Si se borra, se vuelve a subir todo.
* **"La nube no aceptó el token":** venció o su clave no se importó en Supabase.
