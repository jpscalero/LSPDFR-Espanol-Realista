-- EcoCore framework schema (SQLite)
-- Applied automatically by EcoKernel.Start() on the ecocore.db database.
-- Every statement must be idempotent (CREATE TABLE IF NOT EXISTS).

CREATE TABLE IF NOT EXISTS eco_resources (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    resource_name   TEXT    NOT NULL,
    version         TEXT    NOT NULL,
    assembly_path   TEXT,
    loaded_at_utc   TEXT    NOT NULL,
    unloaded_at_utc TEXT
);

CREATE INDEX IF NOT EXISTS ix_eco_resources_name ON eco_resources (resource_name);

-- Small key/value store available to the host and to resources.
CREATE TABLE IF NOT EXISTS eco_kv (
    key            TEXT PRIMARY KEY,
    value          TEXT,
    updated_at_utc TEXT NOT NULL
);
