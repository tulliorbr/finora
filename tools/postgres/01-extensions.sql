-- Runs once, on an empty data volume (docker-entrypoint-initdb.d). NFR-OBS-08.
create extension if not exists pg_stat_statements;
