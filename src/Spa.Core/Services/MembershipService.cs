using Spa.Core.Data; using Spa.Core.Models;
namespace Spa.Core.Services;

public sealed class MembershipService(SpaDb db)
{
    static Tier Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetDouble(3), r.GetDouble(4), r.GetDouble(5), r.GetString(6), r.GetString(7));
    const string Sel = "SELECT id,name,min_spend,service_discount_pct,product_discount_pct,point_rate_pct,perks,color FROM membership_tiers";

    public List<Tier> Tiers() => db.Query(Sel + " ORDER BY min_spend", Map);
    public void UpdateTier(long id, long minSpend, double serviceDiscountPct, double productDiscountPct, double pointRatePct, string perks)
    {
        if (serviceDiscountPct is < 0 or > 100 || productDiscountPct is < 0 or > 100 || pointRatePct < 0 || minSpend < 0) throw new ArgumentException("Giá trị cấp thẻ không hợp lệ");
        db.Exec("UPDATE membership_tiers SET min_spend=$2,service_discount_pct=$3,product_discount_pct=$4,point_rate_pct=$5,perks=$6 WHERE id=$1", id, minSpend, serviceDiscountPct, productDiscountPct, pointRatePct, perks);
    }
    public Tier TierForSpend(long spend12m) => Tiers().Last(t => t.MinSpend <= spend12m);
    public Tier? NextTier(long spend12m) => Tiers().FirstOrDefault(t => t.MinSpend > spend12m);

    /// <summary>Phát hành thẻ: số thẻ SP-000123, cấp thấp nhất.</summary>
    public string IssueCard(long customerId)
    {
        var existing = db.Scalar<string?>("SELECT card_no FROM customers WHERE id=$1", customerId);
        if (!string.IsNullOrEmpty(existing)) return existing;
        var no = $"SP-{customerId:D6}";
        db.Exec("UPDATE customers SET card_no=$2,tier_id=$3 WHERE id=$1", customerId, no, Tiers()[0].Id);
        return no;
    }
    public Tier? TierOf(long customerId) { var id = db.Scalar<long?>("SELECT tier_id FROM customers WHERE id=$1", customerId); return id is null ? null : Tiers().First(t => t.Id == id); }

    /// <summary>Số tiền cần trả sau ưu đãi cấp thẻ (làm tròn xuống đồng).</summary>
    public (long service, long product) ApplyDiscount(long customerId, long serviceTotal, long productTotal)
    {
        var t = TierOf(customerId); if (t is null) return (serviceTotal, productTotal);
        return ((long)Math.Floor(serviceTotal * (1 - t.ServiceDiscountPct / 100)), (long)Math.Floor(productTotal * (1 - t.ProductDiscountPct / 100)));
    }
    /// <summary>Cộng điểm theo số tiền thanh toán và tỷ lệ của cấp hiện tại (1 điểm = 1.000đ × tỷ lệ%... ở đây: điểm = tiền × tỷ lệ% / 1000).</summary>
    public int EarnPoints(long customerId, long paid, string reason = "ThanhToan")
    {
        var t = TierOf(customerId); if (t is null) return 0;
        var pts = (int)Math.Floor(paid * t.PointRatePct / 100 / 1000);
        if (pts > 0) AddPoints(customerId, pts, reason);
        return pts;
    }
    public void AddPoints(long customerId, int delta, string reason)
    {
        db.InTx(() =>
        {
            var cur = db.Scalar<long>("SELECT points FROM customers WHERE id=$1", customerId);
            if (cur + delta < 0) throw new InvalidOperationException("Không đủ điểm");
            db.Exec("UPDATE customers SET points=points+$2 WHERE id=$1", customerId, delta);
            db.Exec("INSERT INTO point_ledger(customer_id,delta,reason,at) VALUES($1,$2,$3,$4)", customerId, delta, reason, db.Now().ToString("s"));
            return 0;
        });
    }
    /// <summary>Đặt lại cấp theo chi tiêu 12 tháng (tự nâng / hạ). Trả cấp mới.</summary>
    public Tier Recalculate(long customerId, long spend12m)
    {
        var t = TierForSpend(spend12m);
        db.Exec("UPDATE customers SET tier_id=$2 WHERE id=$1 AND card_no IS NOT NULL", customerId, t.Id);
        return t;
    }
}
