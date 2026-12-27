-- PatrolStats resource schema. Applied automatically in OnLoad (idempotent).

CREATE TABLE IF NOT EXISTS patrol_calls (
    call_id        INTEGER PRIMARY KEY,
    title          TEXT,
    priority       TEXT,
    location       TEXT,
    created_at_utc TEXT,
    closed_at_utc  TEXT,
    outcome        TEXT,
    closed_by      TEXT
);

CREATE TABLE IF NOT EXISTS patrol_wanted_log (
    id             INTEGER PRIMARY KEY AUTOINCREMENT,
    previous_level INTEGER NOT NULL,
    current_level  INTEGER NOT NULL,
    changed_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS patrol_callouts (
    id               INTEGER PRIMARY KEY AUTOINCREMENT,
    callout_name     TEXT NOT NULL,
    callout_type     TEXT,
    agency           TEXT,
    zone             TEXT,
    location         TEXT,
    status           TEXT NOT NULL DEFAULT 'active',
    started_at_utc   TEXT NOT NULL,
    completed_at_utc TEXT,
    duration_ms      INTEGER,
    result           TEXT
);

CREATE INDEX IF NOT EXISTS ix_patrol_callouts_status ON patrol_callouts (status);

CREATE TABLE IF NOT EXISTS patrol_dispatch_records (
    record_id      INTEGER PRIMARY KEY,
    record_type    TEXT,
    status         TEXT,
    title          TEXT,
    agency         TEXT,
    zone           TEXT,
    result         TEXT,
    duration_ms    INTEGER,
    updated_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS patrol_notifications (
    id             INTEGER PRIMARY KEY AUTOINCREMENT,
    level          TEXT NOT NULL,
    title          TEXT,
    message        TEXT,
    created_at_utc TEXT NOT NULL
);
