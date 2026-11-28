using Microsoft.Data.Sqlite;
using PDFtoImage;

namespace MicaKoma.Services;

internal sealed class PdfPageCounts : IDisposable
{
    private SqliteConnection? db;
    public int Get(string path)
    {
        if (db == null)
        {
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(LibraryStore.Home, "library.db") }.ToString());
            db.Open();
            using var setup = db.CreateCommand();
            setup.CommandText = "CREATE TABLE IF NOT EXISTS pdf_counts(path TEXT PRIMARY KEY COLLATE NOCASE, length INTEGER, modified INTEGER, pages INTEGER)";
            setup.ExecuteNonQuery();
        }
        var info = new FileInfo(path);
        using var cmd = db.CreateCommand();
        cmd.Parameters.AddWithValue("$p", path);
        cmd.Parameters.AddWithValue("$l", info.Length);
        cmd.Parameters.AddWithValue("$m", info.LastWriteTimeUtc.Ticks);
        cmd.CommandText = "SELECT pages FROM pdf_counts WHERE path=$p AND length=$l AND modified=$m";
        if (cmd.ExecuteScalar() is long count) return checked((int)count);
        using var input = File.OpenRead(path);
        int pages = Conversion.GetPageCount(input);
        cmd.Parameters.AddWithValue("$n", pages);
        cmd.CommandText = "INSERT OR REPLACE INTO pdf_counts VALUES($p,$l,$m,$n)";
        cmd.ExecuteNonQuery();
        return pages;
    }
    public void Dispose() => db?.Dispose();
}
