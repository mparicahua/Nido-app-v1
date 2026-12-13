namespace Nido.Infrastructure.Persistence.Migrations;

/// <summary>
/// Esquema inicial. Convenciones (ver docs/arquitectura.md):
/// <list type="bullet">
/// <item>Tablas y columnas en snake_case, igual que en Postgres.</item>
/// <item><c>id</c> es un UUID v7 en texto.</item>
/// <item>Fechas en milisegundos Unix UTC (INTEGER): ordenables, compactas y sin ambigüedad de zona.</item>
/// <item><c>deleted_at</c> no nulo = borrado lógico.</item>
/// <item><c>is_dirty</c> = 1 marca filas cambiadas localmente pendientes de subir (solo existe en el dispositivo).</item>
/// </list>
/// </summary>
internal static class V1InitialSchema
{
    public static readonly string[] Statements =
    [
        """
        CREATE TABLE task_lists (
            id          TEXT    NOT NULL PRIMARY KEY,
            name        TEXT    NOT NULL,
            icon        TEXT    NOT NULL,
            color_hex   TEXT    NOT NULL,
            sort_order  INTEGER NOT NULL DEFAULT 0,
            created_at  INTEGER NOT NULL,
            updated_at  INTEGER NOT NULL,
            deleted_at  INTEGER NULL,
            is_dirty    INTEGER NOT NULL DEFAULT 1
        );
        """,
        """
        CREATE TABLE tasks (
            id                TEXT    NOT NULL PRIMARY KEY,
            list_id           TEXT    NULL,
            title             TEXT    NOT NULL,
            normalized_title  TEXT    NOT NULL,
            notes             TEXT    NULL,
            due_at            INTEGER NULL,
            status            INTEGER NOT NULL DEFAULT 0,
            completed_at      INTEGER NULL,
            source            INTEGER NOT NULL DEFAULT 0,
            created_at        INTEGER NOT NULL,
            updated_at        INTEGER NOT NULL,
            deleted_at        INTEGER NULL,
            is_dirty          INTEGER NOT NULL DEFAULT 1
        );
        """,
        "CREATE INDEX ix_tasks_list_id ON tasks (list_id) WHERE deleted_at IS NULL;",
        "CREATE INDEX ix_tasks_status_due_at ON tasks (status, due_at) WHERE deleted_at IS NULL;",
        "CREATE INDEX ix_tasks_updated_at ON tasks (updated_at);",
        """
        CREATE TABLE completion_events (
            id                TEXT    NOT NULL PRIMARY KEY,
            task_id           TEXT    NOT NULL,
            list_id           TEXT    NULL,
            kind              INTEGER NOT NULL,
            title_snapshot    TEXT    NOT NULL,
            normalized_title  TEXT    NOT NULL,
            occurred_at       INTEGER NOT NULL,
            source            INTEGER NOT NULL DEFAULT 0,
            created_at        INTEGER NOT NULL,
            updated_at        INTEGER NOT NULL,
            deleted_at        INTEGER NULL,
            is_dirty          INTEGER NOT NULL DEFAULT 1
        );
        """,
        "CREATE INDEX ix_completion_events_task_id ON completion_events (task_id, occurred_at);",
        "CREATE INDEX ix_completion_events_occurred_at ON completion_events (occurred_at);",
        "CREATE INDEX ix_completion_events_updated_at ON completion_events (updated_at);",
        """
        CREATE TABLE memory_notes (
            id                  TEXT    NOT NULL PRIMARY KEY,
            content             TEXT    NOT NULL,
            normalized_content  TEXT    NOT NULL,
            source              INTEGER NOT NULL DEFAULT 0,
            created_at          INTEGER NOT NULL,
            updated_at          INTEGER NOT NULL,
            deleted_at          INTEGER NULL,
            is_dirty            INTEGER NOT NULL DEFAULT 1
        );
        """,
        "CREATE INDEX ix_memory_notes_created_at ON memory_notes (created_at);",
        "CREATE INDEX ix_task_lists_updated_at ON task_lists (updated_at);",
        "CREATE INDEX ix_memory_notes_updated_at ON memory_notes (updated_at);",
        // Outbox de sincronización: filas modificadas localmente que aún no se han subido.
        "CREATE INDEX ix_task_lists_dirty ON task_lists (is_dirty) WHERE is_dirty = 1;",
        "CREATE INDEX ix_tasks_dirty ON tasks (is_dirty) WHERE is_dirty = 1;",
        "CREATE INDEX ix_completion_events_dirty ON completion_events (is_dirty) WHERE is_dirty = 1;",
        "CREATE INDEX ix_memory_notes_dirty ON memory_notes (is_dirty) WHERE is_dirty = 1;",
        """
        CREATE TABLE sync_state (
            table_name      TEXT    NOT NULL PRIMARY KEY,
            last_pulled_at  INTEGER NULL,
            last_pushed_at  INTEGER NULL
        );
        """,
    ];
}
