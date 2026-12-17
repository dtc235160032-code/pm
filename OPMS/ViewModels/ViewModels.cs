using System.ComponentModel.DataAnnotations;
using OPMS.Models;
using OPMS.Services;

namespace OPMS.ViewModels;

public class LoginVm
{
    [Required(ErrorMessage = "Nhập email"), EmailAddress(ErrorMessage = "Email không hợp lệ")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Nhập mật khẩu"), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public class RegisterVm
{
    [Required(ErrorMessage = "Nhập họ tên"), StringLength(100)]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Nhập email"), EmailAddress(ErrorMessage = "Email không hợp lệ")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Nhập mật khẩu"), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Compare(nameof(Password), ErrorMessage = "Mật khẩu xác nhận không khớp"), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";
}

public class CartLineVm
{
    public Medicine Medicine { get; set; } = null!;
    public int Quantity { get; set; }
    public decimal LineTotal => Medicine.Price * Quantity;
}

public class CartVm
{
    public List<CartLineVm> Lines { get; set; } = new();
    public decimal Total => Lines.Sum(l => l.LineTotal);
    public string CheckoutKey { get; set; } = "";
}

public class CheckoutVm
{
    [Required] public string Key { get; set; } = "";
    [Required(ErrorMessage = "Nhập tên người nhận"), StringLength(100)] public string ReceiverName { get; set; } = "";
    [Required(ErrorMessage = "Nhập địa chỉ"), StringLength(300)] public string Address { get; set; } = "";
    [Required(ErrorMessage = "Nhập số điện thoại"),
     RegularExpression(@"^(0|\+84)\d{9,10}$", ErrorMessage = "Số điện thoại không hợp lệ")]
    public string Phone { get; set; } = "";
}

public class MedicineFormVm
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Nhập tên thuốc"), StringLength(200)]
    public string Name { get; set; } = "";

    [StringLength(200)]
    public string? ActiveIngredient { get; set; }

    [StringLength(500)]
    public string? ImageUrl { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Chọn danh mục")]
    public int CategoryId { get; set; }

    [Range(1, 100000000, ErrorMessage = "Giá phải lớn hơn 0")]
    public decimal Price { get; set; }

    public bool IsPrescription { get; set; }
    public bool OnlineSaleAllowed { get; set; } = true;

    [Range(0, 100000, ErrorMessage = "Tồn ban đầu 0 - 100000")]
    public int InitialStock { get; set; }

    public MedicineInput ToInput() => new(Name, ActiveIngredient, CategoryId, Price,
        IsPrescription, OnlineSaleAllowed, InitialStock, ImageUrl);
}

public class WorkVm
{
    public List<Order> PendingReview { get; set; } = new();
    public List<Order> ToAssign { get; set; } = new();
    public List<Order> MyDeliveries { get; set; } = new();
    public List<ApplicationUser> Shippers { get; set; } = new();
}

public class ConcurrencyResultVm
{
    public int Requests { get; set; }
    public int Stock { get; set; }
    public int Succeeded { get; set; }
    public int OutOfStock { get; set; }
    public int Other { get; set; }
    public int FinalOnHand { get; set; }
    public int FinalReserved { get; set; }
    public int FinalAvailable => FinalOnHand - FinalReserved;
    public long ElapsedMs { get; set; }
    public string MedicineName { get; set; } = "";
}
