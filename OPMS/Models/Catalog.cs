using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OPMS.Models;

public class Category
{
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    public List<Medicine> Medicines { get; set; } = new();
}

public class Medicine
{

    public int Id { get; set; }

    [Required, StringLength(200)]
    public string Name { get; set; } = "";

    [StringLength(200)]
    public string? ActiveIngredient { get; set; }

    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    public decimal Price { get; set; }
    [StringLength(500)]
    public string? ImageUrl { get; set; }

    /// <summary>Thuốc kê đơn (Rx) - bị chặn bán online.</summary>
    public bool IsPrescription { get; set; }

    /// <summary>Cờ cho phép bán qua kênh trực tuyến.</summary>
    public bool OnlineSaleAllowed { get; set; } = true;

    public bool IsActive { get; set; } = true;

    public Inventory? Inventory { get; set; }

    /// <summary>Quy tắc điều kiện bán (mục 3.3.2): đang hoạt động, được phép online, không kê đơn.</summary>
    [NotMapped]
    public bool CanOrderOnline => IsActive && OnlineSaleAllowed && !IsPrescription;
}

public class Inventory
{
    // Khóa chính đồng thời là khóa ngoại (quan hệ 1-1 với Medicine)
    public int MedicineId { get; set; }
    public Medicine? Medicine { get; set; }

    public int QuantityOnHand { get; set; }
    public int QuantityReserved { get; set; }

    /// <summary>Tồn khả dụng = tồn thực - lượng giữ (không lưu cột riêng).</summary>
    [NotMapped]
    public int Available => QuantityOnHand - QuantityReserved;
}
