using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Data;
using OPMS.Models;

namespace OPMS.Services;

public record MedicineInput(string Name, string? ActiveIngredient, int CategoryId, decimal Price,
    bool IsPrescription, bool OnlineSaleAllowed, int InitialStock, string? ImageUrl = null);

public interface IDrugService
{
    Task<List<Medicine>> SearchAsync(string? q, int? categoryId, bool onlyActive, bool onlyOnlineEligible = false);
    Task<Medicine?> GetAsync(int id);
    Task<List<Category>> GetCategoriesAsync();
    Task<ServiceResult> AddCategoryAsync(string name, string actor);
    Task<ServiceResult> CreateAsync(MedicineInput input, string actor);
    Task<ServiceResult> UpdateAsync(int id, MedicineInput input, string actor);
    Task<ServiceResult> ToggleActiveAsync(int id, string actor);
    Task<ServiceResult> DeleteAsync(int id, string actor);
}

public class DrugService : IDrugService
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditService _audit;

    public DrugService(ApplicationDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<List<Medicine>> SearchAsync(string? q, int? categoryId, bool onlyActive, bool onlyOnlineEligible = false)
    {
        var query = _db.Medicines.AsNoTracking().Include(m => m.Category).Include(m => m.Inventory).AsQueryable();
        if (onlyActive) query = query.Where(m => m.IsActive);
        if (onlyOnlineEligible) query = query.Where(m => m.OnlineSaleAllowed && !m.IsPrescription);
        if (categoryId.HasValue) query = query.Where(m => m.CategoryId == categoryId.Value);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = q.Trim().ToLower();
            query = query.Where(m => m.Name.ToLower().Contains(kw)
                                  || (m.ActiveIngredient != null && m.ActiveIngredient.ToLower().Contains(kw)));
        }
        return await query.OrderBy(m => m.Name).Take(200).ToListAsync();
    }

    public Task<Medicine?> GetAsync(int id) =>
        _db.Medicines.Include(m => m.Category).Include(m => m.Inventory).FirstOrDefaultAsync(m => m.Id == id);

    public Task<List<Category>> GetCategoriesAsync() =>
        _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();

    public async Task<ServiceResult> AddCategoryAsync(string name, string actor)
    {
        name = (name ?? "").Trim();
        if (name.Length is < 2 or > 100)
            return ServiceResult.Fail(ErrorCode.Validation, "Tên danh mục phải từ 2 đến 100 ký tự.");
        if (await _db.Categories.AnyAsync(c => c.Name == name))
            return ServiceResult.Fail(ErrorCode.Validation, "Danh mục đã tồn tại.");
        _db.Categories.Add(new Category { Name = name });
        _audit.Add(actor, "Category.Created", name);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã thêm danh mục.");
    }

    private static ServiceResult? Validate(MedicineInput i)
    {
        if (string.IsNullOrWhiteSpace(i.Name) || i.Name.Trim().Length > 200)
            return ServiceResult.Fail(ErrorCode.Validation, "Tên thuốc bắt buộc, tối đa 200 ký tự.");
        if (i.Price <= 0 || i.Price > 100_000_000)
            return ServiceResult.Fail(ErrorCode.Validation, "Giá bán phải lớn hơn 0.");
        if (i.InitialStock < 0)
            return ServiceResult.Fail(ErrorCode.Validation, "Tồn ban đầu không được âm.");
        return null;
    }

    public async Task<ServiceResult> CreateAsync(MedicineInput i, string actor)
    {
        var bad = Validate(i);
        if (bad != null) return bad;
        if (!await _db.Categories.AnyAsync(c => c.Id == i.CategoryId))
            return ServiceResult.Fail(ErrorCode.Validation, "Danh mục không tồn tại.");
        if (await _db.Medicines.AnyAsync(m => m.Name == i.Name.Trim()))
            return ServiceResult.Fail(ErrorCode.Validation, "Tên thuốc đã tồn tại.");

        var m = new Medicine
        {
            Name = i.Name.Trim(),
            ActiveIngredient = i.ActiveIngredient?.Trim(),
            CategoryId = i.CategoryId,
            Price = i.Price,
            ImageUrl = string.IsNullOrWhiteSpace(i.ImageUrl) ? null : i.ImageUrl.Trim(),
            IsPrescription = i.IsPrescription,
            // Thuốc kê đơn không bao giờ được bật bán online
            OnlineSaleAllowed = i.OnlineSaleAllowed && !i.IsPrescription,
            IsActive = true,
            Inventory = new Inventory { QuantityOnHand = i.InitialStock }
        };
        _db.Medicines.Add(m);
        _audit.Add(actor, "Medicine.Created", m.Name);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã thêm thuốc.");
    }

    public async Task<ServiceResult> UpdateAsync(int id, MedicineInput i, string actor)
    {
        var bad = Validate(i);
        if (bad != null) return bad;
        var m = await _db.Medicines.FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return ServiceResult.Fail(ErrorCode.NotFound, "Không tìm thấy thuốc.");
        if (await _db.Medicines.AnyAsync(x => x.Name == i.Name.Trim() && x.Id != id))
            return ServiceResult.Fail(ErrorCode.Validation, "Tên thuốc đã tồn tại.");

        m.Name = i.Name.Trim();
        m.ActiveIngredient = i.ActiveIngredient?.Trim();
        m.CategoryId = i.CategoryId;
        m.Price = i.Price;
        m.ImageUrl = string.IsNullOrWhiteSpace(i.ImageUrl) ? null : i.ImageUrl.Trim();
        m.IsPrescription = i.IsPrescription;
        m.OnlineSaleAllowed = i.OnlineSaleAllowed && !i.IsPrescription;
        _audit.Add(actor, "Medicine.Updated", $"#{id} {m.Name}");
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã cập nhật thuốc.");
    }

    public async Task<ServiceResult> ToggleActiveAsync(int id, string actor)
    {
        var m = await _db.Medicines.Include(x => x.Inventory).FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return ServiceResult.Fail(ErrorCode.NotFound, "Không tìm thấy thuốc.");
        // Không ngừng kinh doanh khi còn hàng đang được giữ cho đơn có hiệu lực
        if (m.IsActive && (m.Inventory?.QuantityReserved ?? 0) > 0)
            return ServiceResult.Fail(ErrorCode.InvalidState, "Thuốc đang được giữ cho đơn hàng, chưa thể ngừng kinh doanh.");
        m.IsActive = !m.IsActive;
        _audit.Add(actor, "Medicine.Toggled", $"#{id} {m.Name} => {(m.IsActive ? "bật" : "tắt")}");
        await _db.SaveChangesAsync();
        return ServiceResult.Success(m.IsActive ? "Đã bật kinh doanh." : "Đã ngừng kinh doanh.");
    }

    public async Task<ServiceResult> DeleteAsync(int id, string actor)
    {
        var m = await _db.Medicines.Include(x => x.Inventory).FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return ServiceResult.Fail(ErrorCode.NotFound, "Không tìm thấy thuốc.");
        if (await _db.OrderItems.AnyAsync(oi => oi.MedicineId == id))
            return ServiceResult.Fail(ErrorCode.InvalidState, "Thuốc đã phát sinh đơn hàng, chỉ có thể ngừng kinh doanh.");
        _db.Medicines.Remove(m);
        _audit.Add(actor, "Medicine.Deleted", $"#{id} {m.Name}");
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã xóa thuốc.");
    }
}
