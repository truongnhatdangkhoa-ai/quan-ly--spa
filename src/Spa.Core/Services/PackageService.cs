using Spa.Core.Data;
namespace Spa.Core.Services;

public record Package(long Id, string Name, long ServiceId, string ServiceName, int Sessions, int Price, int ValidDays, bool Active);
public record CustomerPackage(long Id, long PackageId, string Name, long ServiceId, int Remaining, DateTime ExpiresAt, bool Usable);

public sealed class PackageService(SpaDb db)
{
    const string F = "yyyy-MM-ddTHH:mm:ss";
    const string Sel = "SELECT p.id,p.name,p.service_id,s.name,p.sessions,p.price,p.valid_days,p.active FROM packages p JOIN services s ON s.id=p.service_id";
    static Package Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7) == 1);

    public long Add(string name, long serviceId, int sessions, int price, int validDays = 365)
    {
        if (string.IsNullOrWhiteSpace(name) || sessions <= 0 || price < 0 || validDays <= 0) throw new ArgumentException("Thông tin gói không hợp lệ");
        return db.Insert("INSERT INTO packages(name,service_id,sessions,price,valid_days) VALUES($1,$2,$3,$4,$5)", name.Trim(), serviceId, sessions, price, validDays);
    }
    public Package? Get(long id) => db.Query(Sel + " WHERE p.id=$1", Map, id).FirstOrDefault();
    public List<Package> List(bool onlyActive = true) => db.Query(Sel + (onlyActive ? " WHERE p.active=1" : "") + " ORDER BY p.name", Map);
    public void SetActive(long id, bool a) => db.Exec("UPDATE packages SET active=$2 WHERE id=$1", id, a ? 1 : 0);

    /// <summary>Cấp gói cho khách (gọi khi thanh toán đơn có dòng bán gói).</summary>
    public long Issue(long packageId, long customerId, int paid, long orderId)
    {
        var p = Get(packageId) ?? throw new KeyNotFoundException("Không có gói");
        return db.Insert("INSERT INTO customer_packages(customer_id,package_id,service_id,remaining,expires_at,price_paid,order_id,created_at) VALUES($1,$2,$3,$4,$5,$6,$7,$8)",
            customerId, packageId, p.ServiceId, p.Sessions, db.Now().AddDays(p.ValidDays).ToString(F), paid, orderId, db.Now().ToString(F));
    }
    public List<CustomerPackage> ForCustomer(long customerId, bool onlyUsable = false)
    {
        var now = db.Now();
        var l = db.Query("SELECT cp.id,cp.package_id,p.name,cp.service_id,cp.remaining,cp.expires_at FROM customer_packages cp JOIN packages p ON p.id=cp.package_id WHERE cp.customer_id=$1 ORDER BY cp.expires_at",
            r => { var exp = DateTime.Parse(r.GetString(5)); return new CustomerPackage(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetInt64(3), r.GetInt32(4), exp, r.GetInt32(4) > 0 && exp >= now); }, customerId);
        return onlyUsable ? l.Where(x => x.Usable).ToList() : l;
    }
    public void Validate(long customerPackageId, long? orderCustomerId, long serviceId)
    {
        var cp = db.Query("SELECT customer_id,service_id,remaining,expires_at FROM customer_packages WHERE id=$1", r => (r.GetInt64(0), r.GetInt64(1), r.GetInt32(2), DateTime.Parse(r.GetString(3))), customerPackageId).FirstOrDefault();
        if (cp == default) throw new KeyNotFoundException("Không có gói của khách");
        if (orderCustomerId != cp.Item1) throw new InvalidOperationException("Gói không thuộc khách của đơn");
        if (cp.Item2 != serviceId) throw new InvalidOperationException("Gói không áp dụng cho dịch vụ này");
        if (cp.Item3 <= 0) throw new InvalidOperationException("Gói đã hết buổi");
        if (cp.Item4 < db.Now()) throw new InvalidOperationException("Gói đã hết hạn");
    }
    /// <summary>Trừ 1 buổi (kiểm tra lại, tránh dùng 1 buổi cho 2 đơn).</summary>
    public void Consume(long customerPackageId, long? orderCustomerId, long serviceId, long orderId)
    {
        Validate(customerPackageId, orderCustomerId, serviceId);
        db.Exec("UPDATE customer_packages SET remaining=remaining-1 WHERE id=$1", customerPackageId);
        db.Exec("INSERT INTO package_uses(customer_package_id,order_id,at) VALUES($1,$2,$3)", customerPackageId, orderId, db.Now().ToString(F));
    }
}
