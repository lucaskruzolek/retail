-- Pruebas de permisos, búsquedas, pendientes y reportes. Corren en una transacción que se revierte: no dejan datos.
-- Cualquier diferencia corta la ejecución con un error; si terminan, la última fila dice "ok".
begin;
grant agente, retail_sync to current_user; -- para poder usar "set role" en las pruebas
create schema pruebas;

create function pruebas.verificar(condicion boolean, que text) returns void language plpgsql as $$
begin if condicion is not true then raise exception 'FALLÓ: %', que; end if; end $$;

create function pruebas.debe_fallar(rol text, sentencia text, codigo text) returns void language plpgsql as $$
begin
    begin
        execute format('set local role %I', rol);
        execute sentencia;
    exception when others then
        if sqlstate = codigo then reset role; return; end if;
        raise exception 'FALLÓ: % como % dio % (%), se esperaba %', sentencia, rol, sqlstate, sqlerrm, codigo;
    end;
    raise exception 'FALLÓ: % debió rechazarse para %', sentencia, rol;
end $$;
grant usage on schema pruebas to agente, retail_sync;
grant execute on all functions in schema pruebas to agente, retail_sync;

insert into rubros values (9001, now(), null, 'Escolar');
insert into categorias values (9001, now(), null, 9001, 'Cuadernos zz'), (9002, now(), null, 9001, 'Servicios zz');
insert into marcas values (9001, now(), null, 'Rivadavia');
insert into articulos (id_articulo, activo, avisa_stock_bajo, codigo_barras, costo_reposicion, created_at, deleted_at, descripcion,
    es_servicio, id_categoria, id_marca, porcentaje_ganancia, precio_venta, stock_actual, stock_minimo, tratamiento_iva) values
    (9001, true, true, '7790001', 60, now(), null, 'Cuaderno tapa dura ñandú 48 hojas', false, 9001, 9001, 50, 100, 5, 10, 'Gravado'),
    (9002, true, true, '7790002', 20, now(), null, 'Lápiz negro HB', false, null, null, 50, 40, 50, 10, 'Gravado'),
    (9003, true, false, null, 0, now(), null, 'Fotocopia', true, 9002, null, 0, 10, 0, 0, 'Gravado'),
    (9004, true, true, null, 5, now(), now(), 'Goma dada de baja', false, null, null, 50, 10, 0, 0, 'Gravado');
insert into proveedores (id_proveedor, clasifica_catalogo, created_at, cuit, razon_social, recargo_factura_porcentaje)
    values (9001, true, now(), '30000000000', 'Distribuidora Zeta', 0);
insert into catalogos_proveedores (id_catalogo, codigo_proveedor, created_at, descripcion_proveedor, es_carga_manual,
    fecha_actualizacion, id_proveedor, marca_proveedor, precio_costo)
    values (9001, 'ZZ-1', now(), 'CUADERNO TAPA DURA ÑANDÚ', false, now(), 9001, 'Rivadavia', 55);
insert into clientes (id_cliente, condicion_iva, created_at, limite_credito, numero_documento, razon_social_o_nombre, saldo_cuenta_corriente, tiene_cuenta_corriente)
    values (9001, 'ConsumidorFinal', now(), 0, '11222333', 'Cliente de prueba', 0, false);
-- Venta 1: 01/03/2020 23:30 en Argentina (02/03 en UTC), descuento general de 21 sobre 210. Venta 2: dada de baja. Venta 3: mes anterior.
insert into ventas (id_venta, created_at, deleted_at, descuento, descuento_items, fecha_hora, id_turno, id_usuario, subtotal, total) values
    (9001, now(), null, 21, 0, '2020-03-02 02:30Z', 1, 1, 210, 189),
    (9002, now(), now(), 0, 0, '2020-03-05 15:00Z', 1, 1, 500, 500),
    (9003, now(), null, 0, 0, '2020-03-01 02:30Z', 1, 1, 40, 40);
insert into detalle_ventas (id_detalle, cantidad, costo_unitario, created_at, id_articulo, id_venta, monto_descuento, precio_unitario, subtotal_item, tratamiento_iva) values
    (9001, 2, 60, now(), 9001, 9001, 0, 100, 200, 'Gravado'), (9002, 1, 0, now(), 9003, 9001, 0, 10, 10, 'Gravado'),
    (9003, 5, 60, now(), 9001, 9002, 0, 100, 500, 'Gravado'), (9004, 1, 20, now(), 9002, 9003, 0, 40, 40, 'Gravado');
insert into pagos_venta (id_pago, created_at, id_venta, medio_pago, monto) values
    (9001, now(), 9001, 'Efectivo', 100), (9002, now(), 9001, 'TransferenciaQr', 89), (9003, now(), 9002, 'Efectivo', 500);
insert into gastos (id_gasto, categoria, created_at, descripcion, fecha_emision, id_usuario, monto, numero_comprobante, tipo_comprobante)
    values (9001, 'Otros', now(), 'Gasto', '2020-03-31', 1, 9, '', 'Otro');

-- Liquidación con precios actualizados: suma 50 al resultado. La segunda está dada de baja.
insert into liquidaciones_cc (id_liquidacion, a_cuenta_aplicado, created_at, deleted_at, fecha_hora, id_cliente, id_turno, id_usuario,
    modo_precio, total, total_facturable, total_original) values
    (9001, 0, now(), null, '2020-03-20 15:00Z', 9001, 1, 1, 'Actualizado', 239, 239, 189),
    (9002, 0, now(), now(), '2020-03-20 15:00Z', 9001, 1, 1, 'Actualizado', 900, 900, 100);

-- 1. Lo que cada rol NO puede hacer (42501: permiso denegado).
select pruebas.debe_fallar('agente', x, '42501') from unnest(array[
    'update public.articulos set precio_venta = 1', 'delete from public.ventas', 'delete from public.liquidaciones_cc',
    'update public.liquidaciones_cc_ventas set importe_liquidado = 1', 'update public.liquidaciones_cc_renglones set importe = 1', 'insert into public.marcas values (1, now(), null, ''x'')',
    'insert into public.listas_pendientes (nombre) values (''x'')', 'update public.presupuestos_pendientes set total = 1',
    'update public.detalle_presupuestos_pendientes set precio_unitario = 1', 'truncate public.articulos', 'create table public.x (a int)',
    'select numero_documento from public.clientes', 'select telefono from public.clientes', 'select * from public.clientes',
    'select receptor_numero_documento from public.comprobantes_fiscales', 'select * from auth.users',
    'select public.consultar(''select numero_documento from clientes'')', 'select public.renglones_validos(''[]'')']) x;
select pruebas.debe_fallar('retail_sync', x, '42501') from unnest(array[
    'update public.presupuestos_pendientes set total = 1', 'delete from public.listas_pendientes',
    'update public.detalle_presupuestos_pendientes set precio_unitario = 1', 'select public.crear_lista(''x'', ''[]'')']) x;
select pruebas.debe_fallar(r, x, '42501') from unnest(array['anon', 'authenticated']) r, unnest(array[
    'select 1 from public.articulos', 'select 1 from public.ventas', 'select 1 from public.liquidaciones_cc',
    'select 1 from public.liquidaciones_cc_ventas', 'select 1 from public.liquidaciones_cc_renglones', 'select * from public.reporte_resumen(''2020-03-01'', ''2020-03-31'')', 'select 1 from public.items_vendidos', 'select public.consultar(''select 1'')',
    'select public.crear_lista(''x'', ''[]'')', 'select * from public.reporte_inventario()', 'select 1 from public.listas_pendientes']) x;
select pruebas.debe_fallar('agente', x, '22023') from unnest(array[
    'select public.consultar(''delete from articulos'')', 'select * from public.buscar_catalogo_proveedores()',
    'select public.crear_lista(''Lista zz'', ''[{"id_articulo": 9004, "cantidad": 1}]'')',
    'select public.crear_lista(''Lista zz'', ''[{"id_articulo": 9001, "cantidad": 0}]'')',
    'select public.crear_presupuesto(''[]'')', 'select public.crear_presupuesto(''[{"id_articulo": 9001, "cantidad": 1}]'', vigencia_dias => 91)']) x;

-- 2. Lo que el agente sí puede.
set local role agente;
select pruebas.verificar((select razon_social_o_nombre from public.clientes where id_cliente = 9001) = 'Cliente de prueba', 'ver el nombre del cliente');
select pruebas.verificar((select id_articulo = 9001 and coincide_todo from public.buscar_articulos('CUADERNOS nandu rivadabia', limite => 1)), 'buscar con plural, sin tildes y con error');
select pruebas.verificar((select array_agg(coalesce(id_articulo, 0) order by renglon) = '{9002,9001,0}'
    from public.buscar_lista(array['lapices negros hb', 'cuaderno ñandú rivadavia', 'qqqwwwzzz'], 1)), 'buscar una lista completa');
select pruebas.verificar((select id_articulo = 9001 from public.buscar_articulos(codigo => '7790001')), 'buscar por código de barras');
select pruebas.verificar((select not coincide_todo from public.buscar_articulos('ñandú inexistentexyz', limite => 1)), 'avisar que es solo parecido');
select pruebas.verificar((select id_catalogo = 9001 from public.buscar_catalogo_proveedores('cuadernos ñandu', marca => 'rivadavia', proveedor => 'zeta')), 'buscar en catálogos');
select pruebas.verificar((select id_catalogo = 9001 from public.buscar_catalogo_proveedores(codigo => 'ZZ-1')), 'buscar en catálogos por código');
select pruebas.verificar(not exists (select 1 from public.buscar_catalogo_proveedores($$x' or '1'='1 zz%$$)), 'inyección en la búsqueda');
select pruebas.verificar(public.consultar('select g from generate_series(1, 9) g', 3) @> '{"truncado": true}'
    and jsonb_array_length(public.consultar('select g from generate_series(1, 9) g', 3)->'filas') = 3, 'tope de filas de consultar');

select public.crear_lista('  Lista   zz ', '[{"id_articulo": 9001, "cantidad": 1}, {"id_articulo": 9001, "cantidad": 2}, {"id_articulo": 9002, "cantidad": 1}]');
select pruebas.verificar((select count(*) = 2 and sum(cantidad) = 4 from public.renglones_lista_pendientes r
    join public.listas_pendientes l on l.id = r.id_pendiente where l.nombre = 'Lista zz'), 'crear lista y sumar repetidos');
select public.crear_presupuesto('[{"id_articulo": 9001, "cantidad": 2}]', 'Presupuesto zz', 9001);
select public.crear_presupuesto('[{"id_articulo": 9002, "cantidad": 1}, {"id_articulo": 9001, "cantidad": 1}, {"id_articulo": 9002, "cantidad": 1}]', 'Orden zz');
select public.crear_lista('Orden zz', '[{"id_articulo": 9002, "cantidad": 1}, {"id_articulo": 9001, "cantidad": 1}]');
select pruebas.verificar((select array_agg(d.id_articulo order by d.orden) = array[9002, 9001] from public.detalle_presupuestos_pendientes d
    join public.presupuestos_pendientes p on p.id = d.id_pendiente where p.titulo = 'Orden zz'), 'presupuesto en el orden pedido');
select pruebas.verificar((select array_agg(r.id_articulo order by r.orden) = array[9002, 9001] from public.renglones_lista_pendientes r
    join public.listas_pendientes l on l.id = r.id_pendiente where l.nombre = 'Orden zz'), 'lista en el orden pedido');
reset role;
select pruebas.debe_fallar('agente', 'select public.crear_lista(''LISTA ZZ'', ''[{"id_articulo": 9001, "cantidad": 1}]'')', '23505');

-- 3. El presupuesto conserva el precio aunque Retail suba uno nuevo.
set local role retail_sync;
update public.articulos set precio_venta = 150 where id_articulo = 9001;
reset role;
select pruebas.verificar((select p.total = 200 and d.precio_unitario = 100 from public.presupuestos_pendientes p
    join public.detalle_presupuestos_pendientes d on d.id_pendiente = p.id where p.titulo = 'Presupuesto zz'), 'precio congelado');
set local role retail_sync;
update public.presupuestos_pendientes set estado = 'Importado', id_presupuesto = 1, procesado_en = now() where titulo = 'Presupuesto zz';
reset role;
set local role agente;
select pruebas.verificar(not public.descartar_pendiente((select id from public.presupuestos_pendientes where titulo = 'Presupuesto zz')), 'no descartar lo importado');
select pruebas.verificar(public.descartar_pendiente((select id from public.listas_pendientes where nombre = 'Lista zz')), 'descartar un pendiente');

-- 4. Reportes: zona horaria, bajas lógicas, descuento prorrateado y servicios sin costo.
select pruebas.verificar((select (cantidad_ventas, total_vendido, descuentos, ingreso_productos, costo_productos, margen_bruto, margen_porcentual, ingreso_servicios, gastos, resultado, ajustes_cuenta_corriente)
    = (1, 189.00, 21.00, 180.00, 120.00, 60.00, 33.33, 9.00, 9.00, 110.00, 50.00) from public.reporte_resumen('2020-03-01', '2020-03-31')), 'resumen');
select pruebas.verificar((select count(*) = 31 and sum(total_vendido) = 189 and max(total_vendido) filter (where inicio_periodo = '2020-03-01') = 189
    and sum(efectivo) = 100 and sum(transferencia_qr) = 89 from public.reporte_ventas_por_periodo('2020-03-01', '2020-03-31')), 'ventas por día');
select pruebas.verificar((select min(inicio_periodo) = '2020-02-24' and max(total_vendido) filter (where inicio_periodo = '2020-02-24') = 189
    from public.reporte_ventas_por_periodo('2020-03-01', '2020-03-31', 'semana')), 'ventas por semana desde el lunes');
select pruebas.verificar((select count(*) = 2 and max(total_vendido) filter (where inicio_periodo = '2020-02-01') = 40
    from public.reporte_ventas_por_periodo('2020-02-01', '2020-03-31', 'mes')), 'ventas por mes');
select pruebas.verificar((select (id_articulo, unidades, ingreso_neto) = (9001, 2::bigint, 180.00) from public.reporte_ranking_articulos('2020-03-01', '2020-03-31', limite => 1)), 'más vendidos');
select pruebas.verificar((select unidades = 0 from public.reporte_ranking_articulos('2020-03-01', '2020-03-31', menos_vendidos => true, limite => 1)), 'menos vendidos');
select pruebas.verificar((select (grupo, ingreso_neto, margen, margen_porcentual) = ('Cuadernos zz'::varchar, 180.00, 60.00, 33.33) from public.reporte_rentabilidad('2020-03-01', '2020-03-31')), 'rentabilidad');
select pruebas.verificar((select grupo = 'Fotocopia' and ingreso_neto = 9 and costo is null from public.reporte_rentabilidad('2020-03-01', '2020-03-31', 'servicio')), 'servicios');
select pruebas.verificar((select (articulos, bajo_minimo, valor_costo, valor_venta) = (1, 1, 300.00, 750.00) from public.reporte_inventario(9001)), 'inventario');
select pruebas.verificar((select (id_articulo, faltante) = (9001, 5) from public.reporte_stock_critico(9001)), 'stock crítico');
select pruebas.verificar((select id_articulo = 9001 and ultima_venta = '2020-03-02 02:30Z' and capital_inmovilizado = 300 from public.reporte_sin_movimiento(90, 9001)), 'sin movimiento');
reset role;

rollback;
select 'ok' as resultado;
