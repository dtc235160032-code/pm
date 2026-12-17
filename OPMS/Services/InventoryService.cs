using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Data;
using OPMS.Models;

namespace OPMS.Services;

public interface IInventoryService
{
    /// <summary>Giữ hàng bằng UPDATE có điều kiện. True nếu giữ thành công.</summary>
    Task<bool> TryReserveAsync(int medicineId, int qty);

    /// <summary>Giải phóng mọi reservation Active của đơn (chưa SaveChanges).</summary>
    Task ReleaseAsync(int orderId);

    /// <summary>Xuất kho khi shipper nhận hàng: giảm tồn thực và lượng giữ (chưa SaveChanges).</summary>
    Task ConsumeAsync(int orderId);

    Task<ServiceResult> ReceiveAsync(int medicineId, int qty, string actor);
}

public class InventoryService : IInventoryService
{
    private readonly ApplicationDbContext _db;
    private readonly IAuditService _audit;

    public InventoryService(ApplicationDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<bool> TryReserveAsync(int medicineId, int qty)
    {
        // Điều kiện nằm TRONG câu UPDATE: PostgreSQL khóa dòng và đánh giá lại điều kiện,
        // nên hai giao dịch đồng thời không thể cùng giữ vượt số khả dụng.
        var rows = await _db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE ""Inventories""
            SET ""QuantityReserved"" = ""QuantityReserved"" + {qty}
            WHERE ""MedicineId"" = {medicineId}
              AND ""QuantityOnHand"" - ""QuantityReserved"" >= {qty}
              AND EXISTS (SELECT 1 FROM ""Medicines"" m
                          WHERE m.""Id"" = {medicineId}
                            AND m.""IsActive"" AND m.""OnlineSaleAllowed"" AND NOT m.""IsPrescription"")");
        return rows == 1;
    }

    public async Task ReleaseAsync(int orderId)
    {
        var active = await _db.StockReservations
            .Where(r => r.OrderId == orderId && r.Status == ReservationStatus.Active)
            .ToListAsync();

        foreach (var r in active)
        {
            var rows = await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE ""Inventories""
                SET ""QuantityReserved"" = ""QuantityReserved"" - {r.Quantity}
                WHERE ""MedicineId"" = {r.MedicineId} AND ""QuantityReserved"" >= {r.Quantity}");
            if (rows != 1)
                throw new InvalidOperationException($"Dữ liệu giữ hàng không nhất quán (thuốc {r.MedicineId}, đơn {orderId}).");

            r.Status = ReservationStatus.Released;
            _db.StockMovements.Add(new StockMovement
            {
                MedicineId = r.MedicineId, OrderId = orderId, Kind = "Release", Quantity = r.Quantity
            });
        }
    }

    public async Task ConsumeAsync(int orderId)
    {
        var active = await _db.StockReservations
            .Where(r => r.OrderId == orderId && r.Status == ReservationStatus.Active)
            .ToListAsync();

        foreach (var r in active)
        {
            var rows = await _db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE ""Inventories""
                SET ""QuantityOnHand"" = ""QuantityOnHand"" - {r.Quantity},
                    ""QuantityReserved"" = ""QuantityReserved"" - {r.Quantity}
                WHERE ""MedicineId"" = {r.MedicineId}
                  AND ""QuantityReserved"" >= {r.Quantity} AND ""QuantityOnHand"" >= {r.Quantity}");
            if (rows != 1)
                throw new InvalidOperationException($"Không thể xuất kho (thuốc {r.MedicineId}, đơn {orderId}).");

            r.Status = ReservationStatus.Consumed;
            _db.StockMovements.Add(new StockMovement
            {
                MedicineId = r.MedicineId, OrderId = orderId, Kind = "Issue", Quantity = r.Quantity
            });
        }
    }

    public async Task<ServiceResult> ReceiveAsync(int medicineId, int qty, string actor)
    {
        if (qty < 1 || qty > 100000)
            return ServiceResult.Fail(ErrorCode.Validation, "Số lượng nhập phải từ 1 đến 100.000.");

        var med = await _db.Medicines.AsNoTracking().FirstOrDefaultAsync(m => m.Id == medicineId);
        if (med == null) return ServiceResult.Fail(ErrorCode.NotFound, "Không tìm thấy thuốc.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var rows = await _db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE ""Inventories"" SET ""QuantityOnHand"" = ""QuantityOnHand"" + {qty}
            WHERE ""MedicineId"" = {medicineId}");
        if (rows != 1)
        {
            await tx.RollbackAsync();
            return ServiceResult.Fail(ErrorCode.NotFound, "Thuốc chưa có bản ghi tồn kho.");
        }

        _db.StockMovements.Add(new StockMovement { MedicineId = medicineId, Kind = "Receive", Quantity = qty });
        _audit.Add(actor, "Inventory.Received", $"{med.Name} +{qty}");
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Success($"Đã nhập {qty} đơn vị {med.Name}.");
    }
}
