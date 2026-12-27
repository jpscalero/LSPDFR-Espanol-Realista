-- Dispatch resource schema. Applied automatically in OnLoad (idempotent).

CREATE TABLE IF NOT EXISTS dispatch_calls (
    call_id        INTEGER PRIMARY KEY AUTOINCREMENT,
    title          TEXT NOT NULL,
    description    TEXT,
    priority       TEXT,
    location       TEXT,
    status         TEXT NOT NULL DEFAULT 'open',
    created_at_utc TEXT NOT NULL,
    closed_at_utc  TEXT,
    outcome        TEXT,
    closed_by      TEXT
);

CREATE INDEX IF NOT EXISTS ix_dispatch_calls_status ON dispatch_calls (status);

-- History of LSPDFR callouts consumed from CalloutStartedEvent / CalloutCompletedEvent.
CREATE TABLE IF NOT EXISTS callout_history (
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
    result           TEXT,
    created_at_utc   TEXT NOT NULL,
    updated_at_utc   TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_callout_history_status ON callout_history (status);
