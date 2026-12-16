-- NFR-SEC-09 (local/compose only; LOCAL credentials, never used outside this machine).
-- "finora" owns the schema and runs migrations; the API connects as "finora_app", which has DML only.
-- Append-only and balance rules are still enforced by triggers, whatever the role.
do $$
begin
  if not exists (select from pg_roles where rolname = 'finora_app') then
    create role finora_app login password 'finora_app';
  end if;
end $$;
grant connect on database finora to finora_app;
grant usage on schema public to finora_app;
grant select, insert, update, delete on all tables in schema public to finora_app;
grant usage, select on all sequences in schema public to finora_app;
alter default privileges for role finora in schema public grant select, insert, update, delete on tables to finora_app;
alter default privileges for role finora in schema public grant usage, select on sequences to finora_app;
