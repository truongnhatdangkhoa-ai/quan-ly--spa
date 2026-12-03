using Spa.Core.Data;
namespace Spa.Core.Services;

public sealed class AuditService(SpaDb db)
{
    public void Log(long? staffId, string action, string detail = "") => db.Exec("INSERT INTO audit_log(at,staff_id,action,detail) VALUES($1,$2,$3,$4)", db.Now().ToString("s"), staffId, action, detail);
    public List<(DateTime At, string Staff, string Action, string Detail)> Recent(int n = 100) =>
        db.Query("SELECT a.at,COALESCE(s.name,''),a.action,a.detail FROM audit_log a LEFT JOIN staff s ON s.id=a.staff_id ORDER BY a.id DESC LIMIT $1", r => (DateTime.Parse(r.GetString(0)), r.GetString(1), r.GetString(2), r.GetString(3)), n);
}

public sealed class KvService(SpaDb db)
{
    public string? Get(string k) => db.Scalar<string?>("SELECT value FROM kv WHERE key=$1", k);
    public void Set(string k, string v) => db.Exec("INSERT INTO kv VALUES($1,$2) ON CONFLICT(key) DO UPDATE SET value=excluded.value", k, v);
}

public sealed class PushStore(SpaDb db)
{
    public void Save(long staffId, string endpoint, string p256dh, string auth)
    {
        if (!endpoint.StartsWith("https://")) throw new ArgumentException("Endpoint không hợp lệ");
        db.Exec("INSERT INTO push_subs VALUES($1,$2,$3,$4,$5) ON CONFLICT(endpoint) DO UPDATE SET staff_id=excluded.staff_id,p256dh=excluded.p256dh,auth=excluded.auth", endpoint, staffId, p256dh, auth, db.Now().ToString("s"));
    }
    public void Remove(string endpoint) => db.Exec("DELETE FROM push_subs WHERE endpoint=$1", endpoint);
    public List<(string Endpoint, string P256dh, string Auth)> For(long staffId) => db.Query("SELECT endpoint,p256dh,auth FROM push_subs WHERE staff_id=$1", r => (r.GetString(0), r.GetString(1), r.GetString(2)), staffId);
    public List<(string Endpoint, string P256dh, string Auth)> ForRoles(params string[] roles) =>
        db.Query($"SELECT p.endpoint,p.p256dh,p.auth FROM push_subs p JOIN staff s ON s.id=p.staff_id WHERE s.active=1 AND s.role IN ({string.Join(",", roles.Select((_, i) => "$" + (i + 1)))})", r => (r.GetString(0), r.GetString(1), r.GetString(2)), roles.Cast<object?>().ToArray());
}

public record Summary(long Revenue, int Orders, long AvgOrder, long ProductCost, long Commission, long Profit, int Appointments, int Done, int NoShow, int Cancelled, int NewCustomers, int ReturningCustomers);
public record NamedAmount(string Name, long Amount, double Count);

public sealed class ReportService(SpaDb db)
{
    const string F = "yyyy-MM-dd";
    static (string a, string b) R(DateTime from, DateTime to) => (from.Date.ToString(F), to.Date.AddDays(1).ToString(F)); // [a,b)
    const string Paid = "o.status='Paid' AND substr(o.paid_at,1,10)>=$1 AND substr(o.paid_at,1,10)<$2";

    public Summary Summarize(DateTime from, DateTime to)
    {
        var (a, b) = R(from, to);
        var rev = db.Scalar<long>($"SELECT COALESCE(SUM(total),0) FROM orders o WHERE {Paid}", a, b); var n = (int)db.Scalar<long>($"SELECT COUNT(*) FROM orders o WHERE {Paid}", a, b);
        var cogs = (long)Math.Floor(db.Scalar<double>($"SELECT COALESCE(SUM(l.qty*p.cost),0) FROM order_lines l JOIN orders o ON o.id=l.order_id JOIN products p ON p.id=l.ref_id WHERE l.kind='Product' AND {Paid}", a, b));
        var com = db.Scalar<long>($"SELECT COALESCE(SUM(c.amount),0) FROM commissions c JOIN orders o ON o.id=c.order_id WHERE {Paid}", a, b);
        int St(string s) => (int)db.Scalar<long>("SELECT COUNT(*) FROM appointments WHERE substr(start_at,1,10)>=$1 AND substr(start_at,1,10)<$2 AND status=$3", a, b, s);
        var total = (int)db.Scalar<long>("SELECT COUNT(*) FROM appointments WHERE substr(start_at,1,10)>=$1 AND substr(start_at,1,10)<$2", a, b);
        var newC = (int)db.Scalar<long>("SELECT COUNT(*) FROM customers WHERE substr(created_at,1,10)>=$1 AND substr(created_at,1,10)<$2", a, b);
        var ret = (int)db.Scalar<long>($"SELECT COUNT(DISTINCT o.customer_id) FROM orders o WHERE o.customer_id IS NOT NULL AND {Paid} AND (SELECT COUNT(*) FROM orders x WHERE x.customer_id=o.customer_id AND x.status='Paid' AND x.paid_at<o.paid_at)>0", a, b);
        return new Summary(rev, n, n == 0 ? 0 : rev / n, cogs, com, rev - cogs - com, total, St("HoanTat"), St("KhongDen"), St("Huy"), newC, ret);
    }
    public List<NamedAmount> Daily(DateTime from, DateTime to)
    {
        var (a, b) = R(from, to);
        var m = db.Query($"SELECT substr(o.paid_at,1,10),SUM(o.total),COUNT(*) FROM orders o WHERE {Paid} GROUP BY 1", r => (r.GetString(0), r.GetInt64(1), r.GetInt32(2)), a, b).ToDictionary(x => x.Item1);
        var l = new List<NamedAmount>(); for (var d = from.Date; d <= to.Date; d = d.AddDays(1)) { var k = d.ToString(F); l.Add(m.TryGetValue(k, out var v) ? new(k, v.Item2, v.Item3) : new(k, 0, 0)); }
        return l;
    }
    public List<NamedAmount> ByService(DateTime from, DateTime to) { var (a, b) = R(from, to); return db.Query($"SELECT l.name,SUM(l.amount),SUM(l.qty) FROM order_lines l JOIN orders o ON o.id=l.order_id WHERE l.kind='Service' AND {Paid} GROUP BY l.name ORDER BY 2 DESC", r => new NamedAmount(r.GetString(0), r.GetInt64(1), r.GetDouble(2)), a, b); }
    public List<NamedAmount> ByProduct(DateTime from, DateTime to) { var (a, b) = R(from, to); return db.Query($"SELECT l.name,SUM(l.amount),SUM(l.qty) FROM order_lines l JOIN orders o ON o.id=l.order_id WHERE l.kind='Product' AND {Paid} GROUP BY l.name ORDER BY 2 DESC", r => new NamedAmount(r.GetString(0), r.GetInt64(1), r.GetDouble(2)), a, b); }
    /// <summary>Doanh thu theo nhân viên: phần dịch vụ làm (chia theo tỷ lệ) + sản phẩm bán.</summary>
    public List<NamedAmount> ByStaff(DateTime from, DateTime to)
    {
        var (a, b) = R(from, to);
        return db.Query($"""
            SELECT s.name, CAST(COALESCE(SUM(v.amt),0) AS INTEGER), COUNT(*) FROM (
              SELECT w.staff_id AS sid, COALESCE(l.comm_base,l.amount)*w.share_pct/100.0 AS amt FROM order_line_workers w JOIN order_lines l ON l.id=w.line_id JOIN orders o ON o.id=l.order_id WHERE {Paid}
              UNION ALL SELECT l.seller_staff_id, l.amount FROM order_lines l JOIN orders o ON o.id=l.order_id WHERE l.seller_staff_id IS NOT NULL AND {Paid}) v
            JOIN staff s ON s.id=v.sid GROUP BY s.id ORDER BY 2 DESC
            """, r => new NamedAmount(r.GetString(0), r.GetInt64(1), r.GetDouble(2)), a, b);
    }
    public List<NamedAmount> TopCustomers(DateTime from, DateTime to, int n = 10) { var (a, b) = R(from, to); return db.Query($"SELECT c.name,SUM(o.total),COUNT(*) FROM orders o JOIN customers c ON c.id=o.customer_id WHERE {Paid} GROUP BY c.id ORDER BY 2 DESC LIMIT {n}", r => new NamedAmount(r.GetString(0), r.GetInt64(1), r.GetDouble(2)), a, b); }
}
