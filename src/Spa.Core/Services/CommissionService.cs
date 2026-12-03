using System.Text.Json;
using Spa.Core.Data;
namespace Spa.Core.Services;

public record CommissionRule(long Id, string Name, string Scope, long? ScopeId, string LineKind, string Role, string Kind, string Params, bool Active);
public record CommissionRow(long StaffId, string StaffName, long Worker, long Seller, long Bonus, long Tip, long Total);

/// <summary>Hoa hồng nhiều kiểu. Kiểu chính (chọn 1 theo ưu tiên Staff &gt; Item &gt; Default): Percent, Fixed, ProfitPercent, Tiered. Kiểu cộng thêm: TourBonus.</summary>
public sealed class CommissionService(SpaDb db)
{
    public static readonly string[] Kinds = { "Percent", "Fixed", "ProfitPercent", "Tiered", "TourBonus" };
    static CommissionRule Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetInt64(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7), r.GetInt32(8) == 1);
    const string Sel = "SELECT id,name,scope,scope_id,line_kind,role,kind,params,active FROM commission_rules";

    /// <param name="paramsJson">Percent {"pct":10} · Fixed {"amount":50000} (mỗi đơn vị) · ProfitPercent {"pct":20} · Tiered {"tiers":[{"from":0,"pct":8},{"from":10000000,"pct":10}]} (theo doanh số tháng) · TourBonus {"tours":30,"bonus":500000}</param>
    public long AddRule(string kind, string paramsJson, string lineKind = "Service", string role = "Worker", string scope = "Default", long? scopeId = null, string name = "")
    {
        if (!Kinds.Contains(kind)) throw new ArgumentException("Kiểu hoa hồng không hợp lệ");
        if (scope is not ("Default" or "Item" or "Staff")) throw new ArgumentException("Phạm vi không hợp lệ");
        if (scope != "Default" && scopeId is null) throw new ArgumentException("Thiếu đối tượng áp dụng");
        if (lineKind is not ("Service" or "Product" or "Package") || role is not ("Worker" or "Seller")) throw new ArgumentException("Loại dòng / vai trò không hợp lệ");
        try { using (JsonDocument.Parse(paramsJson)) { } } catch (JsonException) { throw new ArgumentException("Tham số hoa hồng không phải JSON hợp lệ"); }
        return db.Insert("INSERT INTO commission_rules(name,scope,scope_id,line_kind,role,kind,params) VALUES($1,$2,$3,$4,$5,$6,$7)", name, scope, scopeId, lineKind, role, kind, paramsJson);
    }
    public List<CommissionRule> Rules() => db.Query(Sel + " ORDER BY id", Map);
    public void SetActive(long id, bool a) => db.Exec("UPDATE commission_rules SET active=$2 WHERE id=$1", id, a ? 1 : 0);

    CommissionRule? Pick(long staffId, string lineKind, long itemId, string role)
    {
        var c = db.Query(Sel + " WHERE active=1 AND line_kind=$1 AND role=$2 AND kind<>'TourBonus' AND ((scope='Staff' AND scope_id=$3) OR (scope='Item' AND scope_id=$4) OR scope='Default')", Map, lineKind, role, staffId, itemId);
        return c.OrderBy(r => r.Scope == "Staff" ? 0 : r.Scope == "Item" ? 1 : 2).ThenByDescending(r => r.Id).FirstOrDefault();
    }

    long MonthSales(long staffId, string period, string role) => (long)Math.Floor(role == "Worker"
        ? db.Scalar<double>("SELECT COALESCE(SUM(COALESCE(l.comm_base,l.amount)*w.share_pct/100.0),0) FROM order_line_workers w JOIN order_lines l ON l.id=w.line_id JOIN orders o ON o.id=l.order_id WHERE w.staff_id=$1 AND o.status='Paid' AND substr(o.paid_at,1,7)=$2", staffId, period)
        : db.Scalar<double>("SELECT COALESCE(SUM(l.amount),0) FROM order_lines l JOIN orders o ON o.id=l.order_id WHERE l.seller_staff_id=$1 AND o.status='Paid' AND substr(o.paid_at,1,7)=$2", staffId, period));

    double UnitCost(string kind, long refId) => kind == "Package" ? 0 : kind == "Product"
        ? db.Scalar<double>("SELECT cost FROM products WHERE id=$1", refId)
        : db.Scalar<double>("SELECT COALESCE(SUM(sp.qty*p.cost),0) FROM service_products sp JOIN products p ON p.id=sp.product_id WHERE sp.service_id=$1", refId);

    long Compute(CommissionRule r, long baseAmount, double qty, double unitCost, long staffId, string period, string role)
    {
        using var doc = JsonDocument.Parse(r.Params); var p = doc.RootElement;
        switch (r.Kind)
        {
            case "Percent": return (long)Math.Floor(baseAmount * p.GetProperty("pct").GetDouble() / 100);
            case "Fixed": return (long)Math.Floor(p.GetProperty("amount").GetDouble() * qty);
            case "ProfitPercent": return (long)Math.Floor(Math.Max(0, baseAmount - unitCost * qty) * p.GetProperty("pct").GetDouble() / 100);
            case "Tiered":
                var sales = MonthSales(staffId, period, role); var pct = 0.0;
                foreach (var t in p.GetProperty("tiers").EnumerateArray().OrderBy(t => t.GetProperty("from").GetDouble()))
                    if (sales >= t.GetProperty("from").GetDouble()) pct = t.GetProperty("pct").GetDouble();
                return (long)Math.Floor(baseAmount * pct / 100);
        }
        return 0;
    }

    /// <summary>Tính và ghi hoa hồng cho đơn ĐÃ thanh toán (gọi sau khi đặt trạng thái Paid). Chạy lại sẽ thay kết quả cũ.</summary>
    public long ForOrder(long orderId)
    {
        var paidAt = db.Scalar<string?>("SELECT paid_at FROM orders WHERE id=$1 AND status='Paid'", orderId) ?? throw new InvalidOperationException("Đơn chưa thanh toán");
        var period = paidAt[..7];
        return db.InTx(() =>
        {
            db.Exec("DELETE FROM commissions WHERE order_id=$1", orderId);
            long total = 0;
            var lines = db.Query("SELECT id,kind,ref_id,qty,COALESCE(comm_base,amount),seller_staff_id FROM order_lines WHERE order_id=$1", r => (Id: r.GetInt64(0), Kind: r.GetString(1), Ref: r.GetInt64(2), Qty: r.GetDouble(3), Amt: r.GetInt64(4), Seller: r.IsDBNull(5) ? (long?)null : r.GetInt64(5)), orderId);
            var workersInOrder = new HashSet<long>();
            foreach (var l in lines)
            {
                var cost = UnitCost(l.Kind, l.Ref);
                var people = new List<(long staff, double share, string role)>();
                foreach (var w in db.Query("SELECT staff_id,share_pct FROM order_line_workers WHERE line_id=$1", r => (r.GetInt64(0), r.GetDouble(1)), l.Id)) { people.Add((w.Item1, w.Item2, "Worker")); workersInOrder.Add(w.Item1); }
                if (l.Seller is { } s) people.Add((s, 100, "Seller"));
                foreach (var (staff, share, role) in people)
                {
                    var rule = Pick(staff, l.Kind, l.Ref, role); if (rule is null) continue;
                    var amt = (long)Math.Floor(Compute(rule, l.Amt, l.Qty, cost, staff, period, role) * share / 100);
                    if (amt <= 0 && rule.Kind != "Fixed") continue;
                    db.Exec("INSERT INTO commissions(order_id,line_id,staff_id,kind,amount,rule_id,period,note) VALUES($1,$2,$3,$4,$5,$6,$7,$8)", orderId, l.Id, staff, role, amt, rule.Id, period, rule.Name);
                    total += amt;
                }
            }
            // Thưởng đủ tour: tính khi đơn này làm số tour của tháng vượt mốc
            foreach (var staff in workersInOrder)
                foreach (var rule in db.Query(Sel + " WHERE active=1 AND kind='TourBonus' AND role='Worker' AND ((scope='Staff' AND scope_id=$1) OR scope='Default')", Map, staff))
                {
                    using var doc = JsonDocument.Parse(rule.Params); var need = doc.RootElement.GetProperty("tours").GetInt32(); var bonus = doc.RootElement.GetProperty("bonus").GetInt64();
                    var q = "SELECT COUNT(*) FROM order_line_workers w JOIN order_lines l ON l.id=w.line_id JOIN orders o ON o.id=l.order_id WHERE w.staff_id=$1 AND l.kind='Service' AND o.status='Paid' AND substr(o.paid_at,1,7)=$2";
                    var now = db.Scalar<long>(q, staff, period); var before = db.Scalar<long>(q + " AND o.id<>$3", staff, period, orderId);
                    if (before < need && now >= need) { db.Exec("INSERT INTO commissions(order_id,staff_id,kind,amount,rule_id,period,note) VALUES($1,$2,'Bonus',$3,$4,$5,$6)", orderId, staff, bonus, rule.Id, period, $"Đủ {need} tour"); total += bonus; }
                }
            var tip = db.Query("SELECT tip,tip_staff_id FROM orders WHERE id=$1", r => (r.GetInt64(0), r.IsDBNull(1) ? (long?)null : r.GetInt64(1)), orderId)[0];
            if (tip.Item1 > 0 && tip.Item2 is { } ts) { db.Exec("INSERT INTO commissions(order_id,staff_id,kind,amount,period,note) VALUES($1,$2,'Tip',$3,$4,'Tip')", orderId, ts, tip.Item1, period); total += tip.Item1; }
            return total;
        });
    }

    public List<CommissionRow> Report(string period) => db.Query("""
        SELECT s.id,s.name,
          COALESCE(SUM(CASE WHEN c.kind='Worker' THEN c.amount END),0),COALESCE(SUM(CASE WHEN c.kind='Seller' THEN c.amount END),0),
          COALESCE(SUM(CASE WHEN c.kind='Bonus' THEN c.amount END),0),COALESCE(SUM(CASE WHEN c.kind='Tip' THEN c.amount END),0),COALESCE(SUM(c.amount),0)
        FROM commissions c JOIN staff s ON s.id=c.staff_id WHERE c.period=$1 GROUP BY s.id ORDER BY 7 DESC
        """, r => new CommissionRow(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5), r.GetInt64(6)), period);
    public CommissionRow? ForStaff(long staffId, string period) => Report(period).FirstOrDefault(r => r.StaffId == staffId);
}
