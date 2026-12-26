-- Reportes del tablero de Retail. Repiten las reglas de ReporteQueryService y ReporteService: si cambian allá, cambian acá.
-- Los días son locales de Argentina y los importes salen redondeados a 2 decimales.

create function public.inicio_dia(dia date) returns timestamptz
language sql stable parallel safe set search_path = ''
as $$ select dia::timestamp at time zone 'America/Argentina/Buenos_Aires' $$;

-- Ítems vendidos con el descuento general de la venta prorrateado. Incluye artículos dados de baja.
create view public.items_vendidos with (security_invoker = true) as
select v.id_venta, v.id_usuario, v.fecha_hora, a.id_articulo, a.id_categoria, a.id_marca, a.es_servicio, d.cantidad,
    d.subtotal_item - case when v.subtotal = 0 then 0 else v.descuento * d.subtotal_item / v.subtotal end as ingreso_neto,
    d.costo_unitario * d.cantidad as costo
from public.detalle_ventas d
join public.ventas v on v.id_venta = d.id_venta
join public.articulos a on a.id_articulo = d.id_articulo
where d.deleted_at is null and v.deleted_at is null;
revoke all on public.items_vendidos from anon, authenticated;
grant select on public.items_vendidos to agente;

create function public.reporte_resumen(desde date, hasta date)
returns table (cantidad_ventas integer, total_vendido numeric, descuentos numeric, ingreso_productos numeric,
    costo_productos numeric, margen_bruto numeric, margen_porcentual numeric, ingreso_servicios numeric,
    gastos numeric, resultado numeric)
language sql stable set search_path = ''
as $$
    with v as (
        select count(*)::integer as cantidad, round(coalesce(sum(total), 0), 2) as total,
            round(coalesce(sum(descuento + descuento_items), 0), 2) as descuentos
        from public.ventas
        where deleted_at is null and fecha_hora >= public.inicio_dia(desde) and fecha_hora < public.inicio_dia(hasta + 1)
    ), i as (
        select round(coalesce(sum(costo) filter (where not es_servicio), 0), 2) as costo,
            round(coalesce(sum(ingreso_neto) filter (where es_servicio), 0), 2) as servicios
        from public.items_vendidos
        where fecha_hora >= public.inicio_dia(desde) and fecha_hora < public.inicio_dia(hasta + 1)
    ), g as (
        select round(coalesce(sum(monto), 0), 2) as total from public.gastos
        where deleted_at is null and fecha_emision >= desde and fecha_emision < hasta + 1
    )
    select v.cantidad, v.total, v.descuentos, v.total - i.servicios, i.costo, v.total - i.servicios - i.costo,
        round((v.total - i.servicios - i.costo) / nullif(v.total - i.servicios, 0) * 100, 2),
        i.servicios, g.total, v.total - i.costo - g.total
    from v, i, g
$$;

-- agrupacion: 'dia', 'semana' (desde el lunes) o 'mes'. Los períodos sin ventas vienen en cero.
create function public.reporte_ventas_por_periodo(desde date, hasta date, agrupacion text default 'dia', id_usuario integer default null)
returns table (inicio_periodo date, cantidad_ventas integer, total_vendido numeric, descuentos numeric, efectivo numeric,
    tarjeta_debito numeric, tarjeta_credito numeric, transferencia_qr numeric, cuenta_corriente numeric)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
declare
    unidad text := case agrupacion when 'dia' then 'day' when 'semana' then 'week' when 'mes' then 'month' end;
begin
    if unidad is null then
        raise exception 'La agrupación debe ser dia, semana o mes.' using errcode = '22023';
    end if;
    return query
    with v as materialized (
        select x.id_venta, x.total, x.descuento + x.descuento_items as descuentos,
            date_trunc(unidad, x.fecha_hora at time zone 'America/Argentina/Buenos_Aires')::date as inicio
        from public.ventas x
        where x.deleted_at is null and x.fecha_hora >= public.inicio_dia(desde) and x.fecha_hora < public.inicio_dia(hasta + 1)
            and (reporte_ventas_por_periodo.id_usuario is null or x.id_usuario = reporte_ventas_por_periodo.id_usuario)
    ), t as (
        select inicio, count(*)::integer as cantidad, sum(total) as total, sum(v.descuentos) as descuentos from v group by inicio
    ), p as (
        select v.inicio,
            sum(monto) filter (where medio_pago = 'Efectivo') as efectivo,
            sum(monto) filter (where medio_pago = 'TarjetaDebito') as debito,
            sum(monto) filter (where medio_pago = 'TarjetaCredito') as credito,
            sum(monto) filter (where medio_pago = 'TransferenciaQr') as transferencia,
            sum(monto) filter (where medio_pago = 'CuentaCorriente') as cuenta
        from v join public.pagos_venta pv on pv.id_venta = v.id_venta and pv.deleted_at is null group by v.inicio
    )
    select s::date, coalesce(t.cantidad, 0), round(coalesce(t.total, 0), 2), round(coalesce(t.descuentos, 0), 2),
        round(coalesce(p.efectivo, 0), 2), round(coalesce(p.debito, 0), 2), round(coalesce(p.credito, 0), 2),
        round(coalesce(p.transferencia, 0), 2), round(coalesce(p.cuenta, 0), 2)
    from generate_series(date_trunc(unidad, desde::timestamp), hasta::timestamp, ('1 ' || unidad)::interval) s
    left join t on t.inicio = s::date
    left join p on p.inicio = s::date
    order by 1;
end $$;

-- criterio: 'unidades' o 'importe'. Los menos vendidos incluyen los artículos sin ninguna venta.
create function public.reporte_ranking_articulos(desde date, hasta date, criterio text default 'unidades',
    menos_vendidos boolean default false, id_categoria integer default null, id_marca integer default null, limite integer default 10)
returns table (id_articulo integer, descripcion varchar, codigo_barras varchar, categoria varchar, marca varchar,
    unidades bigint, ingreso_neto numeric)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
begin
    if criterio is null or criterio not in ('unidades', 'importe') then
        raise exception 'El criterio debe ser unidades o importe.' using errcode = '22023';
    end if;
    return query
    with vendidos as (
        select i.id_articulo, sum(i.cantidad) as unidades, sum(i.ingreso_neto) as ingreso from public.items_vendidos i
        where i.fecha_hora >= public.inicio_dia(desde) and i.fecha_hora < public.inicio_dia(hasta + 1)
        group by i.id_articulo
    ), filas as (
        select a.id_articulo, a.descripcion, a.codigo_barras, c.nombre_categoria, m.nombre_marca,
            coalesce(v.unidades, 0) as unidades, coalesce(v.ingreso, 0) as ingreso
        from public.articulos a
        left join vendidos v on v.id_articulo = a.id_articulo
        left join public.categorias c on c.id_categoria = a.id_categoria
        left join public.marcas m on m.id_marca = a.id_marca
        where (case when menos_vendidos then a.deleted_at is null else v.id_articulo is not null end)
            and (reporte_ranking_articulos.id_categoria is null or a.id_categoria = reporte_ranking_articulos.id_categoria)
            and (reporte_ranking_articulos.id_marca is null or a.id_marca = reporte_ranking_articulos.id_marca)
    )
    select f.id_articulo, f.descripcion, f.codigo_barras, f.nombre_categoria, f.nombre_marca, f.unidades, round(f.ingreso, 2)
    from filas f
    order by case when criterio = 'importe' then f.ingreso else f.unidades end * case when menos_vendidos then 1 else -1 end,
        case when menos_vendidos then f.descripcion end, f.id_articulo
    limit least(greatest(coalesce(limite, 10), 1), 100);
end $$;

-- agrupar_por: 'categoria', 'marca' o 'articulo' (solo productos), o 'servicio' (solo ingreso: su costo no es calculable).
create function public.reporte_rentabilidad(desde date, hasta date, agrupar_por text default 'categoria',
    id_categoria integer default null, id_marca integer default null, limite integer default 100)
returns table (id_grupo integer, grupo varchar, unidades bigint, ingreso_neto numeric, costo numeric, margen numeric, margen_porcentual numeric)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
begin
    if agrupar_por is null or agrupar_por not in ('categoria', 'marca', 'articulo', 'servicio') then
        raise exception 'agrupar_por debe ser categoria, marca, articulo o servicio.' using errcode = '22023';
    end if;
    return query
    with g as (
        select case agrupar_por when 'categoria' then i.id_categoria when 'marca' then i.id_marca else i.id_articulo end as id,
            sum(i.cantidad) as unidades, round(sum(i.ingreso_neto), 2) as ingreso, round(sum(i.costo), 2) as costo
        from public.items_vendidos i
        where i.fecha_hora >= public.inicio_dia(desde) and i.fecha_hora < public.inicio_dia(hasta + 1)
            and i.es_servicio = (agrupar_por = 'servicio')
            and (reporte_rentabilidad.id_categoria is null or i.id_categoria = reporte_rentabilidad.id_categoria)
            and (reporte_rentabilidad.id_marca is null or i.id_marca = reporte_rentabilidad.id_marca)
        group by 1
    )
    select g.id, coalesce(case agrupar_por when 'categoria' then c.nombre_categoria when 'marca' then m.nombre_marca else a.descripcion end,
            case agrupar_por when 'categoria' then 'Sin categoría' else 'Sin marca' end)::varchar,
        g.unidades, g.ingreso,
        case when agrupar_por <> 'servicio' then g.costo end,
        case when agrupar_por <> 'servicio' then g.ingreso - g.costo end,
        case when agrupar_por <> 'servicio' then round((g.ingreso - g.costo) / nullif(g.ingreso, 0) * 100, 2) end
    from g
    left join public.categorias c on agrupar_por = 'categoria' and c.id_categoria = g.id
    left join public.marcas m on agrupar_por = 'marca' and m.id_marca = g.id
    left join public.articulos a on agrupar_por in ('articulo', 'servicio') and a.id_articulo = g.id
    order by coalesce(g.ingreso - case when agrupar_por <> 'servicio' then g.costo else 0 end, 0) desc, 2
    limit least(greatest(coalesce(limite, 100), 1), 500);
end $$;

create function public.reporte_inventario(id_categoria integer default null, id_marca integer default null)
returns table (articulos integer, bajo_minimo integer, valor_costo numeric, valor_venta numeric)
language sql stable set search_path = ''
as $$
    select count(*)::integer, (count(*) filter (where a.activo and a.avisa_stock_bajo and a.stock_actual <= a.stock_minimo))::integer,
        round(coalesce(sum(a.stock_actual * a.costo_reposicion), 0), 2), round(coalesce(sum(a.stock_actual * a.precio_venta), 0), 2)
    from public.articulos a
    where a.deleted_at is null and not a.es_servicio
        and (reporte_inventario.id_categoria is null or a.id_categoria = reporte_inventario.id_categoria)
        and (reporte_inventario.id_marca is null or a.id_marca = reporte_inventario.id_marca)
$$;

create function public.reporte_stock_critico(id_categoria integer default null, id_marca integer default null, limite integer default 100)
returns table (id_articulo integer, descripcion varchar, categoria varchar, marca varchar, stock_actual integer,
    stock_minimo integer, faltante integer, costo_reposicion numeric, precio_venta numeric)
language sql stable set search_path = ''
as $$
    select a.id_articulo, a.descripcion, c.nombre_categoria, m.nombre_marca, a.stock_actual, a.stock_minimo,
        a.stock_minimo - a.stock_actual, a.costo_reposicion, a.precio_venta
    from public.articulos a
    left join public.categorias c on c.id_categoria = a.id_categoria
    left join public.marcas m on m.id_marca = a.id_marca
    where a.deleted_at is null and not a.es_servicio and a.activo and a.avisa_stock_bajo and a.stock_actual <= a.stock_minimo
        and (reporte_stock_critico.id_categoria is null or a.id_categoria = reporte_stock_critico.id_categoria)
        and (reporte_stock_critico.id_marca is null or a.id_marca = reporte_stock_critico.id_marca)
    order by a.stock_minimo - a.stock_actual desc, a.descripcion
    limit least(greatest(coalesce(limite, 100), 1), 500)
$$;

create function public.reporte_sin_movimiento(dias integer default 90, id_categoria integer default null,
    id_marca integer default null, limite integer default 100)
returns table (id_articulo integer, descripcion varchar, categoria varchar, marca varchar, stock_actual integer,
    ultima_venta timestamptz, capital_inmovilizado numeric)
language sql stable set search_path = ''
as $$
    with ultimas as (
        select d.id_articulo, max(v.fecha_hora) as ultima from public.detalle_ventas d
        join public.ventas v on v.id_venta = d.id_venta
        where d.deleted_at is null and v.deleted_at is null group by d.id_articulo
    )
    select a.id_articulo, a.descripcion, c.nombre_categoria, m.nombre_marca, a.stock_actual, u.ultima,
        round(a.stock_actual * a.costo_reposicion, 2)
    from public.articulos a
    left join ultimas u on u.id_articulo = a.id_articulo
    left join public.categorias c on c.id_categoria = a.id_categoria
    left join public.marcas m on m.id_marca = a.id_marca
    where a.deleted_at is null and not a.es_servicio and a.stock_actual > 0
        and (u.ultima is null or u.ultima < public.inicio_dia((now() at time zone 'America/Argentina/Buenos_Aires')::date - dias))
        and (reporte_sin_movimiento.id_categoria is null or a.id_categoria = reporte_sin_movimiento.id_categoria)
        and (reporte_sin_movimiento.id_marca is null or a.id_marca = reporte_sin_movimiento.id_marca)
    order by a.stock_actual * a.costo_reposicion desc, a.descripcion
    limit least(greatest(coalesce(limite, 100), 1), 500)
$$;

revoke execute on all functions in schema public from public, anon, authenticated;
grant execute on function public.inicio_dia, public.reporte_resumen, public.reporte_ventas_por_periodo,
    public.reporte_ranking_articulos, public.reporte_rentabilidad, public.reporte_inventario,
    public.reporte_stock_critico, public.reporte_sin_movimiento to agente;
