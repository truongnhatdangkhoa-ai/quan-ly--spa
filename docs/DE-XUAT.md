# Đề xuất dự án: Quản lý Spa (C# + SQLite + điện thoại)

> Bản **đề xuất + mockup** — chưa viết code thật. Xem mockup: mở `mockup/index.html` bằng trình duyệt.

## 1. Mục tiêu
- Một phần mềm quản lý spa: **PC làm quầy lễ tân / backend**, **điện thoại cho nhân viên (KTV) và quản lý**.
- Quản lý: khách hàng, dịch vụ, liệu trình, sản phẩm, kho, đặt lịch, đơn hàng, nhân viên, hoa hồng.
- Theo dõi **nhân viên nào phục vụ khách nào – làm dịch vụ gì – bán sản phẩm gì**; nhân viên nhận lịch và **xác nhận ngay trên điện thoại**.

## 2. Kiến trúc (lấy mẫu từ `kholanh-csharp`)
| Lớp | Công nghệ | Lấy mẫu từ |
|---|---|---|
| `Spa.Core` | .NET 8, SQLite (Microsoft.Data.Sqlite), logic thuần + Service, có unit test | `KhoLanh.Core` |
| `Spa.App` (PC) | Avalonia, giao diện viết bằng code, theme sáng/tối, menu ngang 2 tầng, phân quyền theo module | `KhoLanh.App` |
| `Spa.Server` | Máy chủ không giao diện (Linux/Windows service), kênh mã hóa AES-GCM, LAN + đường hầm Cloudflare | `KhoLanh.Server` |
| `Spa.Web` (điện thoại) | **Ứng dụng web PWA** do `Spa.Server` phục vụ: mở bằng trình duyệt, không cần cài; có thể «Thêm vào màn hình chính». Android + iOS đều dùng được | thay cho `kholanh-csharp-mobile` (Capacitor) |
| Tự cập nhật | GitHub Actions đóng gói 1 file `.exe`, app tự cập nhật | `build.yml`, `AppUpdater` |

**Kết nối PC ↔ điện thoại (đã chốt: ưu tiên Internet):** `Spa.Server` chạy trên VPS/Google Cloud (hoặc máy tại spa + đường hầm Cloudflare), có HTTPS và tên miền riêng; PC và điện thoại cùng gọi API này, đăng nhập bằng tài khoản + phiên/token. Trong LAN vẫn dùng được. PWA có **sổ chờ offline** (IndexedDB) – mất mạng vẫn ghi, có mạng tự gộp. Thông báo đẩy dùng Web Push (Android ổn; iOS cần «Thêm vào màn hình chính», iOS 16.4+).

## 3. Module & dữ liệu
### 3.1 Danh mục (backend)
- **Dịch vụ**: tên, nhóm (Chăm sóc da, Massage, Nail, Gội đầu dưỡng sinh, Triệt lông, Xông hơi…), thời lượng, giá, phòng/giường yêu cầu, sản phẩm tiêu hao (định mức), % hoa hồng.
- **Liệu trình / thẻ**: gói N buổi, thẻ trả trước, hạn dùng, số buổi còn lại.
- **Sản phẩm**: mã, tên, nhóm (bán lẻ / dùng trong liệu trình), giá nhập – giá bán, tồn, hạn sử dụng, lô, cảnh báo sắp hết / sắp hết hạn.
- **Nhân viên**: hồ sơ, vai trò (Lễ tân, KTV, Quản lý, Thu ngân), dịch vụ làm được, ca làm, lương cơ bản, % hoa hồng, tài khoản điện thoại.
- **Phòng/giường**, **Nhà cung cấp**, **Khuyến mãi / voucher**.

### 3.2 Nghiệp vụ
- **Khách hàng (CRM)**: SĐT, ngày sinh, tình trạng da/dị ứng/ghi chú, lịch sử dịch vụ, ảnh trước–sau, hạng thành viên, điểm tích lũy.
- **Thẻ thành viên theo cấp độ**: mỗi khách có số thẻ/QR; cấp độ cấu hình được (mẫu: Thành viên → Bạc → Vàng → Kim cương) theo chi tiêu 12 tháng.

  | Cấp | Chi tiêu từ | Giảm dịch vụ | Giảm sản phẩm | Tích điểm | Quyền lợi |
  |---|---|---|---|---|---|
  | Thành viên | 0 | 0% | 0% | 1% | Quà sinh nhật |
  | Bạc | 3tr | 5% | 3% | 2% | Voucher 100k/quý |
  | Vàng | 10tr | 10% | 5% | 3% | Ưu tiên đặt lịch |
  | Kim cương | 30tr | 15% | 8% | 5% | Phòng VIP + quà |

  Tự nâng/hạ hạng, đổi điểm lấy dịch vụ/voucher, POS tự áp ưu đãi theo cấp, điện thoại KTV thấy cấp của khách. (Các con số là mẫu, chỉnh được ở backend.)
- **Nhắc sinh nhật khách**: bảng "Sinh nhật" (hôm nay / 7 ngày tới / tháng này); nhắc lễ tân 7 ngày trước và đúng ngày (PC + đẩy điện thoại); **không gửi tự động** – app hiện danh sách «cần liên hệ» kèm nút **Gọi / Mở Zalo / Sao chép lời chúc mẫu** để nhân viên chủ động liên hệ, bấm «Đã liên hệ» để ghi nhận; voucher theo cấp thẻ (hạn 30 ngày) tạo sẵn; điện thoại KTV hiện huy hiệu "Hôm nay sinh nhật" ở hồ sơ khách để chúc trực tiếp. Ghi lịch sử đã liên hệ, tránh nhắc trùng.
- **Đặt lịch**: lịch theo ngày/tuần, theo nhân viên & phòng, chống trùng giờ, nhiều dịch vụ trong 1 lịch, nguồn đặt (gọi, Zalo, web, tại quầy), nhắc lịch **trong app** (không gửi Zalo/SMS tự động).
- **Luồng trạng thái lịch**: `Mới → Đã giao KTV → KTV xác nhận / từ chối → Khách đến → Đang làm → Hoàn tất → Thanh toán` (+ Hủy / Không đến).
- **Đơn hàng / POS**: bán dịch vụ + sản phẩm cùng hóa đơn, ghi **nhân viên tư vấn bán** từng dòng, giảm giá, voucher, trừ thẻ/liệu trình, thanh toán tiền mặt/CK/thẻ/QR, in phiếu.
- **Kho**: nhập – xuất – kiểm kê, tự trừ tồn theo định mức dịch vụ, cảnh báo hết/hết hạn.
- **Hoa hồng & lương** – nhiều kiểu tính, gán theo từng dịch vụ / sản phẩm / nhân viên:
  1. **% trên giá** (vd 12% giá dịch vụ);
  2. **Số tiền cố định / lượt** (vd 50.000đ mỗi tour massage);
  3. **Theo bậc doanh số** (vd <10tr: 8%, 10–20tr: 10%, >20tr: 12%);
  4. **Theo tour / số buổi** (vd 100.000đ/tour, hoặc thưởng khi đủ 30 tour/tháng);
  5. **% trên lợi nhuận** (giá bán trừ giá vốn định mức);
  6. **Chia nhiều người** (2 KTV cùng làm theo tỷ lệ; người tư vấn + người làm);
  7. **Thưởng** (tip, bán thẻ/liệu trình, giới thiệu khách) và **trừ** (khách hoàn tiền, làm lại).
  Có bảng quy tắc, ưu tiên: quy tắc riêng nhân viên > riêng dịch vụ > mặc định; chốt kỳ, xuất Excel.
- **Chấm công / ca làm**, nghỉ phép.
- **Báo cáo**: doanh thu theo ngày/dịch vụ/nhân viên, công suất phòng, khách mới–quay lại, tồn kho, lãi gộp.

## 4. App điện thoại cho nhân viên
- Đăng nhập tài khoản riêng; chỉ thấy **lịch của mình**.
- Thông báo lịch mới → **Xác nhận / Từ chối (kèm lý do)**.
- Bấm **Khách đến → Bắt đầu → Hoàn tất**; ghi chú buổi làm, ảnh trước/sau, sản phẩm đã dùng/bán thêm.
- Xem **hồ sơ khách** (dị ứng, sở thích, lần trước làm gì).
- Xem **hoa hồng hôm nay / tháng**, ca làm, xin nghỉ.
- Quản lý xem toàn bộ lịch, doanh thu nhanh.

## 5. Đề xuất theo chuẩn ngành spa
1. **Phiếu tư vấn & cam kết (consent)** trước liệu trình xâm lấn nhẹ; khách ký trên màn hình.
2. **Hồ sơ da / bệnh sử / dị ứng** và cảnh báo khi đặt dịch vụ chống chỉ định.
3. **Buffer dọn phòng** giữa 2 lịch (10–15 phút) và **vệ sinh/khử khuẩn** có checklist.
4. **Liệu trình & thẻ trả trước** có hạn dùng, bảo lưu, chuyển nhượng, cảnh báo sắp hết buổi.
5. **Định mức sản phẩm** cho từng dịch vụ → trừ kho tự động, tính giá vốn thật.
6. **Hoa hồng nhiều cấp**: người làm dịch vụ, người tư vấn, người giới thiệu; chia khi 2 KTV cùng làm.
7. **Hạng thành viên & điểm thưởng**, sinh nhật, voucher, giới thiệu bạn.
8. **Nhắc lịch & chăm sóc sau dịch vụ** (hỏi thăm sau 24h, nhắc tái khám/tái liệu trình).
9. **Đánh giá hài lòng** (1–5 sao) sau mỗi buổi, gắn với nhân viên.
10. **Quản lý lô & hạn dùng mỹ phẩm** (FEFO), thu hồi lô lỗi.
11. **Nhật ký thao tác (audit log)**, phân quyền theo vai trò, sao lưu SQLite tự động hằng ngày.
12. **Bảo mật dữ liệu khách** (mã hóa kênh, ẩn SĐT cho KTV khi không cần, tuân thủ quy định dữ liệu cá nhân).
13. Hóa đơn điện tử / xuất VAT (giai đoạn sau), đa chi nhánh (giai đoạn sau).

## 6. Mô hình dữ liệu SQLite (rút gọn)
`birthday_reminders`, `membership_tiers`, `member_cards`, `point_ledger`, `customers`, `staff`, `services`, `service_categories`, `service_products` (định mức), `products`, `product_batches`, `stock_moves`, `rooms`,
`appointments`, `appointment_items` (dịch vụ + KTV), `orders`, `order_lines` (loại dòng, nhân viên làm, nhân viên bán), `payments`,
`packages`, `customer_packages`, `vouchers`, `commissions`, `shifts`, `reviews`, `audit_log`, `sync_queue`.

## 7. Lộ trình
| Giai đoạn | Nội dung |
|---|---|
| 0 | Duyệt mockup, chốt phạm vi (tài liệu này) |
| 1 | `Spa.Core` + SQLite: danh mục, khách, nhân viên, dịch vụ, sản phẩm + test |
| 2 | Đặt lịch, trạng thái, POS/đơn hàng, thanh toán |
| 3 | `Spa.Server` + app điện thoại: nhận lịch, xác nhận, ghi dịch vụ, thông báo đẩy |
| 4 | Kho, hoa hồng/lương, báo cáo, liệu trình & thẻ |
| 5 | Đánh giá, đa chi nhánh, hóa đơn điện tử (Zalo/SMS tự động chỉ làm khi bạn yêu cầu sau này) |

## 8. Quyết định đã chốt
1. **Cơ sở**: trước mắt 1 cơ sở; mọi bảng có sẵn cột `branch_id` + bảng `branches` (1 dòng mặc định), phân quyền theo chi nhánh → sau này thêm chi nhánh không phải đổi cấu trúc.
2. **Mạng**: ưu tiên Internet (server có HTTPS), LAN vẫn dùng được.
3. **Nhắc lịch/sinh nhật**: nhắc trong app (PC + Web Push), nhân viên chủ động liên hệ khách; không gửi Zalo/SMS tự động.
4. **Hoa hồng**: nhiều kiểu tính (xem mục 3.2).
5. **Điện thoại**: ứng dụng web PWA, không cần cài, không cần lên App Store / CH Play.

## 9. Tiến độ
- [x] Giai đoạn 0: đề xuất + mockup
- [x] Giai đoạn 1 (phần 1): `Spa.Core` + SQLite — schema có `branch_id`, nhân viên (đăng nhập PBKDF2), dịch vụ + định mức, sản phẩm + kho FEFO, khách hàng + nhắc sinh nhật, thẻ thành viên theo cấp (11 test đạt). Chạy: `dotnet test tests/Spa.Core.Tests`.
- [x] Giai đoạn 2: đặt lịch chống trùng (KTV + phòng, có thời gian dọn), luồng xác nhận KTV, POS/đơn hàng, hoa hồng nhiều kiểu (22 test đạt)
- [x] Giai đoạn 3: `Spa.Server` (API + đăng nhập/phân quyền) + web điện thoại PWA — xem `docs/TRIEN-KHAI.md`
- [x] Quản lý danh mục trên web, báo cáo, liệu trình/thẻ trả trước, Web Push, nhật ký thao tác, sao lưu tự động, app quầy Avalonia (`Spa.Host`), workflow phát hành
- [ ] Sau khi test: Web Push trên thiết bị thật, hóa đơn điện tử, đa chi nhánh trên giao diện, màn hình chi tiết lương
