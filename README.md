# Spa Manager

Quản lý spa: lịch hẹn, KTV xác nhận trên điện thoại, đơn hàng/POS, kho, thẻ thành viên, liệu trình, hoa hồng nhiều kiểu, báo cáo.
C# (.NET 8) + SQLite; điện thoại dùng ứng dụng web (PWA), không cần cài.

| Thành phần | Mô tả |
|---|---|
| `src/Spa.Core` | Lõi nghiệp vụ + SQLite (có test: `dotnet test tests/Spa.Core.Tests`) |
| `src/Spa.Server` | API + web (PC & điện thoại) + thông báo đẩy |
| `src/Spa.Host` | Ứng dụng Avalonia chạy máy chủ tại quầy (Windows) |
| `mockup/` | Mockup ban đầu |

- Đề xuất & quyết định: [docs/DE-XUAT.md](docs/DE-XUAT.md) · Chạy / triển khai / test: [docs/TRIEN-KHAI.md](docs/TRIEN-KHAI.md)
- Bản thử nghiệm: trang **Releases** của repo.
