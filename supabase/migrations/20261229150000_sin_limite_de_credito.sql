-- Cuenta corriente sin tope. Con valor por defecto: las PC con la versión anterior siguen sincronizando.
alter table public.clientes add column sin_limite_credito boolean not null default false;
grant select (sin_limite_credito) on public.clientes to agente;
