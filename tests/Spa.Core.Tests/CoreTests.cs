using Spa.Core.Data; using Spa.Core.Services;
namespace Spa.Core.Tests;

public class CoreTests
{
    static SpaDb NewDb(DateTime? now = null) { var d = SpaDb.InMemory(); var t = now ?? new DateTime(2026, 12, 3); d.Now = () => t; return d; }

    [Fact] public void Migrate_CoSanChiNhanhVaBonCapThe()
    {
        using var db = NewDb();
        Assert.Equal(1, db.Scalar<long>("SELECT COUNT(*) FROM branches"));
        Assert.Equal(new[] { "Thành viên", "Bạc", "Vàng", "Kim cương" }, new MembershipService(db).Tiers().Select(t => t.Name));
        Assert.Equal(Schema.Steps.Length, db.Scalar<long>("PRAGMA user_version"));
    }

    [Fact] public void Staff_LoginVaVaiTro()
    {
        using var db = NewDb(); var s = new StaffService(db);
        var id = s.Add("Lan", "KTV"); s.SetLogin(id, "Lan", "matkhau1");
        Assert.Equal("Lan", s.Login("LAN", "matkhau1")?.Name);
        Assert.Null(s.Login("lan", "sai"));
        Assert.Throws<ArgumentException>(() => s.Add("X", "BoSS"));
        s.SetActive(id, false); Assert.Null(s.Login("lan", "matkhau1"));
    }

    [Fact] public void Staff_ChiNhungNguoiLamDuocDichVu()
    {
        using var db = NewDb(); var s = new StaffService(db); var c = new CatalogService(db);
        var a = s.Add("Lan", "KTV"); var b = s.Add("Mai", "KTV"); var sv = c.AddService("Da", 450000);
        s.SetServices(a, new[] { sv });
        Assert.Equal(new[] { "Lan" }, s.WhoCanDo(sv).Select(x => x.Name));
        Assert.Equal(70, c.OccupiedMinutes(sv));
        Assert.NotEqual(0, b);
    }

    [Fact] public void Customer_TrungSdtVaChuanHoa()
    {
        using var db = NewDb(); var c = new CustomerService(db);
        c.Add("Hà", "+84 912 345 678");
        Assert.Throws<InvalidOperationException>(() => c.Add("Khác", "0912345678"));
        Assert.Single(c.Search("912345"));
        Assert.Single(c.Search("hà"));
    }

    [Fact] public void Birthday_HomNayBaNgayVaDaLienHe()
    {
        using var db = NewDb(new DateTime(2026, 12, 3)); var c = new CustomerService(db);
        var a = c.Add("A", "0901", new DateTime(1990, 12, 3)); c.Add("B", "0902", new DateTime(1985, 12, 6)); c.Add("C", "0903", new DateTime(1980, 12, 20));
        c.Add("D", "0904", new DateTime(1990, 1, 2)); // đã qua → năm sau, ngoài 7 ngày
        var l = c.UpcomingBirthdays(7);
        Assert.Equal(new[] { "A", "B" }, l.Select(x => x.Customer.Name)); Assert.Equal(0, l[0].DaysLeft);
        Assert.False(l[0].Contacted);
        Assert.True(c.MarkBirthdayContacted(a)); Assert.False(c.MarkBirthdayContacted(a));
        Assert.True(c.UpcomingBirthdays(7)[0].Contacted);
    }

    [Fact] public void Birthday_29Thang2_NamKhongNhuan() =>
        Assert.Equal(new DateTime(2027, 2, 28), CustomerService.NextOccurrence(new DateTime(2000, 2, 29), new DateTime(2026, 12, 3)));

    [Fact] public void Membership_TheCapDoGiamGiaVaDiem()
    {
        using var db = NewDb(); var c = new CustomerService(db); var m = new MembershipService(db);
        var id = c.Add("Hà", "0911"); Assert.Equal("SP-000001", m.IssueCard(id)); Assert.Equal("SP-000001", m.IssueCard(id));
        Assert.Equal("Thành viên", m.TierOf(id)!.Name);
        Assert.Equal("Vàng", m.Recalculate(id, 12_000_000).Name);
        Assert.Equal((900_000L, 95_000L), m.ApplyDiscount(id, 1_000_000, 100_000)); // 10% DV, 5% SP
        Assert.Equal(30, m.EarnPoints(id, 1_000_000)); // 3% → 30 điểm
        Assert.Equal("Thành viên", m.Recalculate(id, 1_000_000).Name); // tự hạ hạng
        Assert.Equal("Bạc", m.NextTier(1_000_000)!.Name);
        Assert.Throws<InvalidOperationException>(() => m.AddPoints(id, -100, "Doi"));
    }

    [Fact] public void Membership_KhachChuaCoTheKhongGiam()
    {
        using var db = NewDb(); var id = new CustomerService(db).Add("X");
        Assert.Equal((500L, 300L), new MembershipService(db).ApplyDiscount(id, 500, 300));
    }

    [Fact] public void Inventory_FefoVaKhongDu()
    {
        using var db = NewDb(); var inv = new InventoryService(db);
        var p = inv.AddProduct("SR01", "Serum", 520000, minStock: 3);
        inv.Receive(p, 2, new DateTime(2027, 6, 1), "L2"); inv.Receive(p, 2, new DateTime(2027, 3, 1), "L1"); inv.Receive(p, 5, new DateTime(2026, 11, 1), "HET");
        Assert.Equal(9, inv.Get(p)!.Stock);
        inv.Issue(p, 3, "BanLe"); // lấy hết L1 (2) rồi 1 từ L2; bỏ qua lô HET
        Assert.Equal(new[] { 1.0, 0.0, 5.0 }, db.Query("SELECT qty FROM product_batches ORDER BY expiry DESC", r => r.GetDouble(0)).ToArray()); // L2 còn 1, L1 hết, lô HẾT HẠN còn nguyên 5
        Assert.Throws<InvalidOperationException>(() => inv.Issue(p, 2, "BanLe")); // còn 1 dùng được
        Assert.Equal(1, db.Scalar<long>("SELECT COUNT(*) FROM product_batches WHERE qty=0"));
    }

    [Fact] public void Inventory_CanhBaoSapHetVaHetHan()
    {
        using var db = NewDb(new DateTime(2026, 12, 3)); var inv = new InventoryService(db);
        var p = inv.AddProduct("DM", "Dầu", 380000, minStock: 3); inv.Receive(p, 2, new DateTime(2026, 12, 20));
        Assert.Single(inv.LowStock()); Assert.Single(inv.Expiring(30)); Assert.Empty(inv.Expiring(5));
    }

    [Fact] public void Dichvu_TruKhoTheoDinhMuc()
    {
        using var db = NewDb(); var inv = new InventoryService(db); var cat = new CatalogService(db);
        var p = inv.AddProduct("SR", "Serum", 0, kind: "TieuHao", unit: "ml"); inv.Receive(p, 10);
        var sv = cat.AddService("Da", 450000); cat.SetRecipe(sv, new[] { (p, 3.0) });
        inv.ConsumeForService(cat, sv, "LH1"); inv.ConsumeForService(cat, sv, "LH2");
        Assert.Equal(4, inv.Get(p)!.Stock);
        Assert.Equal(-3, db.Scalar<double>("SELECT qty FROM stock_moves WHERE ref='LH1'"));
        Assert.Throws<ArgumentException>(() => cat.SetRecipe(sv, new[] { (p, 0.0) }));
    }
}

public class SessionTests
{
    [Fact] public void PhienDangNhap_HetHanVaThuHoi()
    {
        using var db = SpaDb.InMemory(); var t = new DateTime(2026, 12, 3); db.Now = () => t;
        var st = new StaffService(db); var ss = new SessionService(db, st);
        var id = st.Add("Lan", "KTV"); var tok = ss.Create(id);
        Assert.Equal("Lan", ss.Resolve(tok)!.Name); Assert.Null(ss.Resolve("sai")); Assert.Null(ss.Resolve(null));
        Assert.DoesNotContain(tok, db.Query("SELECT token_hash FROM sessions", r => r.GetString(0))); // không lưu token thô
        t = t.AddDays(31); Assert.Null(ss.Resolve(tok));
        t = new DateTime(2026, 12, 3); var t2 = ss.Create(id); ss.Revoke(t2); Assert.Null(ss.Resolve(t2));
        var t3 = ss.Create(id); st.SetActive(id, false); Assert.Null(ss.Resolve(t3));
    }
}
