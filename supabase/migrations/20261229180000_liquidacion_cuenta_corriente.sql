-- Liquidación de cuenta corriente y factura única (Módulo 5.10, RF-39). Solo cambios compatibles: columnas opcionales, una
-- columna que deja de ser obligatoria y tablas nuevas. Las PC con la versión anterior siguen sincronizando.
alter table public.ventas add column cuenta_corriente_cancelada_en timestamptz;
alter table public.comprobantes_fiscales add column id_liquidacion integer;
alter table public.comprobantes_fiscales alter column id_venta drop not null;
create index ix_comprobantes_fiscales_id_liquidacion on public.comprobantes_fiscales (id_liquidacion);
grant select (id_liquidacion) on public.comprobantes_fiscales to agente;

create table public.liquidaciones_cc (
    id_liquidacion integer primary key, a_cuenta_aplicado numeric(18,2) not null, created_at timestamptz not null,
    deleted_at timestamptz, fecha_hora timestamptz not null, id_cliente integer not null, id_cobranza integer,
    id_turno integer not null, id_usuario integer not null, modo_precio varchar(20) not null, total numeric(18,2) not null,
    total_facturable numeric(18,2) not null, total_original numeric(18,2) not null
);
create index ix_liquidaciones_cc_fecha_hora on public.liquidaciones_cc (fecha_hora);
create index ix_liquidaciones_cc_id_cliente on public.liquidaciones_cc (id_cliente);
create index ix_liquidaciones_cc_id_cobranza on public.liquidaciones_cc (id_cobranza);

create table public.liquidaciones_cc_ventas (
    id_venta_liquidada integer primary key, created_at timestamptz not null, deleted_at timestamptz,
    id_liquidacion integer not null, id_venta integer not null, importe_liquidado numeric(18,2) not null,
    importe_original numeric(18,2) not null, solo_cobro boolean not null
);
create index ix_liquidaciones_cc_ventas_id_liquidacion on public.liquidaciones_cc_ventas (id_liquidacion);
create index ix_liquidaciones_cc_ventas_id_venta on public.liquidaciones_cc_ventas (id_venta);

create table public.liquidaciones_cc_renglones (
    id_renglon_liquidacion integer primary key, bonificacion numeric(18,2) not null, cantidad integer not null,
    created_at timestamptz not null, deleted_at timestamptz, descripcion varchar(200) not null, id_articulo integer not null,
    id_liquidacion integer not null, id_venta integer not null, importe numeric(18,2) not null,
    precio_aplicado numeric(18,2) not null, precio_original numeric(18,2) not null, tratamiento_iva varchar(20) not null
);
create index ix_liquidaciones_cc_renglones_id_articulo on public.liquidaciones_cc_renglones (id_articulo);
create index ix_liquidaciones_cc_renglones_id_liquidacion on public.liquidaciones_cc_renglones (id_liquidacion);

-- Mismos permisos que el resto de la copia. No tienen datos personales: el cliente va solo como identificador.
do $$
declare t text;
begin
    foreach t in array array['liquidaciones_cc', 'liquidaciones_cc_ventas', 'liquidaciones_cc_renglones'] loop
        execute format('alter table public.%I enable row level security', t);
        execute format('revoke all on public.%I from anon, authenticated', t);
        execute format('create policy retail_sync_total on public.%I for all to retail_sync using (true) with check (true)', t);
        execute format('create policy agente_lectura on public.%I for select to agente using (true)', t);
        execute format('grant select, insert, update, delete on public.%I to retail_sync', t);
        execute format('grant select on public.%I to agente', t);
    end loop;
end $$;

-- El resumen suma los ajustes de precio de las liquidaciones, igual que el tablero de Retail. Cambian las columnas que
-- devuelve, así que hay que volver a crear la función y sus permisos.
drop function public.reporte_resumen(date, date);
create function public.reporte_resumen(desde date, hasta date)
returns table (cantidad_ventas integer, total_vendido numeric, descuentos numeric, ingreso_productos numeric,
    costo_productos numeric, margen_bruto numeric, margen_porcentual numeric, ingreso_servicios numeric,
    gastos numeric, resultado numeric, ajustes_cuenta_corriente numeric)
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
    ), a as (
        select round(coalesce(sum(total - total_original), 0), 2) as total from public.liquidaciones_cc
        where deleted_at is null and fecha_hora >= public.inicio_dia(desde) and fecha_hora < public.inicio_dia(hasta + 1)
    )
    select v.cantidad, v.total, v.descuentos, v.total - i.servicios, i.costo, v.total - i.servicios - i.costo,
        round((v.total - i.servicios - i.costo) / nullif(v.total - i.servicios, 0) * 100, 2),
        i.servicios, g.total, v.total - i.costo + a.total - g.total, a.total
    from v, i, g, a
$$;
revoke execute on function public.reporte_resumen(date, date) from public, anon, authenticated;
grant execute on function public.reporte_resumen(date, date) to agente;
