using System.Security.Cryptography;
using System.Text;
using Spa.Core.Data; using Spa.Core.Models;
namespace Spa.Core.Services;

public sealed class SessionService(SpaDb db, StaffService staff)
{
    const string F = "yyyy-MM-ddTHH:mm:ss";
    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public string Create(long staffId, int days = 30)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        db.Exec("DELETE FROM sessions WHERE expires_at<$1", db.Now().ToString(F));
        db.Exec("INSERT INTO sessions VALUES($1,$2,$3,$4)", Hash(token), staffId, db.Now().ToString(F), db.Now().AddDays(days).ToString(F));
        return token;
    }
    public Staff? Resolve(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var id = db.Scalar<long?>("SELECT staff_id FROM sessions WHERE token_hash=$1 AND expires_at>=$2", Hash(token), db.Now().ToString(F));
        var s = id is null ? null : staff.Get(id.Value);
        return s is { Active: true } ? s : null;
    }
    public void Revoke(string token) => db.Exec("DELETE FROM sessions WHERE token_hash=$1", Hash(token));
}
