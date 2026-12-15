using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ApisField.Api.Data;

/// <summary>Prepara o ficheiro SQLite no arranque da API.</summary>
public static class DatabaseFile
{
    /// <summary>Cria a pasta, o ficheiro e o esquema, se ainda não existirem.</summary>
    /// <remarks>
    /// O SQLite cria o ficheiro, mas não a pasta: no primeiro arranque no Azure, <c>/home/data</c> não existe.
    /// <para>
    /// O EF Core cria a base de dados no modo WAL, que precisa de memória partilhada e não funciona em
    /// discos de rede, como a pasta <c>/home</c> do App Service. Por isso volta-se ao modo normal (DELETE).
    /// Ver https://www.sqlite.org/wal.html
    /// </para>
    /// </remarks>
    public static void Prepare(AppDbContext db)
    {
        var file = new SqliteConnectionStringBuilder(db.Database.GetConnectionString()).DataSource;
        if (Path.GetDirectoryName(file) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);

        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE");
    }
}
