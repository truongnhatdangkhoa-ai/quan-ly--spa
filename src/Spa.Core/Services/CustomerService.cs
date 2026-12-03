using Spa.Core.Data; using Spa.Core.Models;
namespace Spa.Core.Services;

public sealed class CustomerService(SpaDb db)
{
    const string Sel = "SELECT c.id,c.name,c.phone,c.birthday,c.skin_note,c.allergy,c.note,c.card_no,c.tier_id,t.name,c.points FROM customers c LEFT JOIN membership_tiers t ON t.id=c.tier_id";
    static Customer Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2),
        r.IsDBNull(3) ? null : DateTime.Parse(r.GetString(3)), r.GetString(4), r.GetString(5), r.GetString(6),
        r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetInt64(8), r.IsDBNull(9) ? null : r.GetString(9), r.GetInt32(10));

    public static string NormalizePhone(string p) { var d = new string(p.Where(char.IsDigit).ToArray()); return d.StartsWith("84") && d.Length >= 11 ? "0" + d[2..] : d; }

    public long Add(string name, string phone = "", DateTime? birthday = null, string allergy = "", string skinNote = "", string note = "")
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Thiếu tên khách");
        var ph = NormalizePhone(phone);
        if (ph != "" && db.Scalar<long>("SELECT COUNT(*) FROM customers WHERE phone=$1", ph) > 0) throw new InvalidOperationException("Số điện thoại đã có khách: " + ph);
        return db.Insert("INSERT INTO customers(name,phone,birthday,allergy,skin_note,note,created_at) VALUES($1,$2,$3,$4,$5,$6,$7)",
            name.Trim(), ph, birthday?.ToString("yyyy-MM-dd"), allergy, skinNote, note, db.Now().ToString("s"));
    }
    public Customer? Get(long id) => db.Query(Sel + " WHERE c.id=$1", Map, id).FirstOrDefault();
    public List<Customer> Search(string q)
    {
        var like = "%" + q.Trim() + "%"; var digits = NormalizePhone(q);
        return db.Query(Sel + " WHERE c.name LIKE $1 OR (c.phone<>'' AND c.phone LIKE $2) OR c.card_no LIKE $1 ORDER BY c.name LIMIT 50", Map, like, "%" + (digits == "" ? "\u0001" : digits) + "%");
    }

    /// <summary>Sinh nhật trong N ngày tới (kể cả hôm nay), kèm trạng thái đã liên hệ năm nay. Xử lý 29/2.</summary>
    public List<BirthdayItem> UpcomingBirthdays(int days)
    {
        var today = db.Now().Date; var res = new List<BirthdayItem>();
        var contacted = db.Query("SELECT customer_id FROM contact_log WHERE kind='SinhNhat' AND year=$1", r => r.GetInt64(0), today.Year).ToHashSet();
        foreach (var c in db.Query(Sel + " WHERE c.birthday IS NOT NULL", Map))
        {
            var next = NextOccurrence(c.Birthday!.Value, today);
            var left = (next - today).Days;
            if (left <= days) res.Add(new BirthdayItem(c, next, left, contacted.Contains(c.Id) && next.Year == today.Year));
        }
        return res.OrderBy(b => b.DaysLeft).ThenBy(b => b.Customer.Name).ToList();
    }
    public static DateTime NextOccurrence(DateTime birthday, DateTime today)
    {
        DateTime At(int y) => birthday.Month == 2 && birthday.Day == 29 && !DateTime.IsLeapYear(y) ? new DateTime(y, 2, 28) : new DateTime(y, birthday.Month, birthday.Day);
        var d = At(today.Year); return d < today ? At(today.Year + 1) : d;
    }
    /// <summary>Ghi nhận nhân viên đã liên hệ chúc sinh nhật (mỗi khách 1 lần / năm).</summary>
    public bool MarkBirthdayContacted(long customerId, long? staffId = null, string note = "")
    {
        var y = db.Now().Year;
        return db.Exec("INSERT OR IGNORE INTO contact_log(customer_id,kind,year,staff_id,at,note) VALUES($1,'SinhNhat',$2,$3,$4,$5)", customerId, y, staffId, db.Now().ToString("s"), note) == 1;
    }
}
