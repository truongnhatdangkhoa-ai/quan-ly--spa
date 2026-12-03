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

## Bản phát hành thử nghiệm
- **Windows** (`SpaManager-win-x64.zip`): giải nén, chạy `SpaManager.exe` → nhập mật khẩu quản trị lần đầu → «Khởi động máy chủ». Điện thoại cùng Wi-Fi mở địa chỉ hiện trong cửa sổ (Windows có thể hỏi cho phép tường lửa — chọn Cho phép mạng riêng). Dữ liệu ở `%LOCALAPPDATA%\SpaManager`.
- **Linux / VPS** (`spa-server-linux-x64.tar.gz`): giải nén, `SPA_ADMIN_PASSWORD=... ./Spa.Server`. Hoặc Docker: `deploy/Dockerfile`.
- Đăng nhập web: `admin` + mật khẩu vừa đặt → tab **Quản lý** để tạo dịch vụ, sản phẩm, nhân viên (kèm tài khoản KTV), phòng, quy tắc hoa hồng, gói, cấp thẻ.

## Thông báo đẩy (Web Push)
Cần HTTPS. Android/Chrome: vào tab **Tôi** → «Bật». iPhone: Chia sẻ → «Thêm vào MH chính», mở từ icon rồi bật (iOS 16.4+). Khóa VAPID tự sinh và lưu trong CSDL. Server cũng tự đẩy nhắc sinh nhật cho quầy lúc 8h và sao lưu mỗi đêm (14 bản gần nhất, thư mục `backups/` cạnh file CSDL).

## Đã kiểm tra / chưa kiểm tra
- Đã chạy thật trên Linux: 25 test lõi; trọn luồng web (đặt lịch, chống trùng, KTV xác nhận, offline, thanh toán, bán gói, báo cáo, quản lý danh mục); ứng dụng Host mở và điều khiển server (trong Xvfb).
- **Chưa thử trên thiết bị thật**: gửi/nhận Web Push thật (đã thử đăng ký và gửi tới endpoint giả không làm hỏng server), bản Windows (.exe), iPhone.
