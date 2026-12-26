-- Búsquedas acotadas del catálogo y bandeja de listas y presupuestos que Retail importa.

-- Minúsculas y sin tildes. Es inmutable porque fija el diccionario: así se puede indexar.
create function public.normalizar(texto text) returns text
language sql immutable strict parallel safe set search_path = ''
as $$ select lower(extensions.unaccent('extensions.unaccent'::regdictionary, texto)) $$;

-- Palabras útiles de una búsqueda: sin signos ni conectores.
create function public.palabras_de_busqueda(texto text) returns text[]
language sql immutable parallel safe set search_path = ''
as $$
    select coalesce(array_agg(distinct p), '{}')
    from regexp_split_to_table(public.normalizar(coalesce(texto, '')), '[^a-z0-9ñ./]+') as p
    where p <> '' and p not in ('de', 'del', 'para', 'con', 'sin', 'y', 'o', 'x', 'la', 'el', 'los', 'las', 'un', 'una', 'por', 'en')
$$;

-- Cuántas palabras aparecen en el texto, exactas o parecidas (tolera errores de tipeo y plurales).
create function public.palabras_encontradas(palabras text[], texto text) returns integer
language sql immutable parallel safe set search_path = ''
as $$
    select count(*)::integer from unnest(palabras) p
    where strpos(texto, p) > 0 or (length(p) > 3 and extensions.word_similarity(p, texto) >= 0.6)
$$;

alter table public.articulos add column busqueda text generated always as (public.normalizar(descripcion)) stored;
alter table public.marcas add column busqueda text generated always as (public.normalizar(nombre_marca)) stored;
alter table public.catalogos_proveedores add column busqueda text
    generated always as (public.normalizar(descripcion_proveedor || ' ' || coalesce(marca_proveedor, ''))) stored;
create index ix_catalogos_proveedores_busqueda on public.catalogos_proveedores
    using gin (busqueda extensions.gin_trgm_ops) where deleted_at is null;
create index ix_catalogos_proveedores_codigo_barras on public.catalogos_proveedores (codigo_barras) where deleted_at is null;
create index ix_catalogos_proveedores_codigo_proveedor on public.catalogos_proveedores (codigo_proveedor) where deleted_at is null;

create index ix_articulos_busqueda on public.articulos using gin (busqueda extensions.gin_trgm_ops) where deleted_at is null;

-- Artículos que vende la librería. coincide_todo = false: es solo parecido a lo que se buscó.
create function public.buscar_articulos(
    texto text default null, marca text default null, categoria text default null,
    codigo text default null, solo_con_stock boolean default false, limite integer default 20)
returns table (id_articulo integer, descripcion varchar, marca_articulo varchar, categoria_articulo varchar,
    codigo_barras varchar, precio_venta numeric, stock_actual integer, es_servicio boolean, coincide_todo boolean)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
declare
    palabras text[] := public.palabras_de_busqueda(texto);
    normalizado text := public.normalizar(coalesce(texto, ''));
    marcas_nombradas integer[];
begin
    if cardinality(palabras) = 0 and nullif(trim(concat(marca, categoria, codigo)), '') is null then
        raise exception 'Indique un texto, una marca, una categoría o un código para buscar.' using errcode = '22023';
    end if;
    -- "cuaderno rivadavia": la marca puede venir dentro del texto.
    select coalesce(array_agg(m.id_marca), '{}') into marcas_nombradas
    from public.marcas m where public.palabras_encontradas(palabras, m.busqueda) > 0;

    return query
    with candidatos as materialized (
        select a.*, m.nombre_marca, c.nombre_categoria, a.busqueda || ' ' || coalesce(m.busqueda, '') as contenido
        from public.articulos a
        left join public.marcas m on m.id_marca = a.id_marca
        left join public.categorias c on c.id_categoria = a.id_categoria
        where a.deleted_at is null and a.activo
            and (cardinality(palabras) = 0 or a.busqueda operator(extensions.%>) any (palabras) or a.id_marca = any (marcas_nombradas))
            and (not solo_con_stock or a.stock_actual > 0 or a.es_servicio)
            and (marca is null or strpos(m.busqueda, public.normalizar(marca)) > 0)
            and (categoria is null or strpos(public.normalizar(c.nombre_categoria), public.normalizar(categoria)) > 0)
            and (codigo is null or a.codigo_barras = codigo or exists (
                select 1 from public.articulos_codigos_barras x
                where x.id_articulo = a.id_articulo and x.codigo = buscar_articulos.codigo and x.deleted_at is null))
    ),
    puntuados as (select c.*, public.palabras_encontradas(palabras, c.contenido) as encontradas from candidatos c)
    select p.id_articulo, p.descripcion, p.nombre_marca, p.nombre_categoria, p.codigo_barras,
        p.precio_venta, p.stock_actual, p.es_servicio, p.encontradas = cardinality(palabras)
    from puntuados p
    order by p.encontradas desc, (p.stock_actual > 0) desc, extensions.similarity(p.contenido, normalizado) desc, p.descripcion
    limit least(greatest(coalesce(limite, 20), 1), 50);
end $$;

-- Una lista escolar completa en una sola llamada: las mejores opciones de cada renglón, en el orden recibido.
create function public.buscar_lista(textos text[], opciones integer default 3)
returns table (renglon integer, buscado text, id_articulo integer, descripcion varchar, marca_articulo varchar,
    precio_venta numeric, stock_actual integer, coincide_todo boolean)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
begin
    if coalesce(cardinality(textos), 0) not between 1 and 80 then
        raise exception 'Indique entre 1 y 80 renglones.' using errcode = '22023';
    end if;
    return query
    select t.orden::integer, t.texto, b.id_articulo, b.descripcion, b.marca_articulo, b.precio_venta, b.stock_actual, b.coincide_todo
    from unnest(textos) with ordinality as t(texto, orden)
    left join lateral (
        select * from public.buscar_articulos(t.texto, limite => least(greatest(coalesce(opciones, 3), 1), 5))
        where cardinality(public.palabras_de_busqueda(t.texto)) > 0
    ) b on true
    order by t.orden, b.coincide_todo desc nulls last;
end $$;

-- Catálogos de proveedores (todas las planillas). Exige al menos un filtro y usa índices: nunca devuelve el catálogo entero.
create function public.buscar_catalogo_proveedores(
    texto text default null, marca text default null, proveedor text default null,
    codigo text default null, limite integer default 20)
returns table (id_catalogo integer, nombre_proveedor varchar, codigo_proveedor varchar, descripcion varchar,
    marca_catalogo varchar, codigo_barras varchar, precio_costo numeric, fecha_actualizacion timestamptz, id_articulo integer)
language plpgsql stable set search_path = ''
as $$
#variable_conflict use_column
declare
    palabras text[] := public.palabras_de_busqueda(concat_ws(' ', texto, marca));
    condiciones text := '';
    palabra text;
begin
    if cardinality(palabras) = 0 and nullif(trim(codigo), '') is null then
        raise exception 'Indique un texto, una marca o un código para buscar.' using errcode = '22023';
    end if;

    foreach palabra in array palabras loop
        condiciones := condiciones || case when length(palabra) > 3
            then format(' and (c.busqueda like %L or c.busqueda operator(extensions.%%>) %L)', '%' || palabra || '%', palabra)
            else format(' and c.busqueda like %L', '%' || palabra || '%') end;
    end loop;

    if nullif(trim(codigo), '') is not null then
        condiciones := condiciones || format(' and (c.codigo_proveedor = %1$L or c.codigo_barras = %1$L)', trim(codigo));
    end if;

    if proveedor is not null then
        condiciones := condiciones || format(' and strpos(public.normalizar(p.razon_social), public.normalizar(%L)) > 0', proveedor);
    end if;

    return query execute format($q$
        select c.id_catalogo, p.razon_social, c.codigo_proveedor, c.descripcion_proveedor, c.marca_proveedor,
            c.codigo_barras, c.precio_costo, c.fecha_actualizacion, c.id_articulo
        from public.catalogos_proveedores c
        join public.proveedores p on p.id_proveedor = c.id_proveedor
        where c.deleted_at is null and p.deleted_at is null %s
        order by extensions.similarity(c.busqueda, %L) desc, c.precio_costo, c.id_catalogo
        limit %s $q$, condiciones, array_to_string(palabras, ' '), least(greatest(coalesce(limite, 20), 1), 50));
end $$;

-- Pendientes: lo único que vuelve de la nube a Retail. El uuid evita importar dos veces lo mismo.
create table public.listas_pendientes (
    id uuid primary key default gen_random_uuid(),
    nombre varchar(100) not null check (trim(nombre) <> ''),
    estado varchar(20) not null default 'Pendiente' check (estado in ('Pendiente', 'Importado', 'Rechazado', 'Descartado')),
    creado_en timestamptz not null default now(),
    procesado_en timestamptz,
    motivo_rechazo varchar(500),
    id_lista integer
);
create table public.renglones_lista_pendientes (
    id_pendiente uuid not null references public.listas_pendientes (id),
    id_articulo integer not null,
    cantidad integer not null check (cantidad > 0),
    primary key (id_pendiente, id_articulo)
);
-- El precio, la fecha y la vigencia quedan congelados al cotizar.
create table public.presupuestos_pendientes (
    id uuid primary key default gen_random_uuid(),
    titulo varchar(100),
    id_cliente integer,
    fecha_emision timestamptz not null default now(),
    fecha_vencimiento date not null,
    total numeric(18,2) not null check (total >= 0),
    estado varchar(20) not null default 'Pendiente' check (estado in ('Pendiente', 'Importado', 'Rechazado', 'Descartado')),
    procesado_en timestamptz,
    motivo_rechazo varchar(500),
    id_presupuesto integer
);
create table public.detalle_presupuestos_pendientes (
    id_pendiente uuid not null references public.presupuestos_pendientes (id),
    id_articulo integer not null,
    descripcion varchar(200) not null,
    cantidad integer not null check (cantidad > 0),
    precio_unitario numeric(18,2) not null check (precio_unitario >= 0),
    subtotal_item numeric(18,2) not null,
    primary key (id_pendiente, id_articulo)
);
create index ix_listas_pendientes_estado on public.listas_pendientes (estado) where estado = 'Pendiente';
create index ix_presupuestos_pendientes_estado on public.presupuestos_pendientes (estado) where estado = 'Pendiente';

do $$
declare t text;
begin
    foreach t in array array['listas_pendientes', 'renglones_lista_pendientes', 'presupuestos_pendientes', 'detalle_presupuestos_pendientes'] loop
        execute format('alter table public.%I enable row level security', t);
        execute format('revoke all on public.%I from anon, authenticated', t);
        execute format('create policy lectura on public.%I for select to agente, retail_sync using (true)', t);
        execute format('grant select on public.%I to agente, retail_sync', t);
    end loop;
end $$;
-- Retail solo informa el resultado de la importación; no puede cambiar lo cotizado.
create policy resultado on public.listas_pendientes for update to retail_sync using (true) with check (true);
create policy resultado on public.presupuestos_pendientes for update to retail_sync using (true) with check (true);
grant update (estado, procesado_en, motivo_rechazo, id_lista) on public.listas_pendientes to retail_sync;
grant update (estado, procesado_en, motivo_rechazo, id_presupuesto) on public.presupuestos_pendientes to retail_sync;

-- Valida [{"id_articulo": 1, "cantidad": 2}, ...] y suma los artículos repetidos. Uso interno.
create function public.renglones_validos(renglones jsonb)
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
        from jsonb_to_recordset(renglones) as r(id_articulo integer, cantidad integer)
        join public.articulos a on a.id_articulo = r.id_articulo
        group by a.id_articulo, a.descripcion, a.precio_venta;
end $$;

-- Las escrituras de los agentes pasan solo por estas funciones: no tienen INSERT ni UPDATE sobre ninguna tabla.
create function public.crear_lista(nombre text, renglones jsonb) returns uuid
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
    insert into public.renglones_lista_pendientes (id_pendiente, id_articulo, cantidad)
        select nuevo, v.id_articulo, v.cantidad from public.renglones_validos(renglones) v;
    return nuevo;
end $$;

-- El precio sale de la copia del catálogo, nunca de quien llama: el agente no puede inventarlo.
create function public.crear_presupuesto(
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
    insert into public.detalle_presupuestos_pendientes (id_pendiente, id_articulo, descripcion, cantidad, precio_unitario, subtotal_item)
        select nuevo, v.id_articulo, v.descripcion, v.cantidad, v.precio_venta, round(v.precio_venta * v.cantidad, 2)
        from public.renglones_validos(renglones) v;
    select sum(d.subtotal_item) into suma from public.detalle_presupuestos_pendientes d where d.id_pendiente = nuevo;
    update public.presupuestos_pendientes p set total = suma where p.id = nuevo;
    return jsonb_build_object('id', nuevo, 'total', suma, 'vence', vence);
end $$;

-- Retira algo que todavía no se importó (no borra: queda como Descartado).
create function public.descartar_pendiente(id uuid) returns boolean
language plpgsql security definer set search_path = ''
as $$
begin
    update public.listas_pendientes l set estado = 'Descartado', procesado_en = now()
        where l.id = descartar_pendiente.id and l.estado = 'Pendiente';
    if found then return true; end if;
    update public.presupuestos_pendientes p set estado = 'Descartado', procesado_en = now()
        where p.id = descartar_pendiente.id and p.estado = 'Pendiente';
    return found;
end $$;

-- SQL libre de solo lectura, con los permisos de quien llama y un tope de filas.
create function public.consultar(sql text, limite integer default 100) returns jsonb
language plpgsql stable set search_path = 'public'
as $$
declare
    tope integer := least(greatest(coalesce(limite, 100), 1), 500);
    filas jsonb;
begin
    if sql !~* '^\s*(select|with)\M' then
        raise exception 'Solo se admiten consultas SELECT.' using errcode = '22023';
    end if;
    execute format(E'select coalesce(jsonb_agg(t), ''[]''::jsonb) from (select * from (%s\n) q limit %s) t', sql, tope + 1) into filas;
    return case when jsonb_array_length(filas) > tope
        then jsonb_build_object('filas', filas - tope, 'truncado', true)
        else jsonb_build_object('filas', filas, 'truncado', false) end;
end $$;

revoke execute on all functions in schema public from public, anon, authenticated;
grant execute on function public.normalizar, public.palabras_de_busqueda, public.palabras_encontradas to agente, retail_sync;
grant execute on function public.buscar_articulos, public.buscar_lista, public.buscar_catalogo_proveedores, public.crear_lista,
    public.crear_presupuesto, public.descartar_pendiente, public.consultar to agente;
