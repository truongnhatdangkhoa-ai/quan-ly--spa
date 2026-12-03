using Spa.Core.Data; using Spa.Core.Services;
namespace Spa.Core.Tests;

public class BookingTests
{
    class Env
    {
        public SpaDb Db = SpaDb.InMemory(); public DateTime T = new(2026, 12, 3, 8, 0, 0);
        public StaffService Staff; public CatalogService Cat; public InventoryService Inv; public CustomerService Cus; public MembershipService Mem;
        public PackageService Pkg; public AppointmentService Appt; public CommissionService Com; public OrderService Ord;
        public long Lan, Mai, Da, Massage, Ha, Room1;
        public Env()
        {
            Db.Now = () => T;
            Staff = new(Db); Cat = new(Db); Inv = new(Db); Cus = new(Db); Mem = new(Db); Appt = new(Db); Com = new(Db); Pkg = new(Db); Ord = new(Db, Cat, Inv, Mem, Com, Pkg);
            Lan = Staff.Add("Lan", "KTV"); Mai = Staff.Add("Mai", "KTV");
            Da = Cat.AddService("Chăm sóc da", 450000, 60, bufferMinutes: 10); Massage = Cat.AddService("Massage", 750000, 90);
            Staff.SetServices(Lan, new[] { Da, Massage }); Staff.SetServices(Mai, new[] { Massage });
            Ha = Cus.Add("Hà", "0911"); Room1 = Appt.AddRoom("P1");
        }
        public long Book(DateTime at, long svc, long staff, long? room = null) => Appt.Create(Ha, at, new[] { (svc, staff) }, room);
        public void ToDone(long a) { Appt.Arrive(a); Appt.Start(a); Appt.Finish(a); }
    }
    static DateTime At(int h, int m = 0) => new(2026, 12, 3, h, m, 0);

    [Fact] public void ChongTrungGioKTVVaPhong()
    {
        var e = new Env(); e.Book(At(9), e.Da, e.Lan, e.Room1);          // 9:00–10:00, giữ tới 10:10
        Assert.Throws<ConflictException>(() => e.Book(At(10), e.Da, e.Lan));                 // 10:00 < 10:10 → trùng (buffer)
        e.Book(At(10, 10), e.Da, e.Lan);                                                      // đúng 10:10 → được
        Assert.Throws<ConflictException>(() => e.Book(At(9, 30), e.Massage, e.Mai, e.Room1)); // trùng phòng
        e.Book(At(9, 30), e.Massage, e.Mai);                                                  // KTV khác, không phòng → được
        Assert.Throws<InvalidOperationException>(() => e.Book(At(14), e.Da, e.Mai));          // Mai chưa gán dịch vụ da
        Assert.Throws<ArgumentException>(() => e.Book(At(7), e.Da, e.Lan));                   // quá khứ
    }

    [Fact] public void HuyGiaiPhongKhungGio()
    {
        var e = new Env(); var a = e.Book(At(9), e.Da, e.Lan); e.Appt.Cancel(a);
        e.Book(At(9), e.Da, e.Lan); Assert.Throws<InvalidOperationException>(() => e.Appt.Start(a));
    }

    [Fact] public void KtvXacNhanTuChoiVaDoiNguoi()
    {
        var e = new Env(); var a = e.Appt.Create(e.Ha, At(9), new[] { (e.Da, e.Lan), (e.Massage, e.Mai) });
        var items = e.Appt.Get(a)!.Items; Assert.Equal(At(10), items[1].Start); // nối tiếp
        Assert.Equal(1, e.Appt.PendingFor(e.Mai));
        Assert.Throws<UnauthorizedAccessException>(() => e.Appt.Confirm(items[0].Id, e.Mai));
        e.Appt.Confirm(items[0].Id, e.Lan); Assert.Equal("Moi", e.Appt.Get(a)!.Status);
        e.Appt.Reject(items[1].Id, e.Mai, "Bận"); Assert.Equal("TuChoi", e.Appt.Get(a)!.Status);
        e.Appt.Reassign(items[1].Id, e.Lan); Assert.Equal("Moi", e.Appt.Get(a)!.Status);
        e.Appt.Confirm(items[1].Id, e.Lan); Assert.Equal("XacNhan", e.Appt.Get(a)!.Status);
        Assert.Single(e.Appt.ForStaff(e.Lan, At(0)));
    }

    [Fact] public void TrangThaiPhaiDungThuTu()
    {
        var e = new Env(); var a = e.Book(At(9), e.Da, e.Lan);
        Assert.Throws<InvalidOperationException>(() => e.Appt.Arrive(a)); // chưa xác nhận
        e.Appt.Confirm(e.Appt.Get(a)!.Items[0].Id, e.Lan); e.Appt.Arrive(a); e.Appt.Start(a); e.Appt.Finish(a);
        Assert.Throws<InvalidOperationException>(() => e.Appt.Cancel(a));
    }

    static long Pay(Env e, long appt, out PayResult res) { var o = e.Ord.CreateFromAppointment(e.Appt, appt); res = e.Ord.Pay(o, "TienMat"); return o; }
    long Done(Env e, DateTime at, long svc, long staff) { var a = e.Book(at, svc, staff); e.Appt.Confirm(e.Appt.Get(a)!.Items[0].Id, staff); e.ToDone(a); return a; }

    [Fact] public void DonHang_UuDaiTheTruKhoDiemVaHoaHong()
    {
        var e = new Env(); e.Mem.IssueCard(e.Ha); e.Mem.Recalculate(e.Ha, 12_000_000); // Vàng: DV -10%, SP -5%, điểm 3%
        var serum = e.Inv.AddProduct("SR", "Serum", 520000, cost: 300000); e.Inv.Receive(serum, 5);
        var oil = e.Inv.AddProduct("DAU", "Dầu", 0, kind: "TieuHao", unit: "ml"); e.Inv.Receive(oil, 5); e.Cat.SetRecipe(e.Da, new[] { (oil, 2.0) });
        e.Com.AddRule("Percent", """{"pct":10}"""); e.Com.AddRule("Percent", """{"pct":20}""", "Product", "Seller");
        var a = Done(e, At(9), e.Da, e.Lan);
        var o = e.Ord.CreateFromAppointment(e.Appt, a); Assert.Equal(o, e.Ord.CreateFromAppointment(e.Appt, a)); // idempotent
        e.Ord.AddProductLine(o, serum, 1, e.Lan);
        var r = e.Ord.Pay(o, "ChuyenKhoan", tip: 50000, tipStaffId: e.Lan);
        Assert.Equal(405000 + 494000, r.Total);                    // 450k*0.9 + 520k*0.95
        Assert.Equal(26, r.PointsEarned);                           // floor(899000*3%/1000)
        Assert.Equal(40500 + 98800, r.Commission - 50000);          // 10% DV + 20% SP (trên giá đã giảm)
        Assert.Equal(4, e.Inv.Get(serum)!.Stock); Assert.Equal(3, e.Inv.Get(oil)!.Stock);
        Assert.Equal("Paid", e.Ord.Get(o)!.Status); Assert.Equal(899000, e.Ord.Revenue(At(0)));
        Assert.Throws<InvalidOperationException>(() => e.Ord.Pay(o, "TienMat"));
        Assert.Equal(40500 + 98800 + 50000, e.Com.ForStaff(e.Lan, "2026-12")!.Total);
    }

    [Fact] public void ThieuHangBanLaLoi_ThieuVatTuChiCanhBao()
    {
        var e = new Env(); var sp = e.Inv.AddProduct("X", "X", 100000); var oil = e.Inv.AddProduct("D", "D", 0, kind: "TieuHao"); e.Inv.Receive(oil, 1); e.Cat.SetRecipe(e.Da, new[] { (oil, 2.0) });
        var a = Done(e, At(9), e.Da, e.Lan); var o = e.Ord.CreateFromAppointment(e.Appt, a);
        var l = e.Ord.AddProductLine(o, sp, 1, e.Lan);
        Assert.Throws<InvalidOperationException>(() => e.Ord.Pay(o, "TienMat")); // không có tồn → rollback
        Assert.Equal("Open", e.Ord.Get(o)!.Status); e.Ord.RemoveLine(l);
        var r = e.Ord.Pay(o, "TienMat"); Assert.Single(r.Warnings); Assert.Equal(450000, r.Total);
    }

    [Fact] public void HoaHong_UuTienNhanVienHonDichVuHonMacDinh()
    {
        var e = new Env(); e.Com.AddRule("Percent", """{"pct":10}""");
        e.Com.AddRule("Fixed", """{"amount":50000}""", scope: "Item", scopeId: e.Massage);
        e.Com.AddRule("Percent", """{"pct":15}""", scope: "Staff", scopeId: e.Lan);
        var a1 = Done(e, At(9), e.Da, e.Lan); Pay(e, a1, out _);        // Lan: Staff 15% trên 450k = 67.500
        var a2 = Done(e, At(11), e.Massage, e.Mai); Pay(e, a2, out _);  // Mai: Item cố định 50.000
        Assert.Equal(67500, e.Com.ForStaff(e.Lan, "2026-12")!.Worker); Assert.Equal(50000, e.Com.ForStaff(e.Mai, "2026-12")!.Worker);
    }

    [Fact] public void HoaHong_BacDoanhSoLoiNhuanVaChiaNguoi()
    {
        var e = new Env();
        e.Com.AddRule("Tiered", """{"tiers":[{"from":0,"pct":8},{"from":800000,"pct":10}]}""");
        var a1 = Done(e, At(9), e.Da, e.Lan); Pay(e, a1, out _);      // doanh số 450k → 8% = 36.000
        var a2 = Done(e, At(11), e.Massage, e.Lan); Pay(e, a2, out _); // doanh số 1.2tr → 10% × 750k = 75.000
        Assert.Equal(36000 + 75000, e.Com.ForStaff(e.Lan, "2026-12")!.Worker);

        var e2 = new Env(); e2.Com.AddRule("Percent", """{"pct":10}""");
        var o = e2.Ord.CreateWalkIn(e2.Ha); e2.Ord.AddServiceLine(o, e2.Massage, new[] { (e2.Lan, 60.0), (e2.Mai, 40.0) });
        Assert.Throws<ArgumentException>(() => e2.Ord.AddServiceLine(o, e2.Massage, new[] { (e2.Lan, 50.0), (e2.Mai, 40.0) }));
        e2.Ord.Pay(o, "TienMat"); Assert.Equal(45000, e2.Com.ForStaff(e2.Lan, "2026-12")!.Worker); Assert.Equal(30000, e2.Com.ForStaff(e2.Mai, "2026-12")!.Worker);

        var e3 = new Env(); var p = e3.Inv.AddProduct("S", "Serum", 520000, cost: 300000); e3.Inv.Receive(p, 3);
        e3.Com.AddRule("ProfitPercent", """{"pct":20}""", "Product", "Seller");
        var o3 = e3.Ord.CreateWalkIn(); e3.Ord.AddProductLine(o3, p, 2, e3.Mai); e3.Ord.Pay(o3, "TienMat");
        Assert.Equal(88000, e3.Com.ForStaff(e3.Mai, "2026-12")!.Seller); // (1.040.000−600.000)×20%
    }

    [Fact] public void HoaHong_ThuongDuTourChiMotLan()
    {
        var e = new Env(); e.Com.AddRule("TourBonus", """{"tours":2,"bonus":500000}""");
        long At2(int h) => Done(e, At(h), e.Da, e.Lan);
        Pay(e, At2(9), out _); Assert.Null(e.Com.ForStaff(e.Lan, "2026-12"));
        Pay(e, At2(11), out _); Assert.Equal(500000, e.Com.ForStaff(e.Lan, "2026-12")!.Bonus);
        Pay(e, At2(13), out _); Assert.Equal(500000, e.Com.ForStaff(e.Lan, "2026-12")!.Bonus);
        Assert.Throws<ArgumentException>(() => e.Com.AddRule("Percent", "{bad"));
    }

    [Fact] public void ThanhToanTuNangHangThe()
    {
        var e = new Env(); e.Mem.IssueCard(e.Ha); var p = e.Inv.AddProduct("T", "Thẻ quà", 3_100_000); e.Inv.Receive(p, 1);
        var o = e.Ord.CreateWalkIn(e.Ha); e.Ord.AddProductLine(o, p, 1, null); e.Ord.Pay(o, "TienMat");
        Assert.Equal("Bạc", e.Mem.TierOf(e.Ha)!.Name);
    }

    [Fact] public void LieuTrinh_BanDungHetBuoiVaHoaHong()
    {
        var e = new Env(); e.Com.AddRule("Percent", """{"pct":10}"""); e.Com.AddRule("Percent", """{"pct":5}""", "Package", "Seller");
        var pk = e.Pkg.Add("Da 3 buổi", e.Da, 3, 1_200_000, 90);
        var o = e.Ord.CreateWalkIn(e.Ha); e.Ord.AddPackageLine(o, pk, e.Mai);
        Assert.Throws<InvalidOperationException>(() => e.Ord.AddPackageLine(e.Ord.CreateWalkIn(), pk, null)); // không khách
        Assert.Empty(e.Pkg.ForCustomer(e.Ha)); e.Ord.Pay(o, "TienMat");               // chưa trả tiền thì chưa có buổi
        var cp = e.Pkg.ForCustomer(e.Ha)[0]; Assert.Equal(3, cp.Remaining);
        Assert.Equal(60000, e.Com.ForStaff(e.Mai, "2026-12")!.Seller);                // 5% × 1.2tr
        for (var i = 0; i < 3; i++)
        {
            var o2 = e.Ord.CreateWalkIn(e.Ha); var l = e.Ord.AddServiceLine(o2, e.Da, new[] { (e.Lan, 100.0) }); e.Ord.UsePackage(l, cp.Id);
            var r = e.Ord.Pay(o2, "TienMat"); Assert.Equal(0, r.Total);
        }
        Assert.Equal(0, e.Pkg.ForCustomer(e.Ha)[0].Remaining); Assert.Equal(135000, e.Com.ForStaff(e.Lan, "2026-12")!.Worker); // 3 × 10% × 450k dù trả bằng gói
        var o3 = e.Ord.CreateWalkIn(e.Ha); var l3 = e.Ord.AddServiceLine(o3, e.Da, new[] { (e.Lan, 100.0) });
        Assert.Throws<InvalidOperationException>(() => e.Ord.UsePackage(l3, cp.Id));  // hết buổi
        Assert.Equal(1_200_000, e.Ord.Revenue(At(0)));                                // doanh thu ghi lúc bán gói
    }

    [Fact] public void LieuTrinh_SaiDichVuSaiKhachHetHan()
    {
        var e = new Env(); var pk = e.Pkg.Add("Da", e.Da, 2, 500000, 30); var o = e.Ord.CreateWalkIn(e.Ha); e.Ord.AddPackageLine(o, pk, null); e.Ord.Pay(o, "TienMat");
        var cp = e.Pkg.ForCustomer(e.Ha)[0];
        var ob = e.Ord.CreateWalkIn(e.Ha); var lm = e.Ord.AddServiceLine(ob, e.Massage, new[] { (e.Mai, 100.0) });
        Assert.Throws<InvalidOperationException>(() => e.Ord.UsePackage(lm, cp.Id)); // sai dịch vụ
        var other = e.Cus.Add("Khác", "0999"); var oc = e.Ord.CreateWalkIn(other); var lc = e.Ord.AddServiceLine(oc, e.Da, new[] { (e.Lan, 100.0) });
        Assert.Throws<InvalidOperationException>(() => e.Ord.UsePackage(lc, cp.Id)); // sai khách
        e.T = e.T.AddDays(31); Assert.Empty(e.Pkg.ForCustomer(e.Ha, true));          // hết hạn
    }

    [Fact] public void BaoCao_TongHopTheoNgayDichVuNhanVien()
    {
        var e = new Env(); e.Com.AddRule("Percent", """{"pct":10}"""); var sp = e.Inv.AddProduct("S", "Serum", 520000, cost: 300000); e.Inv.Receive(sp, 3);
        var a1 = Done(e, At(9), e.Da, e.Lan); var o = e.Ord.CreateFromAppointment(e.Appt, a1); e.Ord.AddProductLine(o, sp, 1, e.Lan); e.Ord.Pay(o, "TienMat");
        var a2 = Done(e, At(11), e.Massage, e.Mai); Pay(e, a2, out _);
        var rp = new ReportService(e.Db); var d = At(0);
        var s = rp.Summarize(d, d);
        Assert.Equal(450000 + 520000 + 750000, s.Revenue); Assert.Equal(2, s.Orders); Assert.Equal(300000, s.ProductCost);
        Assert.Equal(45000 + 75000, s.Commission); Assert.Equal(s.Revenue - 300000 - 120000, s.Profit); Assert.Equal(2, s.Done);
        Assert.Equal("Massage", rp.ByService(d, d)[0].Name); Assert.Single(rp.ByProduct(d, d)); Assert.Equal(1_720_000, rp.Daily(d.AddDays(-1), d)[1].Amount);
        Assert.Equal("Lan", rp.ByStaff(d, d).First(x => x.Name == "Lan").Name); Assert.Equal(970000, rp.ByStaff(d, d).First(x => x.Name == "Lan").Amount);
        Assert.Equal("Hà", rp.TopCustomers(d, d)[0].Name);
    }
}
