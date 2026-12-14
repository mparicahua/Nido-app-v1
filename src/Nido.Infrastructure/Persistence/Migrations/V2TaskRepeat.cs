namespace Nido.Infrastructure.Persistence.Migrations;

/// <summary>Tareas que se repiten: <c>repeat</c> guarda cada cuánto (0 = no se repite).</summary>
internal static class V2TaskRepeat
{
    public static readonly string[] Statements =
    [
        "ALTER TABLE tasks ADD COLUMN repeat INTEGER NOT NULL DEFAULT 0;",
    ];
}
