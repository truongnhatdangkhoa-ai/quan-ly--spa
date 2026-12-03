using System.Collections.Concurrent;
using Spa.Core.Data; using Spa.Core.Models; using Spa.Core.Services;

var builder = WebApplication.CreateBuilder(args);
var dbPath = Environment.GetEnvironmentVariable("SPA_DB") ?? "data/spa.db";
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dbPath))!);
var db = new SpaDb(dbPath);
var staffSvc = new StaffService(db); var catalog = new CatalogService(db); var inv = new InventoryService(db);
var customers = new CustomerService(db); var members = new MembershipService(db); var appts = new AppointmentService(db);
var comm = new CommissionService(db); var orders = new OrderService(db, catalog, inv, members, comm); var sessions = new SessionService(db, staffSvc);
Seed.Run(db, staffSvc, catalog, inv, customers, members, appts, comm);

var app = builder.Build();
var gate = new SemaphoreSlim(1, 1); // một kết nối SQLite → xử lý tuần tự
var fails = new ConcurrentDictionary<string, (int n, DateTime until)>();
static bool Desk(Staff s) => s.Role is "QuanLy" or "LeTan" or "ThuNgan";
static bool Boss(Staff s) => s.Role == "QuanLy";
static IResult Err(int code, string msg) => Results.Json(new { error = msg }, statusCode: code);

// Lỗi nghiệp vụ → mã HTTP
app.Use(async (ctx, next) =>
{
    if (!ctx.Request.Path.StartsWithSegments("/api")) { await next(); return; }
    await gate.WaitAsync();
    try { await next(); }
    catch (ConflictException e) { await Write(ctx, 409, e.Message); }
    catch (UnauthorizedAccessException e) { await Write(ctx, 403, e.Message); }
    catch (KeyNotFoundException e) { await Write(ctx, 404, e.Message); }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException or System.Text.Json.JsonException or BadHttpRequestException) { await Write(ctx, 400, e.Message); }
    finally { gate.Release(); }
    static Task Write(HttpContext c, int code, string m) { if (c.Response.HasStarted) return Task.CompletedTask; c.Response.Clear(); c.Response.StatusCode = code; return c.Response.WriteAsJsonAsync(new { error = m }); }
});

Staff? Me(HttpContext c) { var h = c.Request.Headers.Authorization.ToString(); return sessions.Resolve(h.StartsWith("Bearer ") ? h[7..] : null); }
void Get(string path, Func<HttpContext, Staff, object?> f, Func<Staff, bool>? allow = null) =>
    app.MapGet(path, (HttpContext c) => Me(c) is not { } s ? Err(401, "Chưa đăng nhập") : allow != null && !allow(s) ? Err(403, "Không đủ quyền") : Results.Ok(f(c, s)));
void Post<T>(string path, Func<HttpContext, Staff, T, object?> f, Func<Staff, bool>? allow = null) =>
    app.MapPost(path, (HttpContext c, T body) => Me(c) is not { } s ? Err(401, "Chưa đăng nhập") : allow != null && !allow(s) ? Err(403, "Không đủ quyền") : Results.Ok(f(c, s, body)));
static long L(HttpContext c, string k) => long.Parse((string)c.Request.RouteValues[k]!);
static DateTime Day(HttpContext c) => DateTime.TryParse(c.Request.Query["date"], out var d) ? d : DateTime.Today;
string Period(HttpContext c) => (string?)c.Request.Query["period"] is { Length: 7 } p ? p : db.Now().ToString("yyyy-MM");

app.MapGet("/api/health", () => Results.Ok(new { ok = true }));

// ---- đăng nhập
app.MapPost("/api/login", (HttpContext c, LoginReq r) =>
{
    var key = (c.Connection.RemoteIpAddress?.ToString() ?? "?") + "|" + (r.Username ?? "").ToLowerInvariant();
    if (fails.TryGetValue(key, out var f) && f.until > DateTime.UtcNow) return Err(429, "Sai quá nhiều lần, thử lại sau 1 phút");
    var s = staffSvc.Login(r.Username ?? "", r.Password ?? "");
    if (s is null) { fails.AddOrUpdate(key, (1, DateTime.MinValue), (_, o) => (o.n + 1, o.n + 1 >= 5 ? DateTime.UtcNow.AddMinutes(1) : DateTime.MinValue)); return Err(401, "Sai tài khoản hoặc mật khẩu"); }
    fails.TryRemove(key, out _);
    return Results.Ok(new { token = sessions.Create(s.Id), staff = Pub(s) });
});
app.MapPost("/api/logout", (HttpContext c) => { var h = c.Request.Headers.Authorization.ToString(); if (h.StartsWith("Bearer ")) sessions.Revoke(h[7..]); return Results.Ok(); });
static object Pub(Staff s) => new { s.Id, s.Name, s.Role };

Get("/api/me", (c, s) => new { staff = Pub(s), pending = appts.PendingFor(s.Id) });

// ---- KTV
Get("/api/my/appointments", (c, s) => appts.ForStaff(s.Id, Day(c)));
Get("/api/me/commission", (c, s) => comm.ForStaff(s.Id, Period(c)) ?? new CommissionRow(s.Id, s.Name, 0, 0, 0, 0, 0));
Post<EmptyReq>("/api/items/{id}/confirm", (c, s, _) => { appts.Confirm(L(c, "id"), s.Id); return new { ok = true }; });
Post<RejectReq>("/api/items/{id}/reject", (c, s, r) => { appts.Reject(L(c, "id"), s.Id, r.Reason ?? ""); return new { ok = true }; });
Post<StatusReq>("/api/appointments/{id}/status", (c, s, r) =>
{
    var id = L(c, "id"); var a = appts.Get(id) ?? throw new KeyNotFoundException("Không có lịch");
    var mine = a.Items.Any(i => i.StaffId == s.Id);
    if (!Desk(s) && !(mine && r.To is "KhachDen" or "DangLam" or "HoanTat")) throw new UnauthorizedAccessException("Không đủ quyền");
    appts.SetStatus(id, r.To ?? ""); return new { ok = true };
});
Get("/api/customers/{id}", (c, s) =>
{
    var id = L(c, "id"); var cu = customers.Get(id) ?? throw new KeyNotFoundException("Không có khách");
    var today = db.Now().Date;
    if (!Desk(s) && db.Scalar<long>("SELECT COUNT(*) FROM appointment_items i JOIN appointments a ON a.id=i.appointment_id WHERE i.staff_id=$1 AND a.customer_id=$2 AND a.start_at>=$3 AND a.start_at<$4", s.Id, id, today.AddDays(-1).ToString("s"), today.AddDays(2).ToString("s")) == 0)
        throw new UnauthorizedAccessException("Chỉ xem được khách có lịch với bạn");
    var tier = cu.TierId is null ? null : members.Tiers().First(t => t.Id == cu.TierId);
    var bday = cu.Birthday is { } b && b.Month == today.Month && b.Day == today.Day;
    return new { cu.Id, cu.Name, Phone = Desk(s) ? cu.Phone : "", cu.Allergy, cu.SkinNote, cu.Note, cu.CardNo, Tier = tier?.Name, cu.Points, BirthdayToday = bday,
        History = db.Query("SELECT a.start_at,group_concat(sv.name,', '),group_concat(st.name,', ') FROM appointments a JOIN appointment_items i ON i.appointment_id=a.id JOIN services sv ON sv.id=i.service_id JOIN staff st ON st.id=i.staff_id WHERE a.customer_id=$1 AND a.status='HoanTat' GROUP BY a.id ORDER BY a.start_at DESC LIMIT 5",
            r => new { at = r.GetString(0), services = r.GetString(1), staff = r.GetString(2) }, id) };
});
Post<AddProdReq>("/api/orders/{id}/products", (c, s, r) => { orders.AddProductLine(L(c, "id"), r.ProductId, r.Qty <= 0 ? 1 : r.Qty, Desk(s) ? r.SellerId ?? s.Id : s.Id); return orders.Get(L(c, "id")); });
Get("/api/products", (c, s) => inv.List().Where(p => p.Kind == "BanLe").Select(p => new { p.Id, p.Name, p.Price, p.Stock }));

// ---- quầy / quản lý
Get("/api/dashboard", (c, s) =>
{
    var day = db.Now().Date; var today = appts.ByDate(day);
    return new { appointments = today.Count, waitingConfirm = today.Count(a => a.Status is "Moi" or "TuChoi"), revenue = orders.Revenue(day),
        lowStock = inv.LowStock().Select(p => new { p.Name, p.Stock }), expiring = inv.Expiring(30).Select(e => new { e.Product.Name, e.Expiry, e.Qty }),
        birthdaysToday = customers.UpcomingBirthdays(0).Where(b => !b.Contacted).Select(b => b.Customer.Name) };
}, Desk);
Get("/api/appointments", (c, s) => appts.ByDate(Day(c)), Desk);
Post<NewApptReq>("/api/appointments", (c, s, r) => new { id = appts.Create(r.CustomerId, r.Start, (r.Items ?? []).Select(i => (i.ServiceId, i.StaffId)), r.RoomId, r.Source ?? "QuayLeTan", r.Note ?? "", s.Id) }, Desk);
Post<ReassignReq>("/api/items/{id}/reassign", (c, s, r) => { appts.Reassign(L(c, "id"), r.StaffId); return new { ok = true }; }, Desk);
Get("/api/customers", (c, s) => customers.Search((string?)c.Request.Query["q"] ?? ""), Desk);
Post<NewCustomerReq>("/api/customers", (c, s, r) => new { id = customers.Add(r.Name ?? "", r.Phone ?? "", r.Birthday, r.Allergy ?? "", r.SkinNote ?? "") }, Desk);
Post<EmptyReq>("/api/customers/{id}/card", (c, s, _) => new { cardNo = members.IssueCard(L(c, "id")) }, Desk);
Get("/api/services", (c, s) => catalog.List().Select(x => new { x.Id, x.Name, x.Minutes, x.Price }));
Get("/api/staff", (c, s) => staffSvc.List().Select(Pub), Desk);
Get("/api/staff/can-do/{id}", (c, s) => staffSvc.WhoCanDo(L(c, "id")).Select(Pub), Desk);
Get("/api/rooms", (c, s) => appts.Rooms().Select(r => new { r.Id, r.Name }), Desk);
Get("/api/birthdays", (c, s) => customers.UpcomingBirthdays(int.TryParse(c.Request.Query["days"], out var d) ? d : 7)
    .Select(b => new { b.Customer.Id, b.Customer.Name, b.Customer.Phone, Birthday = b.Customer.Birthday, b.DaysLeft, b.Contacted, Tier = b.Customer.TierName }), Desk);
Post<EmptyReq>("/api/birthdays/{id}/contacted", (c, s, _) => new { ok = customers.MarkBirthdayContacted(L(c, "id"), s.Id) }, Desk);
Post<EmptyReq>("/api/appointments/{id}/order", (c, s, _) =>
{
    var a = appts.Get(L(c, "id")) ?? throw new KeyNotFoundException("Không có lịch");
    if (!Desk(s) && !a.Items.Any(i => i.StaffId == s.Id)) throw new UnauthorizedAccessException("Không đủ quyền");
    return orders.Get(orders.CreateFromAppointment(appts, a.Id));
});
Get("/api/orders/{id}", (c, s) => orders.Get(L(c, "id")) ?? throw new KeyNotFoundException("Không có đơn"), Desk);
Post<PayReq>("/api/orders/{id}/pay", (c, s, r) => orders.Pay(L(c, "id"), r.Method ?? "", r.Tip, r.TipStaffId, s.Id), Desk);
Get("/api/commission", (c, s) => comm.Report(Period(c)), Boss);

app.UseDefaultFiles(); app.UseStaticFiles();
app.Run();

record LoginReq(string? Username, string? Password);
record EmptyReq();
record RejectReq(string? Reason);
record StatusReq(string? To);
record AddProdReq(long ProductId, double Qty, long? SellerId);
record ItemReq(long ServiceId, long StaffId);
record NewApptReq(long CustomerId, DateTime Start, List<ItemReq>? Items, long? RoomId, string? Source, string? Note);
record ReassignReq(long StaffId);
record NewCustomerReq(string? Name, string? Phone, DateTime? Birthday, string? Allergy, string? SkinNote);
record PayReq(string? Method, long Tip, long? TipStaffId);

/// <summary>Dữ liệu khởi tạo: luôn có tài khoản quản trị khi CSDL trống; SPA_SEED=1 thêm dữ liệu demo.</summary>
static class Seed
{
    public static void Run(SpaDb db, StaffService st, CatalogService cat, InventoryService inv, CustomerService cu, MembershipService mem, AppointmentService ap, CommissionService com)
    {
        if (db.Scalar<long>("SELECT COUNT(*) FROM staff") > 0) return;
        var pw = Environment.GetEnvironmentVariable("SPA_ADMIN_PASSWORD");
        if (string.IsNullOrEmpty(pw)) { pw = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(9)).Replace('+', 'a').Replace('/', 'b'); Console.WriteLine($"[Spa] Tài khoản quản trị: admin / {pw}  (đặt SPA_ADMIN_PASSWORD để tự chọn)"); }
        st.SetLogin(st.Add("Quản trị", "QuanLy"), "admin", pw);
        if (Environment.GetEnvironmentVariable("SPA_SEED") != "1") return;
        var lan = st.Add("Lan", "KTV"); var mai = st.Add("Mai", "KTV"); var tr = st.Add("Trang", "LeTan");
        st.SetLogin(lan, "lan", "demo1234"); st.SetLogin(mai, "mai", "demo1234"); st.SetLogin(tr, "trang", "demo1234");
        var da = cat.AddService("Chăm sóc da cơ bản", 450000, 60); var ms = cat.AddService("Massage body đá nóng", 750000, 90); var gd = cat.AddService("Gội đầu dưỡng sinh", 250000, 45);
        st.SetServices(lan, new[] { da, gd }); st.SetServices(mai, new[] { ms, gd });
        var sr = inv.AddProduct("SR01", "Serum Vitamin C", 520000, 300000, minStock: 3); inv.Receive(sr, 3, DateTime.Today.AddMonths(8));
        ap.AddRoom("P1"); ap.AddRoom("P2");
        com.AddRule("Percent", """{"pct":10}"""); com.AddRule("Percent", """{"pct":20}""", "Product", "Seller");
        var ha = cu.Add("Nguyễn Thu Hà", "0911000111", DateTime.Today, "Hương liệu mạnh", "Da hỗn hợp, nhạy cảm"); mem.IssueCard(ha); mem.Recalculate(ha, 12_000_000);
        cu.Add("Trần Bích Ngọc", "0911000222", DateTime.Today.AddDays(6).AddYears(-30));
        var t = DateTime.Now.Date.AddHours(Math.Max(DateTime.Now.Hour + 1, 9));
        ap.Create(ha, t, new[] { (da, lan) }, 1);
        Console.WriteLine("[Spa] Đã nạp dữ liệu demo (lan / mai / trang — mật khẩu demo1234).");
    }
}
