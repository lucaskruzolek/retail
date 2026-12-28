-- Las listas y los presupuestos conservan el orden en que se pidieron. Los anteriores a este cambio quedan sin orden.
alter table public.renglones_lista_pendientes add column orden integer;
alter table public.detalle_presupuestos_pendientes add column orden integer;

-- Devuelve los renglones en el orden recibido; un artículo repetido ocupa el lugar de su primera aparición.
create or replace function public.renglones_validos(renglones jsonb)
returns table (id_articulo integer, cantidad integer, descripcion varchar, precio_venta numeric)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
declare faltantes text;
begin
    if renglones is null or jsonb_typeof(renglones) <> 'array' or jsonb_array_length(renglones) = 0 then
        raise exception 'Indique al menos un artículo.' using errcode = '22023';
    end if;
    if exists (select 1 from jsonb_to_recordset(renglones) as r(id_articulo integer, cantidad integer)
               where r.id_articulo is null or r.cantidad is null or r.cantidad <= 0) then
        raise exception 'Cada renglón necesita id_articulo y una cantidad mayor que cero.' using errcode = '22023';
    end if;
    select string_agg(distinct r.id_articulo::text, ', ') into faltantes
    from jsonb_to_recordset(renglones) as r(id_articulo integer, cantidad integer)
    where not exists (select 1 from public.articulos a where a.id_articulo = r.id_articulo and a.deleted_at is null and a.activo);
    if faltantes is not null then
        raise exception 'Artículos inexistentes, inactivos o dados de baja: %.', faltantes using errcode = '22023';
    end if;
    return query
        select a.id_articulo, sum(r.cantidad)::integer, a.descripcion, a.precio_venta
        from rows from (jsonb_to_recordset(renglones) as (id_articulo integer, cantidad integer))
            with ordinality as r(id_articulo, cantidad, orden)
        join public.articulos a on a.id_articulo = r.id_articulo
        group by a.id_articulo, a.descripcion, a.precio_venta
        order by min(r.orden);
end $$;

create or replace function public.crear_lista(nombre text, renglones jsonb) returns uuid
language plpgsql security definer set search_path = ''
as $$
#variable_conflict use_variable
declare
    nuevo uuid;
    nombre_limpio text := trim(regexp_replace(coalesce(nombre, ''), '\s+', ' ', 'g'));
begin
    if nombre_limpio = '' or length(nombre_limpio) > 100 then
        raise exception 'El nombre de la lista debe tener entre 1 y 100 caracteres.' using errcode = '22023';
    end if;
    perform pg_advisory_xact_lock(hashtext('crear_lista'));
    if exists (select 1 from public.listas_articulos l where l.deleted_at is null and public.normalizar(l.nombre) = public.normalizar(nombre_limpio))
        or exists (select 1 from public.listas_pendientes l where l.estado = 'Pendiente' and public.normalizar(l.nombre) = public.normalizar(nombre_limpio)) then
        raise exception 'Ya existe una lista llamada "%".', nombre_limpio using errcode = '23505';
    end if;
    insert into public.listas_pendientes (nombre) values (nombre_limpio) returning id into nuevo;
    insert into public.renglones_lista_pendientes (id_pendiente, id_articulo, cantidad, orden)
        select nuevo, v.id_articulo, v.cantidad, v.orden
        from public.renglones_validos(renglones) with ordinality as v(id_articulo, cantidad, descripcion, precio_venta, orden)
        order by v.orden;
    return nuevo;
end $$;

create or replace function public.crear_presupuesto(
    renglones jsonb, titulo text default null, id_cliente integer default null, vigencia_dias integer default 15)
returns jsonb
language plpgsql security definer set search_path = ''
as $$
#variable_conflict use_variable
declare
    nuevo uuid := gen_random_uuid();
    vence date;
    suma numeric(18,2);
begin
    if vigencia_dias is null or vigencia_dias not between 1 and 90 then
        raise exception 'La vigencia debe estar entre 1 y 90 días.' using errcode = '22023';
    end if;
    if length(trim(titulo)) > 100 then
        raise exception 'El título no puede superar los 100 caracteres.' using errcode = '22023';
    end if;
    if id_cliente is not null and not exists (
        select 1 from public.clientes c where c.id_cliente = crear_presupuesto.id_cliente and c.deleted_at is null) then
        raise exception 'No existe un cliente activo con el identificador %.', id_cliente using errcode = '22023';
    end if;
    vence := (now() at time zone 'America/Argentina/Buenos_Aires')::date + vigencia_dias;
    insert into public.presupuestos_pendientes (id, titulo, id_cliente, fecha_vencimiento, total)
        values (nuevo, nullif(trim(titulo), ''), id_cliente, vence, 0);
    insert into public.detalle_presupuestos_pendientes (id_pendiente, id_articulo, descripcion, cantidad, precio_unitario, subtotal_item, orden)
        select nuevo, v.id_articulo, v.descripcion, v.cantidad, v.precio_venta, round(v.precio_venta * v.cantidad, 2), v.orden
        from public.renglones_validos(renglones) with ordinality as v(id_articulo, cantidad, descripcion, precio_venta, orden)
        order by v.orden;
    select sum(d.subtotal_item) into suma from public.detalle_presupuestos_pendientes d where d.id_pendiente = nuevo;
    update public.presupuestos_pendientes p set total = suma where p.id = nuevo;
    return jsonb_build_object('id', nuevo, 'total', suma, 'vence', vence);
end $$;
