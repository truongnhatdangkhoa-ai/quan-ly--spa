using Spa.Core.Data; using Spa.Core.Models;
namespace Spa.Core.Services;

public sealed class CatalogService(SpaDb db)
{
    static ServiceItem Map(Microsoft.Data.Sqlite.SqliteDataReader r) => new(r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6) == 1);
    const string Sel = "SELECT id,category_id,name,minutes,price,buffer_minutes,active FROM services";

    public long AddCategory(string name) => db.Insert("INSERT INTO service_categories(name) VALUES($1)", name.Trim());
    public long AddService(string name, int price, int minutes = 60, long? categoryId = null, int bufferMinutes = 10)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Thiếu tên dịch vụ");
        if (price < 0 || minutes <= 0) throw new ArgumentException("Giá / thời lượng không hợp lệ");
        return db.Insert("INSERT INTO services(name,price,minutes,category_id,buffer_minutes) VALUES($1,$2,$3,$4,$5)", name.Trim(), price, minutes, categoryId, bufferMinutes);
    }
    public ServiceItem? Get(long id) => db.Query(Sel + " WHERE id=$1", Map, id).FirstOrDefault();
    public List<ServiceItem> List(bool onlyActive = true) => db.Query(Sel + (onlyActive ? " WHERE active=1" : "") + " ORDER BY name", Map);
    public void Update(long id, string name, int price, int minutes) => db.Exec("UPDATE services SET name=$2,price=$3,minutes=$4 WHERE id=$1", id, name.Trim(), price, minutes);
    public void UpdateFull(long id, string name, int price, int minutes, int buffer, long? categoryId)
    {
        if (string.IsNullOrWhiteSpace(name) || price < 0 || minutes <= 0 || buffer < 0) throw new ArgumentException("Thông tin dịch vụ không hợp lệ");
        db.Exec("UPDATE services SET name=$2,price=$3,minutes=$4,buffer_minutes=$5,category_id=$6 WHERE id=$1", id, name.Trim(), price, minutes, buffer, categoryId);
    }
    public void SetActive(long id, bool a) => db.Exec("UPDATE services SET active=$2 WHERE id=$1", id, a ? 1 : 0);

    /// <summary>Định mức sản phẩm tiêu hao cho 1 lần làm dịch vụ.</summary>
    public void SetRecipe(long serviceId, IEnumerable<(long productId, double qty)> items)
    {
        db.InTx(() => { db.Exec("DELETE FROM service_products WHERE service_id=$1", serviceId);
            foreach (var (p, q) in items) { if (q <= 0) throw new ArgumentException("Định mức phải > 0"); db.Exec("INSERT INTO service_products VALUES($1,$2,$3)", serviceId, p, q); } return 0; });
    }
    public List<(long productId, double qty)> Recipe(long serviceId) => db.Query("SELECT product_id,qty FROM service_products WHERE service_id=$1", r => (r.GetInt64(0), r.GetDouble(1)), serviceId);
    /// <summary>Thời gian chiếm phòng/KTV = thời lượng + thời gian dọn.</summary>
    public int OccupiedMinutes(long serviceId) { var s = Get(serviceId) ?? throw new KeyNotFoundException(); return s.Minutes + s.BufferMinutes; }
}
