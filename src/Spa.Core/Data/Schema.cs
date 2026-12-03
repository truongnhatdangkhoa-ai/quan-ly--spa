namespace Spa.Core.Data;

/// <summary>Các bước nâng cấp cấu trúc CSDL, đánh số theo PRAGMA user_version. Chỉ THÊM bước mới ở cuối, không sửa bước cũ.</summary>
public static class Schema
{
    public static readonly string[] Steps =
    {
        // 1: nền tảng + danh mục + khách + thẻ thành viên + kho
        """
        CREATE TABLE branches(id INTEGER PRIMARY KEY, name TEXT NOT NULL, address TEXT NOT NULL DEFAULT '', active INTEGER NOT NULL DEFAULT 1);
        INSERT INTO branches(id,name) VALUES(1,'Cơ sở 1');

        CREATE TABLE staff(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1 REFERENCES branches(id),
          name TEXT NOT NULL, phone TEXT NOT NULL DEFAULT '', role TEXT NOT NULL DEFAULT 'KTV', -- LeTan|KTV|QuanLy|ThuNgan
          username TEXT UNIQUE, password_hash TEXT, base_salary INTEGER NOT NULL DEFAULT 0, active INTEGER NOT NULL DEFAULT 1);

        CREATE TABLE service_categories(id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, sort INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE services(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1,
          category_id INTEGER REFERENCES service_categories(id), name TEXT NOT NULL, minutes INTEGER NOT NULL DEFAULT 60,
          price INTEGER NOT NULL, buffer_minutes INTEGER NOT NULL DEFAULT 10, active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE staff_services(staff_id INTEGER NOT NULL REFERENCES staff(id), service_id INTEGER NOT NULL REFERENCES services(id), PRIMARY KEY(staff_id,service_id));

        CREATE TABLE products(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, code TEXT NOT NULL UNIQUE, name TEXT NOT NULL,
          kind TEXT NOT NULL DEFAULT 'BanLe', -- BanLe|TieuHao
          cost INTEGER NOT NULL DEFAULT 0, price INTEGER NOT NULL DEFAULT 0, unit TEXT NOT NULL DEFAULT 'cái',
          min_stock REAL NOT NULL DEFAULT 0, active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE product_batches(id INTEGER PRIMARY KEY, product_id INTEGER NOT NULL REFERENCES products(id), lot TEXT NOT NULL DEFAULT '',
          expiry TEXT, qty REAL NOT NULL DEFAULT 0);
        CREATE TABLE stock_moves(id INTEGER PRIMARY KEY, product_id INTEGER NOT NULL REFERENCES products(id), batch_id INTEGER REFERENCES product_batches(id),
          qty REAL NOT NULL, reason TEXT NOT NULL, ref TEXT NOT NULL DEFAULT '', at TEXT NOT NULL, staff_id INTEGER REFERENCES staff(id));
        CREATE TABLE service_products(service_id INTEGER NOT NULL REFERENCES services(id), product_id INTEGER NOT NULL REFERENCES products(id), qty REAL NOT NULL, PRIMARY KEY(service_id,product_id));

        CREATE TABLE membership_tiers(id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, min_spend INTEGER NOT NULL UNIQUE,
          service_discount_pct REAL NOT NULL DEFAULT 0, product_discount_pct REAL NOT NULL DEFAULT 0, point_rate_pct REAL NOT NULL DEFAULT 0, perks TEXT NOT NULL DEFAULT '', color TEXT NOT NULL DEFAULT '#b8a9b3');
        INSERT INTO membership_tiers(name,min_spend,service_discount_pct,product_discount_pct,point_rate_pct,perks,color) VALUES
          ('Thành viên',0,0,0,1,'Quà sinh nhật','#b8a9b3'),('Bạc',3000000,5,3,2,'Voucher 100k/quý','#9aa5b1'),
          ('Vàng',10000000,10,5,3,'Ưu tiên đặt lịch','#d4a017'),('Kim cương',30000000,15,8,5,'Phòng VIP + quà','#5b4bc4');

        CREATE TABLE customers(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, name TEXT NOT NULL, phone TEXT NOT NULL DEFAULT '',
          birthday TEXT, -- yyyy-MM-dd
          skin_note TEXT NOT NULL DEFAULT '', allergy TEXT NOT NULL DEFAULT '', note TEXT NOT NULL DEFAULT '',
          card_no TEXT UNIQUE, tier_id INTEGER REFERENCES membership_tiers(id), points INTEGER NOT NULL DEFAULT 0, created_at TEXT NOT NULL);
        CREATE INDEX ix_customers_phone ON customers(phone);
        CREATE TABLE point_ledger(id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), delta INTEGER NOT NULL, reason TEXT NOT NULL, at TEXT NOT NULL);
        CREATE TABLE contact_log(id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), kind TEXT NOT NULL, -- SinhNhat|NhacLich|Khac
          year INTEGER NOT NULL, staff_id INTEGER REFERENCES staff(id), at TEXT NOT NULL, note TEXT NOT NULL DEFAULT '');
        CREATE UNIQUE INDEX ux_contact_birthday ON contact_log(customer_id,kind,year) WHERE kind='SinhNhat';
        """,
        // 2: phòng, lịch hẹn, đơn hàng, hoa hồng
        """
        CREATE TABLE rooms(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, name TEXT NOT NULL UNIQUE, active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE appointments(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, customer_id INTEGER NOT NULL REFERENCES customers(id),
          room_id INTEGER REFERENCES rooms(id), start_at TEXT NOT NULL, end_at TEXT NOT NULL, occ_end TEXT NOT NULL,
          status TEXT NOT NULL DEFAULT 'Moi', -- Moi|XacNhan|TuChoi|KhachDen|DangLam|HoanTat|Huy|KhongDen
          source TEXT NOT NULL DEFAULT 'QuayLeTan', note TEXT NOT NULL DEFAULT '', created_by INTEGER REFERENCES staff(id), created_at TEXT NOT NULL);
        CREATE INDEX ix_appt_start ON appointments(start_at);
        CREATE TABLE appointment_items(id INTEGER PRIMARY KEY, appointment_id INTEGER NOT NULL REFERENCES appointments(id), service_id INTEGER NOT NULL REFERENCES services(id),
          staff_id INTEGER NOT NULL REFERENCES staff(id), start_at TEXT NOT NULL, end_at TEXT NOT NULL, occ_end TEXT NOT NULL, price INTEGER NOT NULL,
          status TEXT NOT NULL DEFAULT 'Moi', -- Moi|XacNhan|TuChoi
          reject_reason TEXT NOT NULL DEFAULT '');
        CREATE INDEX ix_item_staff ON appointment_items(staff_id,start_at);

        CREATE TABLE orders(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, customer_id INTEGER REFERENCES customers(id), appointment_id INTEGER UNIQUE REFERENCES appointments(id),
          status TEXT NOT NULL DEFAULT 'Open', -- Open|Paid
          created_at TEXT NOT NULL, paid_at TEXT, method TEXT, subtotal INTEGER NOT NULL DEFAULT 0, total INTEGER NOT NULL DEFAULT 0, tip INTEGER NOT NULL DEFAULT 0, tip_staff_id INTEGER REFERENCES staff(id));
        CREATE TABLE order_lines(id INTEGER PRIMARY KEY, order_id INTEGER NOT NULL REFERENCES orders(id), kind TEXT NOT NULL, -- Service|Product
          ref_id INTEGER NOT NULL, name TEXT NOT NULL, qty REAL NOT NULL DEFAULT 1, unit_price INTEGER NOT NULL, amount INTEGER NOT NULL DEFAULT 0, seller_staff_id INTEGER REFERENCES staff(id));
        CREATE TABLE order_line_workers(line_id INTEGER NOT NULL REFERENCES order_lines(id), staff_id INTEGER NOT NULL REFERENCES staff(id), share_pct REAL NOT NULL DEFAULT 100, PRIMARY KEY(line_id,staff_id));

        CREATE TABLE commission_rules(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, name TEXT NOT NULL DEFAULT '',
          scope TEXT NOT NULL, scope_id INTEGER, -- Default|Item|Staff
          line_kind TEXT NOT NULL, role TEXT NOT NULL, -- Service|Product ; Worker|Seller
          kind TEXT NOT NULL, params TEXT NOT NULL, -- Percent|Fixed|ProfitPercent|Tiered|TourBonus
          active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE commissions(id INTEGER PRIMARY KEY, order_id INTEGER NOT NULL REFERENCES orders(id), line_id INTEGER REFERENCES order_lines(id),
          staff_id INTEGER NOT NULL REFERENCES staff(id), kind TEXT NOT NULL, -- Worker|Seller|Bonus|Tip
          amount INTEGER NOT NULL, rule_id INTEGER, period TEXT NOT NULL, note TEXT NOT NULL DEFAULT '');
        CREATE INDEX ix_comm_period ON commissions(period,staff_id);
        """,

        // 3: phiên đăng nhập (lưu băm SHA-256 của token)
        """
        CREATE TABLE sessions(token_hash TEXT PRIMARY KEY, staff_id INTEGER NOT NULL REFERENCES staff(id), created_at TEXT NOT NULL, expires_at TEXT NOT NULL);
        """,

        // 4: liệu trình / thẻ trả trước, nhật ký thao tác, cài đặt, đăng ký thông báo đẩy
        """
        CREATE TABLE packages(id INTEGER PRIMARY KEY, branch_id INTEGER NOT NULL DEFAULT 1, name TEXT NOT NULL, service_id INTEGER NOT NULL REFERENCES services(id),
          sessions INTEGER NOT NULL, price INTEGER NOT NULL, valid_days INTEGER NOT NULL DEFAULT 365, active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE customer_packages(id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), package_id INTEGER NOT NULL REFERENCES packages(id),
          service_id INTEGER NOT NULL, remaining INTEGER NOT NULL, expires_at TEXT NOT NULL, price_paid INTEGER NOT NULL, order_id INTEGER, created_at TEXT NOT NULL);
        CREATE TABLE package_uses(id INTEGER PRIMARY KEY, customer_package_id INTEGER NOT NULL REFERENCES customer_packages(id), order_id INTEGER NOT NULL, at TEXT NOT NULL);
        ALTER TABLE order_lines ADD COLUMN package_use_id INTEGER;
        ALTER TABLE order_lines ADD COLUMN comm_base INTEGER;
        CREATE TABLE audit_log(id INTEGER PRIMARY KEY, at TEXT NOT NULL, staff_id INTEGER, action TEXT NOT NULL, detail TEXT NOT NULL DEFAULT '');
        CREATE TABLE kv(key TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE push_subs(endpoint TEXT PRIMARY KEY, staff_id INTEGER NOT NULL REFERENCES staff(id), p256dh TEXT NOT NULL, auth TEXT NOT NULL, created_at TEXT NOT NULL);
        """,
    };
}