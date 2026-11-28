using System.Text.Json;
using Microsoft.Data.Sqlite;
using MicaKoma.Models;

namespace MicaKoma.Services;

internal sealed class LibraryStore
{
    public static readonly string Home = Environment.GetEnvironmentVariable("MICAKOMA_DATA_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicaKoma");
    private readonly string connectionString;

    public LibraryStore()
    {
        Directory.CreateDirectory(Home);
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(Home, "library.db") }.ToString();
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS roots(path TEXT PRIMARY KEY COLLATE NOCASE);
            CREATE TABLE IF NOT EXISTS books(root TEXT COLLATE NOCASE, id TEXT COLLATE NOCASE, title TEXT,
                sources TEXT, thumbnail TEXT, PRIMARY KEY(root,id));
            CREATE TABLE IF NOT EXISTS progress(id TEXT PRIMARY KEY COLLATE NOCASE, page INTEGER, total INTEGER);
            CREATE TABLE IF NOT EXISTS reader_settings(name TEXT PRIMARY KEY, value INTEGER NOT NULL);
            """;
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    public int LoadWheelSteps()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT value FROM reader_settings WHERE name='wheel_steps'";
        return cmd.ExecuteScalar() is long steps ? (int)Math.Clamp(steps, 0, 12) : 0;
    }

    public void SaveWheelSteps(int value)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO reader_settings(name,value) VALUES('wheel_steps',$v)";
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    public List<string> Roots()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT path FROM roots ORDER BY rowid";
        using var rows = cmd.ExecuteReader();
        var result = new List<string>();
        while (rows.Read()) result.Add(rows.GetString(0));
        return result;
    }

    public void Replace(string root, List<Book> books)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT OR IGNORE INTO roots VALUES($r); DELETE FROM books WHERE root=$r";
        cmd.Parameters.AddWithValue("$r", root);
        cmd.ExecuteNonQuery();
        cmd.CommandText = "INSERT INTO books VALUES($r,$id,$t,$s,$c)";
        foreach (var name in new[] { "$id", "$t", "$s", "$c" }) cmd.Parameters.Add(name, SqliteType.Text);
        foreach (var book in books)
        {
            cmd.Parameters["$id"].Value = book.Key;
            cmd.Parameters["$t"].Value = book.Title;
            cmd.Parameters["$s"].Value = JsonSerializer.Serialize(book.Sources);
            cmd.Parameters["$c"].Value = (object?)book.Thumbnail ?? DBNull.Value;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public List<Book> Books()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT root,b.id,title,sources,thumbnail,coalesce(page,0),coalesce(total,0)
            FROM books b LEFT JOIN progress p ON b.id=p.id
            """;
        using var rows = cmd.ExecuteReader();
        var result = new List<Book>();
        while (rows.Read())
        {
            var sources = JsonSerializer.Deserialize<string[]>(rows.GetString(3))!;
            result.Add(new Book { Root = rows.GetString(0), Key = rows.GetString(1), Title = rows.GetString(2),
                Sources = sources, Thumbnail = rows.IsDBNull(4) ? null : rows.GetString(4), Progress = rows.GetInt32(5),
                Total = rows.GetInt32(6) is > 0 and var saved ? saved : sources.Any(ComicPage.IsPdf) ? 0 : sources.Length });
        }
        result.Sort((a,b) => NaturalOrder.Instance.Compare(a.Title,b.Title));
        return result;
    }

    public void Save(string key, int page, int total)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO progress VALUES($id,$p,$t)";
        cmd.Parameters.AddWithValue("$id", key);
        cmd.Parameters.AddWithValue("$p", page);
        cmd.Parameters.AddWithValue("$t", total);
        cmd.ExecuteNonQuery();
    }

    public void RestoreProgress(IEnumerable<Book> parts)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT page,total FROM progress WHERE id=$id";
        var id = cmd.Parameters.Add("$id", SqliteType.Text);
        foreach (var part in parts)
        {
            id.Value = part.ProgressKey;
            using var row = cmd.ExecuteReader();
            if (row.Read()) { part.Progress = row.GetInt32(0); part.Total = row.GetInt32(1); }
        }
    }
}
