# Chạy & triển khai Spa.Server

```bash
# cần .NET 8 SDK (Ubuntu: apt-get install -y dotnet-sdk-8.0)
SPA_DB=data/spa.db SPA_ADMIN_PASSWORD='matkhau-cua-ban' ASPNETCORE_URLS=http://0.0.0.0:5000 dotnet run --project src/Spa.Server -c Release
```
- Lần đầu (CSDL trống) tạo tài khoản `admin` (quản lý). Không đặt `SPA_ADMIN_PASSWORD` thì mật khẩu ngẫu nhiên được in ra log.
- `SPA_SEED=1` nạp dữ liệu demo (KTV `lan`, `mai`, lễ tân `trang`, mật khẩu `demo1234`) — **chỉ để thử, đừng dùng khi chạy thật**.
- Điện thoại mở địa chỉ máy chủ bằng trình duyệt → «Thêm vào màn hình chính» (PWA). 

## Internet (đã chốt ưu tiên)
Server **không tự mã hóa HTTPS**; đặt sau một lớp HTTPS:
- Cách dễ nhất: **Cloudflare Tunnel** (`cloudflared tunnel --url http://localhost:5000`, hoặc tunnel có tên miền riêng) — không cần mở cổng.
- Hoặc VPS + Caddy/Nginx (Let's Encrypt) proxy về cổng 5000.
- PWA (service worker, cài lên màn hình chính) chỉ hoạt động trên HTTPS (trừ localhost).

## Sao lưu
Toàn bộ dữ liệu là 1 file SQLite (`SPA_DB`). Sao lưu an toàn khi đang chạy: `sqlite3 data/spa.db ".backup 'backup.db'"` (cron hằng đêm).

## Phân quyền
| Vai trò | Quyền |
|---|---|
| KTV | Xem/xác nhận/từ chối lịch của mình, bấm Khách đến→Bắt đầu→Hoàn tất, xem hồ sơ khách có lịch với mình (ẩn SĐT), bán thêm SP, xem hoa hồng của mình |
| Lễ tân / Thu ngân | Mọi thao tác quầy: tạo lịch, đổi KTV, khách, thanh toán, sinh nhật |
| Quản lý | Như quầy + báo cáo hoa hồng toàn bộ |

## Đã làm / chưa làm
- Có: đăng nhập, khóa 1 phút sau 5 lần sai, lịch + xác nhận realtime (tự làm mới 20 giây), thông báo trình duyệt khi app đang mở, hàng chờ offline cho thao tác KTV.
- Chưa: **Web Push thật** (nhận thông báo khi đóng app — cần khóa VAPID + đăng ký subscription), màn hình quản lý danh mục (dịch vụ/sản phẩm/nhân viên/quy tắc hoa hồng — hiện thêm qua code/seed), app PC Avalonia, đa chi nhánh trên giao diện.
