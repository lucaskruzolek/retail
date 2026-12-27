-- Roles y esquemas que un proyecto de Supabase ya trae y las migraciones dan por existentes. Solo para probarlas en un
-- PostgreSQL vacío (CI o PC local): no se ejecuta en Supabase.
create role anon nologin;
create role authenticated nologin;
create role authenticator login noinherit;
grant anon, authenticated to authenticator;
create schema auth;
create table auth.users (id uuid);
create schema extensions;
grant usage on schema extensions to public;
grant usage on schema public to anon, authenticated;
do $$ begin
    execute format('alter database %I set search_path = "$user", public, extensions', current_database());
    execute format('alter database %I set timezone = ''UTC''', current_database());
end $$;
