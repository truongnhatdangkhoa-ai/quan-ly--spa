using Spa.Core.Data;
namespace Spa.Core.Services;

public record ApptItem(long Id, long ApptId, long ServiceId, string ServiceName, long StaffId, string StaffName, DateTime Start, DateTime End, int Price, string Status, string RejectReason);
public record Appointment(long Id, long CustomerId, string CustomerName, long? RoomId, DateTime Start, DateTime End, string Status, string Source, string Note, List<ApptItem> Items);
public class ConflictException(string msg) : InvalidOperationException(msg);

public sealed class AppointmentService(SpaDb db)
{
    const string F = "yyyy-MM-ddTHH:mm:ss";
    static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["Moi"] = ["Huy", "KhongDen"], ["TuChoi"] = ["Huy"], ["XacNhan"] = ["KhachDen", "Huy", "KhongDen"],
        ["KhachDen"] = ["DangLam", "Huy"], ["DangLam"] = ["HoanTat"], ["HoanTat"] = [], ["Huy"] = [], ["KhongDen"] = [],
    };

    public long AddRoom(string name) => db.Insert("INSERT INTO rooms(name) VALUES($1)", name.Trim());
    public List<(long Id, string Name)> Rooms() => db.Query("SELECT id,name FROM rooms WHERE active=1 ORDER BY name", r => (r.GetInt64(0), r.GetString(1)));

    /// <summary>Tạo lịch. Các dịch vụ làm nối tiếp nhau; mỗi KTV bị giữ chỗ thêm thời gian dọn sau dịch vụ của mình.</summary>
    public long Create(long customerId, DateTime start, IEnumerable<(long serviceId, long staffId)> items, long? roomId = null, string source = "QuayLeTan", string note = "", long? createdBy = null)
    {
        var list = items.ToList(); if (list.Count == 0) throw new ArgumentException("Cần ít nhất 1 dịch vụ");
        if (db.Scalar<long>("SELECT COUNT(*) FROM customers WHERE id=$1", customerId) == 0) throw new KeyNotFoundException("Không có khách");
        if (start < db.Now().AddMinutes(-5)) throw new ArgumentException("Không đặt lịch trong quá khứ");
        return db.InTx(() =>
        {
            var t = start; var planned = new List<(long svc, long staff, DateTime s, DateTime e, DateTime occ, int price)>();
            foreach (var (svcId, staffId) in list)
            {
                var sv = db.Query("SELECT minutes,buffer_minutes,price,active FROM services WHERE id=$1", r => (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)), svcId).FirstOrDefault();
                if (sv == default || sv.Item4 == 0) throw new KeyNotFoundException("Dịch vụ không tồn tại / đã ngừng: " + svcId);
                if (db.Scalar<long>("SELECT COUNT(*) FROM staff WHERE id=$1 AND active=1", staffId) == 0) throw new KeyNotFoundException("Nhân viên không hoạt động: " + staffId);
                if (db.Scalar<long>("SELECT COUNT(*) FROM staff_services WHERE staff_id=$1 AND service_id=$2", staffId, svcId) == 0)
                    throw new InvalidOperationException("Nhân viên chưa được gán dịch vụ này");
                var e = t.AddMinutes(sv.Item1); planned.Add((svcId, staffId, t, e, e.AddMinutes(sv.Item2), sv.Item3)); t = e;
            }
            foreach (var p in planned) CheckStaffFree(p.staff, p.s, p.occ, 0);
            var apptEnd = planned[^1].e; var occEnd = planned[^1].occ;
            if (roomId is { } rid) CheckRoomFree(rid, start, occEnd, 0);
            var id = db.Insert("INSERT INTO appointments(customer_id,room_id,start_at,end_at,occ_end,source,note,created_by,created_at) VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9)",
                customerId, roomId, start.ToString(F), apptEnd.ToString(F), occEnd.ToString(F), source, note, createdBy, db.Now().ToString(F));
            foreach (var p in planned)
                db.Exec("INSERT INTO appointment_items(appointment_id,service_id,staff_id,start_at,end_at,occ_end,price) VALUES($1,$2,$3,$4,$5,$6,$7)", id, p.svc, p.staff, p.s.ToString(F), p.e.ToString(F), p.occ.ToString(F), p.price);
            return id;
        });
    }

    void CheckStaffFree(long staffId, DateTime s, DateTime occ, long ignoreItem, long sameAppt = 0)
    {
        var n = db.Scalar<long>("""
            SELECT COUNT(*) FROM appointment_items i JOIN appointments a ON a.id=i.appointment_id
            WHERE i.staff_id=$1 AND i.id<>$4 AND i.status<>'TuChoi' AND a.status NOT IN ('Huy','KhongDen') AND i.start_at<$3 AND $2<(CASE WHEN a.id=$5 THEN i.end_at ELSE i.occ_end END)
            """, staffId, s.ToString(F), occ.ToString(F), ignoreItem, sameAppt);
        if (n > 0) throw new ConflictException("Nhân viên đã có lịch trùng giờ");
    }
    void CheckRoomFree(long roomId, DateTime s, DateTime occ, long ignoreAppt)
    {
        var n = db.Scalar<long>("SELECT COUNT(*) FROM appointments WHERE room_id=$1 AND id<>$4 AND status NOT IN ('Huy','KhongDen') AND start_at<$3 AND $2<occ_end", roomId, s.ToString(F), occ.ToString(F), ignoreAppt);
        if (n > 0) throw new ConflictException("Phòng đã có lịch trùng giờ");
    }

    // ---- đọc
    const string SelA = "SELECT a.id,a.customer_id,c.name,a.room_id,a.start_at,a.end_at,a.status,a.source,a.note FROM appointments a JOIN customers c ON c.id=a.customer_id";
    const string SelI = "SELECT i.id,i.appointment_id,i.service_id,s.name,i.staff_id,st.name,i.start_at,i.end_at,i.price,i.status,i.reject_reason FROM appointment_items i JOIN services s ON s.id=i.service_id JOIN staff st ON st.id=i.staff_id";
    static ApptItem MapI(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), r.GetString(3), r.GetInt64(4), r.GetString(5), DateTime.Parse(r.GetString(6)), DateTime.Parse(r.GetString(7)), r.GetInt32(8), r.GetString(9), r.GetString(10));
    List<Appointment> Load(string where, params object?[] p) =>
        db.Query(SelA + " WHERE " + where + " ORDER BY a.start_at", r => (r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.IsDBNull(3) ? (long?)null : r.GetInt64(3), DateTime.Parse(r.GetString(4)), DateTime.Parse(r.GetString(5)), r.GetString(6), r.GetString(7), r.GetString(8)), p)
          .Select(a => new Appointment(a.Item1, a.Item2, a.Item3, a.Item4, a.Item5, a.Item6, a.Item7, a.Item8, a.Item9, db.Query(SelI + " WHERE i.appointment_id=$1 ORDER BY i.start_at", MapI, a.Item1))).ToList();
    public Appointment? Get(long id) => Load("a.id=$1", id).FirstOrDefault();
    public List<Appointment> ByDate(DateTime day) => Load("a.start_at>=$1 AND a.start_at<$2", day.Date.ToString(F), day.Date.AddDays(1).ToString(F));
    /// <summary>Lịch của 1 KTV trong ngày (không gồm lịch đã hủy / không đến).</summary>
    public List<Appointment> ForStaff(long staffId, DateTime day) =>
        Load("a.start_at>=$1 AND a.start_at<$2 AND a.status NOT IN ('Huy','KhongDen') AND a.id IN (SELECT appointment_id FROM appointment_items WHERE staff_id=$3)", day.Date.ToString(F), day.Date.AddDays(1).ToString(F), staffId);
    public int PendingFor(long staffId) => (int)db.Scalar<long>("SELECT COUNT(*) FROM appointment_items i JOIN appointments a ON a.id=i.appointment_id WHERE i.staff_id=$1 AND i.status='Moi' AND a.status='Moi' AND a.start_at>=$2", staffId, db.Now().Date.ToString(F));

    // ---- KTV xác nhận / từ chối
    ApptItem GetItem(long id) => db.Query(SelI + " WHERE i.id=$1", MapI, id).FirstOrDefault() ?? throw new KeyNotFoundException("Không có mục lịch");
    public void Confirm(long itemId, long staffId) => db.InTx(() =>
    {
        var it = GetItem(itemId); if (it.StaffId != staffId) throw new UnauthorizedAccessException("Không phải lịch của bạn");
        var a = Get(it.ApptId)!; if (a.Status != "Moi") throw new InvalidOperationException("Lịch không ở trạng thái chờ xác nhận");
        if (it.Status != "Moi") throw new InvalidOperationException("Đã xử lý rồi");
        db.Exec("UPDATE appointment_items SET status='XacNhan' WHERE id=$1", itemId);
        if (Get(it.ApptId)!.Items.All(x => x.Status == "XacNhan")) db.Exec("UPDATE appointments SET status='XacNhan' WHERE id=$1", it.ApptId);
        return 0;
    });
    public void Reject(long itemId, long staffId, string reason) => db.InTx(() =>
    {
        var it = GetItem(itemId); if (it.StaffId != staffId) throw new UnauthorizedAccessException("Không phải lịch của bạn");
        if (Get(it.ApptId)!.Status != "Moi") throw new InvalidOperationException("Lịch không ở trạng thái chờ xác nhận");
        db.Exec("UPDATE appointment_items SET status='TuChoi',reject_reason=$2 WHERE id=$1", itemId, reason ?? "");
        db.Exec("UPDATE appointments SET status='TuChoi' WHERE id=$1", it.ApptId); return 0;
    });
    /// <summary>Lễ tân đổi KTV cho mục bị từ chối → lịch về "Mới" chờ KTV mới xác nhận.</summary>
    public void Reassign(long itemId, long newStaffId) => db.InTx(() =>
    {
        var it = GetItem(itemId); if (it.Status != "TuChoi") throw new InvalidOperationException("Chỉ đổi KTV cho mục bị từ chối");
        if (db.Scalar<long>("SELECT COUNT(*) FROM staff_services WHERE staff_id=$1 AND service_id=$2", newStaffId, it.ServiceId) == 0) throw new InvalidOperationException("Nhân viên chưa được gán dịch vụ này");
        var occ = DateTime.Parse(db.Scalar<string>("SELECT occ_end FROM appointment_items WHERE id=$1", itemId));
        CheckStaffFree(newStaffId, it.Start, occ, itemId, it.ApptId); // cùng 1 lượt khách: không cần dọn giữa các dịch vụ
        db.Exec("UPDATE appointment_items SET staff_id=$2,status='Moi',reject_reason='' WHERE id=$1", itemId, newStaffId);
        if (Get(it.ApptId)!.Items.All(x => x.Status != "TuChoi")) db.Exec("UPDATE appointments SET status='Moi' WHERE id=$1", it.ApptId);
        return 0;
    });

    // ---- trạng thái chung
    public void SetStatus(long apptId, string to)
    {
        var a = Get(apptId) ?? throw new KeyNotFoundException("Không có lịch");
        if (!Allowed[a.Status].Contains(to)) throw new InvalidOperationException($"Không chuyển được {a.Status} → {to}");
        db.Exec("UPDATE appointments SET status=$2 WHERE id=$1", apptId, to);
    }
    public void Arrive(long id) => SetStatus(id, "KhachDen");
    public void Start(long id) => SetStatus(id, "DangLam");
    public void Finish(long id) => SetStatus(id, "HoanTat");
    public void Cancel(long id) => SetStatus(id, "Huy");
    public void NoShow(long id) => SetStatus(id, "KhongDen");
}
