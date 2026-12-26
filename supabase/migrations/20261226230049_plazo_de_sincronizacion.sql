-- La primera subida manda lotes grandes al catálogo, que tiene índices de búsqueda: necesita más que los 8 s de la API.
alter role retail_sync set statement_timeout = '110s';
notify pgrst, 'reload config';
