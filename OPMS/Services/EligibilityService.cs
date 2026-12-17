using OPMS.Models;

namespace OPMS.Services;

public record EligibilityResult(bool Allowed, string? Reason);

public interface IEligibilityService
{
    EligibilityResult Check(Medicine medicine);
}

/// <summary>
/// Kiểm tra điều kiện được phép bán trực tuyến. Tách riêng thành service để đổi quy tắc
/// mà không ảnh hưởng OrderService (QAS-7 - khả năng bảo trì).
/// Lưu ý: dược sĩ duyệt đơn KHÔNG thay thế được điều kiện pháp lý này.
/// </summary>
public class EligibilityService : IEligibilityService
{
    public EligibilityResult Check(Medicine m)
    {
        if (!m.IsActive) return new(false, "Thuốc đã ngừng kinh doanh.");
        if (m.IsPrescription) return new(false, "Thuốc kê đơn không được bán lẻ trực tuyến.");
        if (!m.OnlineSaleAllowed) return new(false, "Mặt hàng không thuộc danh mục được bán trực tuyến.");
        return new(true, null);
    }
}
