using SQLite;

namespace Nido.Infrastructure.Persistence.Migrations;

/// <summary>
/// Migraciones versionadas con <c>PRAGMA user_version</c>. Cada paso es SQL explícito para que el
/// esquema local sea legible y se pueda reflejar 1:1 en Postgres (Supabase).
/// Las migraciones solo se agregan al final; nunca se editan las ya publicadas.
/// </summary>
internal static class SchemaMigrator
{
    private static readonly IReadOnlyList<string[]> Migrations =
    [
        V1InitialSchema.Statements,
        V2TaskRepeat.Statements,
    ];

    public static int LatestVersion => Migrations.Count;

    public static async Task MigrateAsync(SQLiteAsyncConnection connection)
    {
        var current = await connection.ExecuteScalarAsync<int>("PRAGMA user_version;");

        for (var version = current; version < Migrations.Count; version++)
        {
            var statements = Migrations[version];
            var target = version + 1;
            await connection.RunInTransactionAsync(db =>
            {
                foreach (var sql in statements)
                {
                    db.Execute(sql);
                }

                db.Execute($"PRAGMA user_version = {target};");
            });
        }
    }
}
