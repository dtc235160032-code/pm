using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using OPMS.Common;

namespace OPMS.Models;

public class Order
{
    public int Id { get; set; }

    [Required]
    public string CustomerId { get; set; } = "";

    [Required, StringLength(100)]
    public string IdempotencyKey { get; set; } = "";

    [StringLength(30)]
    public string Status { get; set; } = OrderStatus.PendingReview;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [StringLength(100)] public string ReceiverName { get; set; } = "";
    [StringLength(300)] public string Address { get; set; } = "";
    [StringLength(20)] public string Phone { get; set; } = "";

    // Thông tin kiểm duyệt của dược sĩ
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    [StringLength(500)] public string? ReviewNote { get; set; }

    public List<OrderItem> Items { get; set; } = new();
    public List<StockReservation> Reservations { get; set; } = new();
    public Invoice? Invoice { get; set; }
    public Shipment? Shipment { get; set; }

    [NotMapped]
    public decimal Total => Items.Sum(i => i.Quantity * i.UnitPrice);
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public int MedicineId { get; set; }
    public Medicine? Medicine { get; set; }

    // Lưu snapshot tại thời điểm đặt
    [StringLength(200)] public string MedicineName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class StockReservation
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int MedicineId { get; set; }
    public int Quantity { get; set; }

    [StringLength(20)]
    public string Status { get; set; } = ReservationStatus.Active;
}

public class StockMovement
{
    public int Id { get; set; }
    public int MedicineId { get; set; }
    public int? OrderId { get; set; }

    /// <summary>Receive | Reserve | Release | Issue</summary>
    [StringLength(20)] public string Kind { get; set; } = "";
    public int Quantity { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Invoice
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public decimal Total { get; set; }

    [StringLength(20)]
    public string State { get; set; } = InvoiceState.Unpaid;
}

public class Shipment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }

    [Required]
    public string ShipperId { get; set; } = "";

    [StringLength(20)]
    public string State { get; set; } = ShipmentState.Assigned;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
