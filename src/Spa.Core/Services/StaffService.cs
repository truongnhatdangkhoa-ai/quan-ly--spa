using System.Security.Cryptography;
using Spa.Core.Data; using Spa.Core.Models;
namespace Spa.Core.Services;

public sealed class StaffService(SpaDb db)
{
    public static readonly string[] Roles = { "LeTan", "KTV", "QuanLy", "ThuNgan" };
    static Staff Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt32(5), r.GetInt32(6) == 1);
    const string Sel = "SELECT id,name,phone,role,username,base_salary,active FROM staff";

    public long Add(string name, string role, string phone = "", int baseSalary = 0)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Thiếu tên nhân viên");
        if (!Roles.Contains(role)) throw new ArgumentException("Vai trò không hợp lệ: " + role);
        return db.Insert("INSERT INTO staff(name,phone,role,base_salary) VALUES($1,$2,$3,$4)", name.Trim(), phone.Trim(), role, baseSalary);
    }
    public Staff? Get(long id) => db.Query(Sel + " WHERE id=$1", Map, id).FirstOrDefault();
    public List<Staff> List(bool onlyActive = true) => db.Query(Sel + (onlyActive ? " WHERE active=1" : "") + " ORDER BY name", Map);
    public void Update(long id, string name, string role, string phone, int baseSalary)
    {
        if (string.IsNullOrWhiteSpace(name) || !Roles.Contains(role)) throw new ArgumentException("Thông tin nhân viên không hợp lệ");
        db.Exec("UPDATE staff SET name=$2,role=$3,phone=$4,base_salary=$5 WHERE id=$1", id, name.Trim(), role, phone.Trim(), baseSalary);
    }
    public List<long> ServiceIds(long staffId) => db.Query("SELECT service_id FROM staff_services WHERE staff_id=$1", r => r.GetInt64(0), staffId);
    public void SetActive(long id, bool active) => db.Exec("UPDATE staff SET active=$2 WHERE id=$1", id, active ? 1 : 0);
    public void SetServices(long staffId, IEnumerable<long> serviceIds)
    {
        db.InTx(() => { db.Exec("DELETE FROM staff_services WHERE staff_id=$1", staffId);
            foreach (var s in serviceIds.Distinct()) db.Exec("INSERT INTO staff_services VALUES($1,$2)", staffId, s); return 0; });
    }
    public List<Staff> WhoCanDo(long serviceId) => db.Query(Sel + " WHERE active=1 AND id IN (SELECT staff_id FROM staff_services WHERE service_id=$1) ORDER BY name", Map, serviceId);

    // Tài khoản đăng nhập (điện thoại / PC): PBKDF2-SHA256
    public void SetLogin(long id, string username, string password)
    {
        if (password.Length < 6) throw new ArgumentException("Mật khẩu tối thiểu 6 ký tự");
        var salt = RandomNumberGenerator.GetBytes(16);
        var h = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        db.Exec("UPDATE staff SET username=$2,password_hash=$3 WHERE id=$1", id, username.Trim().ToLowerInvariant(), Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(h));
    }
    public Staff? Login(string username, string password)
    {
        var row = db.Query("SELECT id,password_hash FROM staff WHERE username=$1 AND active=1", r => (r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1)), username.Trim().ToLowerInvariant()).FirstOrDefault();
        if (row.Item2 is null) return null;
        var parts = row.Item2.Split(':'); if (parts.Length != 2) return null;
        var h = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[0]), 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(h, Convert.FromBase64String(parts[1])) ? Get(row.Item1) : null;
    }
}
