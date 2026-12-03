using Spa.Core.Data; using Spa.Core.Models;
namespace Spa.Core.Services;

public sealed class InventoryService(SpaDb db)
{
    const string Sel = "SELECT p.id,p.code,p.name,p.kind,p.cost,p.price,p.unit,p.min_stock,p.active,COALESCE((SELECT SUM(qty) FROM product_batches b WHERE b.product_id=p.id),0) FROM products p";
    static Product Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5), r.GetString(6), r.GetDouble(7), r.GetInt32(8) == 1, r.GetDouble(9));

    public long AddProduct(string code, string name, int price, int cost = 0, string kind = "BanLe", string unit = "cái", double minStock = 0)
    {
        if (kind is not ("BanLe" or "TieuHao")) throw new ArgumentException("Loại sản phẩm không hợp lệ");
        return db.Insert("INSERT INTO products(code,name,price,cost,kind,unit,min_stock) VALUES($1,$2,$3,$4,$5,$6,$7)", code.Trim(), name.Trim(), price, cost, kind, unit, minStock);
    }
    public void Update(long id, string name, int price, int cost, double minStock, bool active) =>
        db.Exec("UPDATE products SET name=$2,price=$3,cost=$4,min_stock=$5,active=$6 WHERE id=$1", id, name.Trim(), price, cost, minStock, active ? 1 : 0);
    public Product? Get(long id) => db.Query(Sel + " WHERE p.id=$1", Map, id).FirstOrDefault();
    public List<Product> List() => db.Query(Sel + " WHERE p.active=1 ORDER BY p.name", Map);
    public List<Product> LowStock() => List().Where(p => p.Stock <= p.MinStock).ToList();

    /// <summary>Nhập kho một lô.</summary>
    public long Receive(long productId, double qty, DateTime? expiry = null, string lot = "", long? staffId = null)
    {
        if (qty <= 0) throw new ArgumentException("Số lượng nhập phải > 0");
        return db.InTx(() =>
        {
            var b = db.Insert("INSERT INTO product_batches(product_id,lot,expiry,qty) VALUES($1,$2,$3,$4)", productId, lot, expiry?.ToString("yyyy-MM-dd"), qty);
            db.Exec("INSERT INTO stock_moves(product_id,batch_id,qty,reason,at,staff_id) VALUES($1,$2,$3,'Nhap',$4,$5)", productId, b, qty, db.Now().ToString("s"), staffId);
            return b;
        });
    }

    /// <summary>Xuất kho theo FEFO (lô hết hạn sớm xuất trước), bỏ qua lô đã hết hạn. Báo lỗi nếu không đủ.</summary>
    public void Issue(long productId, double qty, string reason, string refNo = "", long? staffId = null)
    {
        if (qty <= 0) throw new ArgumentException("Số lượng xuất phải > 0");
        db.InTx(() =>
        {
            var today = db.Now().ToString("yyyy-MM-dd");
            var batches = db.Query("SELECT id,qty FROM product_batches WHERE product_id=$1 AND qty>0 AND (expiry IS NULL OR expiry>=$2) ORDER BY expiry IS NULL, expiry, id", r => (r.GetInt64(0), r.GetDouble(1)), productId, today);
            if (batches.Sum(b => b.Item2) + 1e-9 < qty) throw new InvalidOperationException("Không đủ tồn kho (chưa tính lô hết hạn)");
            var left = qty;
            foreach (var (id, have) in batches)
            {
                if (left <= 1e-9) break;
                var take = Math.Min(have, left); left -= take;
                db.Exec("UPDATE product_batches SET qty=qty-$2 WHERE id=$1", id, take);
                db.Exec("INSERT INTO stock_moves(product_id,batch_id,qty,reason,ref,at,staff_id) VALUES($1,$2,$3,$4,$5,$6,$7)", productId, id, -take, reason, refNo, db.Now().ToString("s"), staffId);
            }
            return 0;
        });
    }

    /// <summary>Trừ kho theo định mức của dịch vụ (gọi khi hoàn tất dịch vụ).</summary>
    public void ConsumeForService(CatalogService catalog, long serviceId, string refNo = "", long? staffId = null)
    {
        var recipe = catalog.Recipe(serviceId);
        db.InTx(() => { foreach (var (p, q) in recipe) Issue(p, q, "DichVu", refNo, staffId); return 0; });
    }

    public List<(long BatchId, Product Product, string Lot, DateTime Expiry, double Qty)> Expiring(int withinDays)
    {
        var limit = db.Now().Date.AddDays(withinDays).ToString("yyyy-MM-dd");
        return db.Query("SELECT id,product_id,lot,expiry,qty FROM product_batches WHERE qty>0 AND expiry IS NOT NULL AND expiry<=$1 ORDER BY expiry",
            r => (r.GetInt64(0), r.GetInt64(1), r.GetString(2), DateTime.Parse(r.GetString(3)), r.GetDouble(4)), limit)
            .Select(x => (x.Item1, Get(x.Item2)!, x.Item3, x.Item4, x.Item5)).ToList();
    }
}
