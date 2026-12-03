using Spa.Core.Data;
namespace Spa.Core.Services;

public record OrderLine(long Id, string Kind, long RefId, string Name, double Qty, int UnitPrice, long Amount, long? SellerStaffId, long? PackageUseId = null);
public record Order(long Id, long? CustomerId, long? AppointmentId, string Status, DateTime CreatedAt, long Subtotal, long Total, string? Method, long Tip, List<OrderLine> Lines);
public record PayResult(long Total, int PointsEarned, long Commission, List<string> Warnings);

public sealed class OrderService(SpaDb db, CatalogService catalog, InventoryService inventory, MembershipService membership, CommissionService commission, PackageService packages)
{
    const string F = "yyyy-MM-ddTHH:mm:ss";
    public static readonly string[] Methods = { "TienMat", "ChuyenKhoan", "The", "QR" };

    public long CreateWalkIn(long? customerId = null) =>
        db.Insert("INSERT INTO orders(customer_id,created_at) VALUES($1,$2)", customerId, db.Now().ToString(F));

    /// <summary>Tạo đơn từ lịch ĐÃ hoàn tất (mỗi lịch 1 đơn). Mỗi dịch vụ → 1 dòng, người làm = KTV của mục lịch.</summary>
    public long CreateFromAppointment(AppointmentService appts, long apptId) => db.InTx(() =>
    {
        var a = appts.Get(apptId) ?? throw new KeyNotFoundException("Không có lịch");
        if (a.Status != "HoanTat") throw new InvalidOperationException("Chỉ tạo đơn từ lịch đã hoàn tất");
        var ex = db.Scalar<long?>("SELECT id FROM orders WHERE appointment_id=$1", apptId); if (ex is { } e) return e;
        var oid = db.Insert("INSERT INTO orders(customer_id,appointment_id,created_at) VALUES($1,$2,$3)", a.CustomerId, apptId, db.Now().ToString(F));
        foreach (var it in a.Items.Where(i => i.Status != "TuChoi")) AddServiceLine(oid, it.ServiceId, new[] { (it.StaffId, 100.0) }, it.Price);
        return oid;
    });

    void RequireOpen(long orderId) { if (db.Scalar<string?>("SELECT status FROM orders WHERE id=$1", orderId) != "Open") throw new InvalidOperationException("Đơn không ở trạng thái mở"); }

    /// <param name="workers">Người làm và tỷ lệ chia (tổng 100%).</param>
    public long AddServiceLine(long orderId, long serviceId, IEnumerable<(long staffId, double sharePct)> workers, int? price = null) => db.InTx(() =>
    {
        RequireOpen(orderId); var w = workers.ToList();
        if (w.Count == 0 || Math.Abs(w.Sum(x => x.sharePct) - 100) > 0.01) throw new ArgumentException("Tỷ lệ chia người làm phải đủ 100%");
        var sv = catalog.Get(serviceId) ?? throw new KeyNotFoundException("Không có dịch vụ");
        var p = price ?? sv.Price;
        var id = db.Insert("INSERT INTO order_lines(order_id,kind,ref_id,name,qty,unit_price) VALUES($1,'Service',$2,$3,1,$4)", orderId, serviceId, sv.Name, p);
        foreach (var (s, pct) in w) db.Exec("INSERT INTO order_line_workers VALUES($1,$2,$3)", id, s, pct);
        return id;
    });
    /// <summary>Bán liệu trình / thẻ trả trước (cần có khách). Thanh toán xong khách mới có buổi.</summary>
    public long AddPackageLine(long orderId, long packageId, long? sellerStaffId)
    {
        RequireOpen(orderId);
        if (db.Scalar<long?>("SELECT customer_id FROM orders WHERE id=$1", orderId) is null) throw new InvalidOperationException("Bán liệu trình cần chọn khách");
        var p = packages.Get(packageId) ?? throw new KeyNotFoundException("Không có gói");
        return db.Insert("INSERT INTO order_lines(order_id,kind,ref_id,name,qty,unit_price,seller_staff_id) VALUES($1,'Package',$2,$3,1,$4,$5)", orderId, packageId, p.Name, p.Price, sellerStaffId);
    }
    /// <summary>Trừ 1 buổi liệu trình cho dòng dịch vụ (trừ thật khi thanh toán; hoa hồng vẫn tính trên giá niêm yết).</summary>
    public void UsePackage(long lineId, long customerPackageId)
    {
        var l = db.Query("SELECT order_id,kind,ref_id,unit_price FROM order_lines WHERE id=$1", r => (r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt32(3)), lineId).FirstOrDefault();
        if (l == default) throw new KeyNotFoundException("Không có dòng"); RequireOpen(l.Item1);
        if (l.Item2 != "Service") throw new InvalidOperationException("Chỉ dùng liệu trình cho dịch vụ");
        var cust = db.Scalar<long?>("SELECT customer_id FROM orders WHERE id=$1", l.Item1);
        packages.Validate(customerPackageId, cust, l.Item3);
        db.Exec("UPDATE order_lines SET package_use_id=$2,comm_base=$3 WHERE id=$1", lineId, customerPackageId, l.Item4);
    }
    public long AddProductLine(long orderId, long productId, double qty, long? sellerStaffId)
    {
        RequireOpen(orderId); if (qty <= 0) throw new ArgumentException("Số lượng phải > 0");
        var p = inventory.Get(productId) ?? throw new KeyNotFoundException("Không có sản phẩm");
        if (p.Kind != "BanLe") throw new InvalidOperationException("Sản phẩm này không bán lẻ");
        return db.Insert("INSERT INTO order_lines(order_id,kind,ref_id,name,qty,unit_price,seller_staff_id) VALUES($1,'Product',$2,$3,$4,$5,$6)", orderId, productId, p.Name, qty, p.Price, sellerStaffId);
    }
    public void RemoveLine(long lineId) => db.InTx(() =>
    {
        var oid = db.Scalar<long>("SELECT order_id FROM order_lines WHERE id=$1", lineId); RequireOpen(oid);
        db.Exec("DELETE FROM order_line_workers WHERE line_id=$1", lineId); db.Exec("DELETE FROM order_lines WHERE id=$1", lineId); return 0;
    });

    public Order? Get(long id)
    {
        var o = db.Query("SELECT id,customer_id,appointment_id,status,created_at,subtotal,total,method,tip FROM orders WHERE id=$1",
            r => (r.GetInt64(0), r.IsDBNull(1) ? (long?)null : r.GetInt64(1), r.IsDBNull(2) ? (long?)null : r.GetInt64(2), r.GetString(3), DateTime.Parse(r.GetString(4)), r.GetInt64(5), r.GetInt64(6), r.IsDBNull(7) ? null : r.GetString(7), r.GetInt64(8)), id).FirstOrDefault();
        if (o == default) return null;
        var lines = db.Query("SELECT id,kind,ref_id,name,qty,unit_price,amount,seller_staff_id,package_use_id FROM order_lines WHERE order_id=$1 ORDER BY id",
            r => new OrderLine(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetDouble(4), r.GetInt32(5), r.GetInt64(6), r.IsDBNull(7) ? null : r.GetInt64(7), r.IsDBNull(8) ? null : r.GetInt64(8)), id);
        return new Order(o.Item1, o.Item2, o.Item3, o.Item4, o.Item5, o.Item6, o.Item7, o.Item8, o.Item9, lines);
    }

    /// <summary>Thanh toán: áp ưu đãi cấp thẻ, trừ kho (SP bán: bắt buộc đủ; vật tư dịch vụ: trừ được bao nhiêu hay bấy nhiêu, thiếu thì báo), cộng điểm, đặt lại cấp, tính hoa hồng.</summary>
    public PayResult Pay(long orderId, string method, long tip = 0, long? tipStaffId = null, long? actorStaffId = null)
    {
        if (!Methods.Contains(method)) throw new ArgumentException("Hình thức thanh toán không hợp lệ");
        if (tip < 0 || (tip > 0 && tipStaffId is null)) throw new ArgumentException("Tip không hợp lệ");
        return db.InTx(() =>
        {
            RequireOpen(orderId);
            var o = Get(orderId)!; if (o.Lines.Count == 0) throw new InvalidOperationException("Đơn chưa có dòng nào");
            var tier = o.CustomerId is { } cid ? membership.TierOf(cid) : null; var warns = new List<string>();
            long sub = 0, total = 0;
            foreach (var l in o.Lines)
            {
                if (l.Kind == "Package") { db.Exec("UPDATE order_lines SET amount=$2 WHERE id=$1", l.Id, l.UnitPrice); sub += l.UnitPrice; total += l.UnitPrice; continue; }
                var puse = db.Scalar<long?>("SELECT package_use_id FROM order_lines WHERE id=$1", l.Id);
                if (puse is { } cpid)
                {
                    packages.Consume(cpid, o.CustomerId, l.RefId, orderId);
                    db.Exec("UPDATE order_lines SET amount=0 WHERE id=$1", l.Id); sub += l.UnitPrice;
                    foreach (var (pid2, q2) in catalog.Recipe(l.RefId))
                        try { inventory.Issue(pid2, q2, "DichVu", "DH" + orderId, actorStaffId); } catch (InvalidOperationException) { warns.Add($"Thiếu vật tư cho «{l.Name}» (sản phẩm #{pid2}) — kiểm kho"); }
                    continue;
                }
                var gross = (long)Math.Floor(l.Qty * l.UnitPrice); var pct = l.Kind == "Service" ? tier?.ServiceDiscountPct ?? 0 : tier?.ProductDiscountPct ?? 0;
                var net = (long)Math.Floor(gross * (1 - pct / 100)); sub += gross; total += net;
                db.Exec("UPDATE order_lines SET amount=$2 WHERE id=$1", l.Id, net);
                if (l.Kind == "Product") inventory.Issue(l.RefId, l.Qty, "BanLe", "DH" + orderId, actorStaffId);
                else foreach (var (pid, q) in catalog.Recipe(l.RefId))
                    try { inventory.Issue(pid, q, "DichVu", "DH" + orderId, actorStaffId); }
                    catch (InvalidOperationException) { warns.Add($"Thiếu vật tư cho «{l.Name}» (sản phẩm #{pid}) — kiểm kho"); }
            }
            db.Exec("UPDATE orders SET status='Paid',paid_at=$2,method=$3,subtotal=$4,total=$5,tip=$6,tip_staff_id=$7 WHERE id=$1", orderId, db.Now().ToString(F), method, sub, total, tip, tipStaffId);
            foreach (var l in o.Lines.Where(x => x.Kind == "Package")) packages.Issue(l.RefId, o.CustomerId!.Value, l.UnitPrice, orderId);
            var pts = 0;
            if (o.CustomerId is { } c)
            {
                pts = membership.EarnPoints(c, total, "DH" + orderId);
                if (db.Scalar<string?>("SELECT card_no FROM customers WHERE id=$1", c) != null) membership.Recalculate(c, Spend12m(c));
            }
            var comm = commission.ForOrder(orderId);
            return new PayResult(total, pts, comm, warns);
        });
    }

    public long Spend12m(long customerId) => db.Scalar<long>("SELECT COALESCE(SUM(total),0) FROM orders WHERE customer_id=$1 AND status='Paid' AND paid_at>=$2", customerId, db.Now().AddYears(-1).ToString(F));
    public long Revenue(DateTime day) => db.Scalar<long>("SELECT COALESCE(SUM(total),0) FROM orders WHERE status='Paid' AND substr(paid_at,1,10)=$1", day.ToString("yyyy-MM-dd"));
}
