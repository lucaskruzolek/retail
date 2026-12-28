---
name: presupuestar-lista
description: Presupuestar listas escolares o de materiales (texto o foto) con el catálogo de la librería en la nube. Usar solo al cotizar o al corregir criterios de cotización, no para cambios de código.
---

# Presupuestar una lista

Conexión y funciones disponibles: `docs/SINCRONIZACION_NUBE.md`, sección "Uso por los agentes".

1. Leer los criterios de Lucas (abajo): mandan sobre cualquier otra elección.
2. Revisar en `sincronizaciones` cuándo se actualizó la copia.
3. Buscar todos los renglones con `buscar_lista`. Las descripciones tienen abreviaturas: probar sinónimos
   (birome/bolígrafo) y revisar cada coincidencia, no tomar la primera.
4. Lo que no esté en el catálogo, buscarlo con `buscar_catalogo_proveedores` e informarlo aparte con su precio de costo.
5. Mostrar artículo, cantidad, importe y stock; marcar lo dudoso y lo que falta.
6. Llamar a `crear_presupuesto` solo cuando Lucas apruebe la cotización.

## Criterios de Lucas

Agregar acá, no en la memoria, cada corrección suya que valga para futuras cotizaciones.

* **Orden:** la cotización, el presupuesto y la lista (`renglones`) respetan el orden de la foto o del texto recibido.
* **Carpeta N° 3, si se piden anillos:** un par de anillos de 50 (`AROS DE CARPETA 50MM`, cantidad 2: se venden por unidad).
* **Carpeta N° 5:** un par de anillos de 40 (`AROS DE CARPETA 40MM`, cantidad 2).
* **Bolígrafo o birome:** dar preferencia a los BIC.
* **Regla, escuadra y semicírculo (transportador) pedidos juntos:** dar preferencia al set de geometría que trae las tres
  piezas (`SET GEOMETRIA ... X3`) en lugar de cotizarlas sueltas.
* **Etiquetas:** cada unidad (`ETIQUETAS / OJALILLOS / VARIOS (unidad)`) es una plancha de 12 etiquetas. Cotizar por plancha, no por
  etiqueta: si se piden dos carpetas con etiqueta, alcanza con una unidad.
