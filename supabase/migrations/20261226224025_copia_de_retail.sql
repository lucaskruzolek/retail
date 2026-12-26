-- Copia en la nube de las tablas de negocio de Retail (SQL Server local -> Supabase, un solo sentido).
-- La base local manda: acá no hay claves foráneas ni índices únicos, para que el orden de subida no importe.
-- No se copian contraseñas, correos de recuperación ni registros técnicos (backups, restauraciones, actualizaciones).
-- Las fechas UTC de Retail son timestamptz; las fechas de comprobante de compras y gastos son días sin zona horaria.

create extension if not exists pg_trgm with schema extensions;
create extension if not exists unaccent with schema extensions;

-- Roles sin inicio de sesión: la API los toma del token (claim "role").
create role agente nologin noinherit;
create role retail_sync nologin noinherit;
grant agente, retail_sync to authenticator;
alter role agente set statement_timeout = '15s';
grant usage on schema public, extensions to agente, retail_sync;

-- Lo que se cree de acá en adelante no queda abierto a los roles públicos de Supabase.
alter default privileges in schema public revoke all on tables from anon, authenticated;
alter default privileges in schema public revoke all on sequences from anon, authenticated;
alter default privileges revoke execute on functions from public;
alter default privileges in schema public revoke execute on functions from public, anon, authenticated;

create table public.alias_marcas (
    id_alias integer primary key, alias varchar(100) not null, created_at timestamptz not null, deleted_at timestamptz,
    id_marca integer not null
);
create index ix_alias_marcas_alias on public.alias_marcas (alias);
create index ix_alias_marcas_id_marca on public.alias_marcas (id_marca);

create table public.articulos (
    id_articulo integer primary key, activo boolean not null, avisa_stock_bajo boolean not null, codigo_barras varchar(50),
    costo_reposicion numeric(18,2) not null, created_at timestamptz not null, deleted_at timestamptz,
    descripcion varchar(200) not null, es_servicio boolean not null, id_articulo_origen integer, id_catalogo_proveedor integer,
    id_categoria integer, id_marca integer, origen_categoria varchar(20), origen_marca varchar(20),
    porcentaje_ganancia numeric(18,4) not null, precio_venta numeric(18,2) not null, stock_actual integer not null,
    stock_minimo integer not null, tratamiento_iva varchar(20) not null, unidades_por_origen integer
);
create index ix_articulos_codigo_barras on public.articulos (codigo_barras);
create index ix_articulos_descripcion on public.articulos (descripcion);
create index ix_articulos_id_articulo_origen on public.articulos (id_articulo_origen);
create index ix_articulos_id_catalogo_proveedor on public.articulos (id_catalogo_proveedor);
create index ix_articulos_id_categoria on public.articulos (id_categoria);
create index ix_articulos_id_marca on public.articulos (id_marca);

create table public.articulos_codigos_barras (
    id_codigo_barras integer primary key, codigo varchar(50) not null, created_at timestamptz not null, deleted_at timestamptz,
    id_articulo integer not null
);
create index ix_articulos_codigos_barras_codigo on public.articulos_codigos_barras (codigo);
create index ix_articulos_codigos_barras_id_articulo on public.articulos_codigos_barras (id_articulo);

create table public.catalogos_proveedores (
    id_catalogo integer primary key, categoria_proveedor varchar(100), codigo_barras varchar(50),
    codigo_proveedor varchar(50) not null, created_at timestamptz not null, deleted_at timestamptz,
    descripcion_proveedor varchar(200) not null, es_carga_manual boolean not null, fecha_actualizacion timestamptz not null,
    fecha_clasificacion timestamptz, id_articulo integer, id_categoria_sugerida integer, id_marca_sugerida integer,
    id_proveedor integer not null, marca_proveedor varchar(100), precio_costo numeric(18,2) not null, rubro_proveedor varchar(100)
);
create index ix_catalogos_proveedores_id_articulo on public.catalogos_proveedores (id_articulo);
create index ix_catalogos_proveedores_id_categoria_sugerida on public.catalogos_proveedores (id_categoria_sugerida);
create index ix_catalogos_proveedores_id_marca_sugerida on public.catalogos_proveedores (id_marca_sugerida);
create index ix_catalogos_proveedores_id_proveedor_codigo_proveedor on public.catalogos_proveedores (id_proveedor, codigo_proveedor);
create index ix_catalogos_proveedores_id_proveedor_descripcion_proveedor on public.catalogos_proveedores (id_proveedor, descripcion_proveedor);
create index ix_catalogos_proveedores_id_proveedor_id_categoria_sugerida on public.catalogos_proveedores (id_proveedor, id_categoria_sugerida);
create index ix_catalogos_proveedores_id_proveedor_id_marca_sugerida on public.catalogos_proveedores (id_proveedor, id_marca_sugerida);

create table public.categorias (
    id_categoria integer primary key, created_at timestamptz not null, deleted_at timestamptz, id_rubro integer not null,
    nombre_categoria varchar(100) not null
);
create index ix_categorias_id_rubro on public.categorias (id_rubro);
create index ix_categorias_nombre_categoria on public.categorias (nombre_categoria);

create table public.categorias_monotributo (
    id_categoria_monotributo integer primary key, created_at timestamptz not null, deleted_at timestamptz,
    id_escala integer not null, letra char(1) not null, tope_ingresos numeric(18,2) not null
);
create index ix_categorias_monotributo_id_escala_letra on public.categorias_monotributo (id_escala, letra);

create table public.clientes (
    id_cliente integer primary key, condicion_iva varchar(30) not null, created_at timestamptz not null, deleted_at timestamptz,
    domicilio_fiscal varchar(200), email varchar(100), limite_credito numeric(18,2) not null, numero_documento varchar(20),
    razon_social_o_nombre varchar(150) not null, saldo_cuenta_corriente numeric(18,2) not null, telefono varchar(50),
    tiene_cuenta_corriente boolean not null, tipo_documento varchar(20)
);
create index ix_clientes_numero_documento on public.clientes (numero_documento);

create table public.cobranzas_clientes (
    id_cobranza integer primary key, created_at timestamptz not null, deleted_at timestamptz, fecha_hora timestamptz not null,
    id_cliente integer not null, id_turno integer not null, id_usuario integer not null, medio_pago varchar(30) not null,
    monto numeric(18,2) not null, referencia varchar(100)
);
create index ix_cobranzas_clientes_id_cliente on public.cobranzas_clientes (id_cliente);
create index ix_cobranzas_clientes_id_turno on public.cobranzas_clientes (id_turno);
create index ix_cobranzas_clientes_id_usuario on public.cobranzas_clientes (id_usuario);

create table public.compras (
    id_compra integer primary key, created_at timestamptz not null, deleted_at timestamptz, estado varchar(20) not null,
    fecha_emision timestamp not null, id_pedido_origen integer, id_proveedor integer not null, id_usuario integer not null,
    numero_comprobante varchar(50) not null, recargo_monto numeric(18,2) not null, recargo_porcentaje numeric(5,2) not null,
    subtotal numeric(18,2) not null, tipo_comprobante varchar(20) not null, total numeric(18,2) not null
);
create index ix_compras_id_usuario on public.compras (id_usuario);
create index ix_compras_id_proveedor_tipo_comprobante_numero_comprobante on public.compras (id_proveedor, tipo_comprobante, numero_comprobante);
create index ix_compras_id_pedido_origen on public.compras (id_pedido_origen);

create table public.comprobantes_fiscales (
    id_comprobante integer primary key, cae varchar(14), cantidad_intentos integer not null, created_at timestamptz not null,
    deleted_at timestamptz, estado varchar(30) not null, fecha_autorizacion timestamptz, fecha_comprobante date,
    fecha_ultimo_intento timestamptz, fecha_vto_cae date, id_venta integer not null, importe_total numeric(18,2) not null,
    motivo_ultimo_error varchar(500), numero_comprobante integer, punto_venta integer not null,
    receptor_condicion_iva varchar(30) not null, receptor_numero_documento varchar(20), receptor_tipo_documento varchar(20),
    tipo_comprobante varchar(20) not null
);
create index ix_comprobantes_fiscales_estado on public.comprobantes_fiscales (estado);
create index ix_comprobantes_fiscales_id_venta on public.comprobantes_fiscales (id_venta);
create index ix_comprobantes_fiscales_numeracion on public.comprobantes_fiscales (punto_venta, tipo_comprobante, numero_comprobante);

create table public.configuracion_comercial (
    id_configuracion_comercial integer primary key, categoria_monotributo char(1), condicion_fiscal_emisor varchar(30) not null,
    created_at timestamptz not null, cuit_emisor varchar(11), deleted_at timestamptz, domicilio_comercial_emisor varchar(200),
    ingresos_brutos_emisor varchar(20), inicio_actividades_emisor date, politica_facturacion varchar(30) not null,
    porcentaje_ganancia_predeterminado numeric(18,4) not null, razon_social_emisor varchar(150),
    redondeo_precio varchar(30) not null, tope_consumidor_final_anonimo numeric(18,2) not null
);

create table public.detalle_compras (
    id_detalle_compra integer primary key, cantidad integer not null, costo_unitario numeric(18,2) not null,
    created_at timestamptz not null, deleted_at timestamptz, id_articulo integer not null, id_compra integer not null,
    subtotal_item numeric(18,2) not null
);
create index ix_detalle_compras_id_articulo on public.detalle_compras (id_articulo);
create index ix_detalle_compras_id_compra on public.detalle_compras (id_compra);

create table public.detalle_pedidos (
    id_detalle_pedido integer primary key, cantidad integer not null, codigo_proveedor varchar(50) not null,
    costo_pactado numeric(18,2) not null, created_at timestamptz not null, deleted_at timestamptz,
    descripcion varchar(200) not null, id_articulo integer not null, id_catalogo_proveedor integer not null,
    id_pedido integer not null
);
create index ix_detalle_pedidos_id_articulo on public.detalle_pedidos (id_articulo);
create index ix_detalle_pedidos_id_catalogo_proveedor on public.detalle_pedidos (id_catalogo_proveedor);
create index ix_detalle_pedidos_id_pedido_id_catalogo_proveedor on public.detalle_pedidos (id_pedido, id_catalogo_proveedor);

create table public.detalle_presupuestos (
    id_detalle_presupuesto integer primary key, cantidad integer not null, created_at timestamptz not null, deleted_at timestamptz,
    descripcion varchar(200) not null, id_articulo integer not null, id_presupuesto integer not null,
    monto_descuento numeric(18,2) not null, precio_unitario_pactado numeric(18,2) not null, subtotal_item numeric(18,2) not null,
    tipo_descuento varchar(20), valor_descuento numeric(18,2)
);
create index ix_detalle_presupuestos_id_articulo on public.detalle_presupuestos (id_articulo);
create index ix_detalle_presupuestos_id_presupuesto on public.detalle_presupuestos (id_presupuesto);

create table public.detalle_ventas (
    id_detalle integer primary key, cantidad integer not null, costo_unitario numeric(18,2) not null,
    created_at timestamptz not null, deleted_at timestamptz, id_articulo integer not null, id_venta integer not null,
    monto_descuento numeric(18,2) not null, precio_unitario numeric(18,2) not null, subtotal_item numeric(18,2) not null,
    tipo_descuento varchar(20), tratamiento_iva varchar(20) not null, valor_descuento numeric(18,2)
);
create index ix_detalle_ventas_id_articulo on public.detalle_ventas (id_articulo);
create index ix_detalle_ventas_id_venta on public.detalle_ventas (id_venta);

create table public.equivalencias_clasificacion (
    id_equivalencia integer primary key, created_at timestamptz not null, deleted_at timestamptz, id_categoria integer,
    id_marca integer, id_proveedor integer not null, texto varchar(100) not null, texto_rubro varchar(100),
    tipo varchar(20) not null
);
create index ix_equivalencias_clasificacion_id_categoria on public.equivalencias_clasificacion (id_categoria);
create index ix_equivalencias_clasificacion_id_marca on public.equivalencias_clasificacion (id_marca);
create index ix_equivalencias_clasificacion_texto on public.equivalencias_clasificacion (id_proveedor, tipo, texto_rubro, texto);

create table public.escalas_monotributo (
    id_escala_monotributo integer primary key, created_at timestamptz not null, deleted_at timestamptz,
    fuente varchar(500) not null, porcentaje_compras_exclusion numeric(5,2), precio_unitario_maximo numeric(18,2) not null,
    vigente_desde date not null
);
create index ix_escalas_monotributo_vigente_desde on public.escalas_monotributo (vigente_desde);

create table public.gastos (
    id_gasto integer primary key, categoria varchar(30) not null, created_at timestamptz not null, deleted_at timestamptz,
    descripcion varchar(200) not null, fecha_emision timestamp not null, id_proveedor integer, id_usuario integer not null,
    monto numeric(18,2) not null, numero_comprobante varchar(50) not null, tipo_comprobante varchar(20) not null
);
create index ix_gastos_fecha_emision on public.gastos (fecha_emision);
create index ix_gastos_id_usuario on public.gastos (id_usuario);
create index ix_gastos_id_proveedor_tipo_comprobante_numero_comprobante on public.gastos (id_proveedor, tipo_comprobante, numero_comprobante);

create table public.listas_articulos (
    id_lista integer primary key, created_at timestamptz not null, deleted_at timestamptz, fecha_modificacion timestamptz not null,
    id_usuario_creador integer not null, nombre varchar(100) not null, tipo_descuento varchar(20), valor_descuento numeric(18,2)
);
create index ix_listas_articulos_id_usuario_creador on public.listas_articulos (id_usuario_creador);
create index ix_listas_articulos_nombre on public.listas_articulos (nombre);

create table public.marcas (
    id_marca integer primary key, created_at timestamptz not null, deleted_at timestamptz, nombre_marca varchar(100) not null
);
create index ix_marcas_nombre_marca on public.marcas (nombre_marca);

create table public.movimientos_caja (
    id_movimiento integer primary key, concepto varchar(200) not null, created_at timestamptz not null, deleted_at timestamptz,
    fecha_hora timestamptz not null, id_turno integer not null, monto numeric(18,2) not null, tipo_movimiento varchar(30) not null
);
create index ix_movimientos_caja_id_turno on public.movimientos_caja (id_turno);

create table public.pagos_venta (
    id_pago integer primary key, created_at timestamptz not null, deleted_at timestamptz, id_venta integer not null,
    medio_pago varchar(30) not null, monto numeric(18,2) not null, referencia_pago varchar(100)
);
create index ix_pagos_venta_id_venta on public.pagos_venta (id_venta);

create table public.pares_clasificacion (
    id_par integer primary key, created_at timestamptz not null, deleted_at timestamptz, id_categoria integer,
    id_termino integer not null, segunda_palabra varchar(50) not null
);
create index ix_pares_clasificacion_id_categoria on public.pares_clasificacion (id_categoria);
create index ix_pares_clasificacion_id_termino_segunda_palabra on public.pares_clasificacion (id_termino, segunda_palabra);

create table public.pedidos (
    id_pedido integer primary key, created_at timestamptz not null, deleted_at timestamptz, estado varchar(20) not null,
    fecha_cierre timestamptz, fecha_emision timestamptz, id_proveedor integer not null, id_usuario integer not null,
    motivo_cancelacion varchar(250)
);
create index ix_pedidos_id_usuario on public.pedidos (id_usuario);
create index ix_pedidos_id_proveedor on public.pedidos (id_proveedor);

create table public.prefijos_ean_marcas (
    id_prefijo integer primary key, created_at timestamptz not null, deleted_at timestamptz, id_marca integer not null,
    prefijo varchar(7) not null
);
create index ix_prefijos_ean_marcas_id_marca on public.prefijos_ean_marcas (id_marca);
create index ix_prefijos_ean_marcas_prefijo on public.prefijos_ean_marcas (prefijo);

create table public.presupuestos (
    id_presupuesto integer primary key, created_at timestamptz not null, deleted_at timestamptz, descuento numeric(18,2) not null,
    descuento_items numeric(18,2) not null, estado varchar(20) not null, fecha_cierre timestamptz,
    fecha_emision timestamptz not null, fecha_vencimiento date not null, id_cliente integer, id_presupuesto_reemplazado integer,
    id_usuario integer not null, subtotal numeric(18,2) not null, tipo_descuento varchar(20), titulo varchar(100),
    total numeric(18,2) not null, valor_descuento numeric(18,2)
);
create index ix_presupuestos_estado_fecha_vencimiento on public.presupuestos (estado, fecha_vencimiento);
create index ix_presupuestos_id_cliente on public.presupuestos (id_cliente);
create index ix_presupuestos_id_usuario on public.presupuestos (id_usuario);
create index ix_presupuestos_id_presupuesto_reemplazado on public.presupuestos (id_presupuesto_reemplazado);

create table public.proveedores (
    id_proveedor integer primary key, clasifica_catalogo boolean not null, created_at timestamptz not null,
    cuit varchar(20) not null, deleted_at timestamptz, email varchar(100), formato_columna_categoria varchar(100),
    formato_columna_codigo varchar(100), formato_columna_codigo_barras varchar(100), formato_columna_descripcion varchar(100),
    formato_columna_marca varchar(100), formato_columna_precio_costo varchar(100), formato_columna_rubro varchar(100),
    formato_fila_encabezado integer, razon_social varchar(150) not null, recargo_factura_porcentaje numeric(5,2) not null,
    telefono varchar(50)
);
create index ix_proveedores_cuit on public.proveedores (cuit);

create table public.renglones_lista (
    id_renglon_lista integer primary key, cantidad integer not null, created_at timestamptz not null, deleted_at timestamptz,
    id_articulo integer not null, id_lista integer not null, tipo_descuento varchar(20), valor_descuento numeric(18,2)
);
create index ix_renglones_lista_id_articulo on public.renglones_lista (id_articulo);
create index ix_renglones_lista_id_lista_id_articulo on public.renglones_lista (id_lista, id_articulo);

create table public.roles (
    id_rol integer primary key, created_at timestamptz not null, deleted_at timestamptz, descripcion varchar(200) not null,
    nombre_rol varchar(50) not null
);

create table public.rubros (
    id_rubro integer primary key, created_at timestamptz not null, deleted_at timestamptz, nombre_rubro varchar(100) not null
);
create index ix_rubros_nombre_rubro on public.rubros (nombre_rubro);

create table public.terminales (
    id_terminal integer primary key, created_at timestamptz not null, deleted_at timestamptz, nombre varchar(60) not null,
    nombre_equipo varchar(64) not null, punto_venta integer
);
create index ix_terminales_nombre on public.terminales (nombre);
create index ix_terminales_punto_venta on public.terminales (punto_venta);

create table public.terminos_clasificacion (
    id_termino integer primary key, created_at timestamptz not null, deleted_at timestamptz, id_categoria integer,
    termino varchar(50) not null
);
create index ix_terminos_clasificacion_id_categoria on public.terminos_clasificacion (id_categoria);
create index ix_terminos_clasificacion_termino on public.terminos_clasificacion (termino);

create table public.turnos_caja (
    id_turno integer primary key, cantidad_ventas integer not null, created_at timestamptz not null, deleted_at timestamptz,
    diferencia_efectivo numeric(18,2), estado varchar(20) not null, fecha_apertura timestamptz not null, fecha_cierre timestamptz,
    id_terminal integer not null, id_usuario integer not null, monto_retenido_en_caja numeric(18,2) not null,
    saldo_declarado_efectivo numeric(18,2), saldo_inicial numeric(18,2) not null, saldo_teorico_efectivo numeric(18,2) not null,
    total_egresos_efectivo numeric(18,2) not null, total_ingresos_efectivo numeric(18,2) not null,
    total_ventas_efectivo numeric(18,2) not null, total_ventas_electronicas numeric(18,2) not null
);
create index ix_turnos_caja_id_terminal on public.turnos_caja (id_terminal);
create index ix_turnos_caja_id_usuario on public.turnos_caja (id_usuario);

create table public.usuarios (
    id_usuario integer primary key, apellido varchar(50) not null, created_at timestamptz not null, deleted_at timestamptz,
    id_rol integer not null, nombre varchar(50) not null, nombre_usuario varchar(50) not null
);
create index ix_usuarios_id_rol on public.usuarios (id_rol);
create index ix_usuarios_nombre_usuario on public.usuarios (nombre_usuario);

create table public.ventas (
    id_venta integer primary key, created_at timestamptz not null, deleted_at timestamptz, descuento numeric(18,2) not null,
    descuento_items numeric(18,2) not null, fecha_hora timestamptz not null, id_cliente integer, id_lista_origen integer,
    id_presupuesto_origen integer, id_turno integer not null, id_usuario integer not null, subtotal numeric(18,2) not null,
    tipo_descuento varchar(20), total numeric(18,2) not null, valor_descuento numeric(18,2)
);
create index ix_ventas_fecha_hora on public.ventas (fecha_hora);
create index ix_ventas_id_cliente on public.ventas (id_cliente);
create index ix_ventas_id_lista_origen on public.ventas (id_lista_origen);
create index ix_ventas_id_turno on public.ventas (id_turno);
create index ix_ventas_id_usuario on public.ventas (id_usuario);
create index ix_ventas_id_presupuesto_origen on public.ventas (id_presupuesto_origen);

-- Cuándo se subió cada tabla por última vez: permite saber qué tan actual es la copia.
create table public.sincronizaciones (
    tabla varchar(100) primary key, ultima_sincronizacion timestamptz not null default now(), filas integer not null default 0
);

-- Permisos: retail_sync escribe la copia; agente solo la lee.
do $$
declare t text;
begin
    for t in select tablename from pg_tables where schemaname = 'public' loop
        execute format('alter table public.%I enable row level security', t);
        execute format('revoke all on public.%I from anon, authenticated', t);
        execute format('create policy retail_sync_total on public.%I for all to retail_sync using (true) with check (true)', t);
        execute format('create policy agente_lectura on public.%I for select to agente using (true)', t);
        execute format('grant select, insert, update, delete on public.%I to retail_sync', t);
        execute format('grant select on public.%I to agente', t);
    end loop;
end $$;

-- El agente no ve documentos ni datos de contacto de los clientes.
revoke select on public.clientes, public.comprobantes_fiscales from agente;
grant select (id_cliente, condicion_iva, created_at, deleted_at, limite_credito, razon_social_o_nombre,
    saldo_cuenta_corriente, tiene_cuenta_corriente) on public.clientes to agente;
grant select (id_comprobante, cae, cantidad_intentos, created_at, deleted_at, estado, fecha_autorizacion, fecha_comprobante,
    fecha_ultimo_intento, fecha_vto_cae, id_venta, importe_total, motivo_ultimo_error, numero_comprobante, punto_venta,
    receptor_condicion_iva, tipo_comprobante) on public.comprobantes_fiscales to agente;
