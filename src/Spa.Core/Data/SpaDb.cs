using Microsoft.Data.Sqlite;

namespace Spa.Core.Data;

/// <summary>Kết nối SQLite + tự nâng cấp cấu trúc. Một SpaDb giữ MỘT kết nối (đủ cho app PC / server nhỏ).</summary>
public sealed class SpaDb : IDisposable
{
    public SqliteConnection Conn { get; }
    public Func<DateTime> Now { get; set; } = () => DateTime.Now;

    public SpaDb(string path)
    {
        Conn = new SqliteConnection($"Data Source={path}");
        Conn.Open();
        Exec("PRAGMA foreign_keys=ON");
        if (path != ":memory:") Exec("PRAGMA journal_mode=WAL");
        Migrate();
    }

    public static SpaDb InMemory() => new(":memory:");

    void Migrate()
    {
        var v = (int)Scalar<long>("PRAGMA user_version");
        for (var i = v; i < Schema.Steps.Length; i++)
        {
            using var tx = Conn.BeginTransaction();
            using (var c = Conn.CreateCommand()) { c.Transaction = tx; c.CommandText = Schema.Steps[i]; c.ExecuteNonQuery(); }
            using (var c = Conn.CreateCommand()) { c.Transaction = tx; c.CommandText = $"PRAGMA user_version={i + 1}"; c.ExecuteNonQuery(); }
            tx.Commit();
        }
    }

    SqliteCommand Cmd(string sql, object?[] p)
    {
        var c = Conn.CreateCommand(); c.CommandText = sql;
        for (var i = 0; i < p.Length; i++) c.Parameters.AddWithValue("$" + (i + 1), p[i] ?? DBNull.Value);
        return c;
    }

    /// <summary>Tham số dạng $1, $2… theo thứ tự.</summary>
    public int Exec(string sql, params object?[] p) { using var c = Cmd(sql, p); return c.ExecuteNonQuery(); }
    public long Insert(string sql, params object?[] p) { Exec(sql, p); return Scalar<long>("SELECT last_insert_rowid()"); }
    public T Scalar<T>(string sql, params object?[] p)
    {
        using var c = Cmd(sql, p); var o = c.ExecuteScalar();
        return o is null or DBNull ? default! : (T)Convert.ChangeType(o, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }
    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object?[] p)
    {
        using var c = Cmd(sql, p); using var r = c.ExecuteReader(); var l = new List<T>();
        while (r.Read()) l.Add(map(r)); return l;
    }
    int _depth;
    /// <summary>Giao dịch; gọi lồng nhau thì chỉ giao dịch ngoài cùng commit / rollback.</summary>
    public T InTx<T>(Func<T> f)
    {
        if (_depth > 0) return f();
        using var tx = Conn.BeginTransaction(); _depth++;
        try { var r = f(); tx.Commit(); return r; } catch { tx.Rollback(); throw; } finally { _depth--; }
    }
    public void Dispose() => Conn.Dispose();
}
