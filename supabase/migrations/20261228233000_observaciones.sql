-- Observaciones internas de presupuestos y listas. Opcionales: las PC con la versión anterior siguen sincronizando.
alter table public.presupuestos add column observaciones varchar(500);
alter table public.listas_articulos add column observaciones varchar(500);
