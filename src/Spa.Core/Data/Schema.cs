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
    };
}
