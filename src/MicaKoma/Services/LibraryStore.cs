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
            CREATE TABLE IF NOT EXISTS volume_choices(parent TEXT PRIMARY KEY COLLATE NOCASE, child TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS update_settings(id INTEGER PRIMARY KEY CHECK(id=1),
                enabled INTEGER NOT NULL DEFAULT 0, checked_day INTEGER, latest TEXT);
            INSERT OR IGNORE INTO update_settings(id) VALUES(1);
            CREATE TABLE IF NOT EXISTS reader_settings(name TEXT PRIMARY KEY, value INTEGER NOT NULL);
            """;
        cmd.ExecuteNonQuery();
        using var migration = db.BeginTransaction();
        cmd.Transaction = migration;
        cmd.CommandText = "SELECT count(*) FROM pragma_table_info('books') WHERE name='layout'";
        if ((long)cmd.ExecuteScalar()! == 0)
        {
            cmd.CommandText = "ALTER TABLE books ADD COLUMN layout INTEGER";
            cmd.ExecuteNonQuery();
        }
        migration.Commit();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    public (bool Enabled, string? Latest) LoadUpdateSettings()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT enabled,latest FROM update_settings WHERE id=1";
        using var row = cmd.ExecuteReader();
        row.Read();
        return (row.GetBoolean(0), row.IsDBNull(1) ? null : row.GetString(1));
    }

    public void SetAutomaticUpdates(bool enabled) =>
        WriteUpdateSetting("UPDATE update_settings SET enabled=$v WHERE id=1", enabled);

    public void CacheRelease(string version) =>
        WriteUpdateSetting("UPDATE update_settings SET latest=$v WHERE id=1", version);

    public bool ClaimStartupCheck(int day) =>
        WriteUpdateSetting("UPDATE update_settings SET checked_day=$v WHERE id=1 AND enabled=1 AND checked_day IS NOT $v", day) == 1;

    private int WriteUpdateSetting(string sql, object value)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$v", value);
        return cmd.ExecuteNonQuery();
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

    public void RemoveRoot(string root)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM books WHERE root=$root; DELETE FROM roots WHERE path=$root";
        cmd.Parameters.AddWithValue("$root", root);
        cmd.ExecuteNonQuery();
        tx.Commit();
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
        cmd.CommandText = "INSERT INTO books(root,id,title,sources,thumbnail,layout) VALUES($r,$id,$t,$s,$c,$layout)";
        foreach (var name in new[] { "$id", "$t", "$s", "$c" }) cmd.Parameters.Add(name, SqliteType.Text);
        cmd.Parameters.Add("$layout", SqliteType.Integer);
        foreach (var book in books)
        {
            cmd.Parameters["$layout"].Value = (int)book.Layout;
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
            SELECT root,b.id,title,sources,thumbnail,coalesce(page,0),coalesce(total,0),layout
            FROM books b LEFT JOIN volume_choices v ON v.parent=b.id AND (layout IS NULL OR layout=$mixed)
            LEFT JOIN progress p ON p.id=CASE WHEN layout=$mixed THEN v.child ELSE coalesce(v.child,b.id) END
            """;
        cmd.Parameters.AddWithValue("$mixed", (int)Book.PartLayout.Mixed);
        using var rows = cmd.ExecuteReader();
        var result = new List<Book>();
        while (rows.Read())
        {
            var sources = JsonSerializer.Deserialize<string[]>(rows.GetString(3))!;
            result.Add(new Book { Root = rows.GetString(0), Key = rows.GetString(1), Title = rows.GetString(2),
                StoredLayout = rows.IsDBNull(7) ? null : (Book.PartLayout)rows.GetInt32(7), Sources = sources, Thumbnail = rows.IsDBNull(4) ? null : rows.GetString(4), Progress = rows.GetInt32(5),
                Total = rows.GetInt32(6) is > 0 and var saved ? saved : sources.Any(ComicPage.IsPdf) ? 0 : sources.Length });
        }
        result.Sort((a,b) => NaturalOrder.Instance.Compare(a.Title,b.Title));
        return result;
    }

    public string? LastVolume(string parent)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT child FROM volume_choices WHERE parent=$parent";
        cmd.Parameters.AddWithValue("$parent", parent);
        return cmd.ExecuteScalar() as string;
    }

    public void RememberVolume(string parent, string child)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO volume_choices VALUES($parent,$child)";
        cmd.Parameters.AddWithValue("$parent", parent);
        cmd.Parameters.AddWithValue("$child", child);
        cmd.ExecuteNonQuery();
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
