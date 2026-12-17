using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Data;
using OPMS.Models;

namespace OPMS.Services;

public record OrderLine(int MedicineId, int Quantity);
public record CheckoutInfo(string ReceiverName, string Address, string Phone);

public interface IOrderService
{
    Task<ServiceResult<int>> PlaceAsync(string customerId, string idempotencyKey,
        IReadOnlyList<OrderLine> lines, CheckoutInfo info);
    Task<ServiceResult> ReviewAsync(int orderId, bool approve, string? note, string actor);
    Task<ServiceResult> CancelAsync(int orderId, string customerId, string actor);
    Task<ServiceResult> AssignAsync(int orderId, string shipperId, string actor);
    /// <param name="action">pickup | deliver | fail</param>
    Task<ServiceResult> ShipmentAsync(int orderId, string shipperId, string action, string actor);
}

/// <summary>Toàn bộ thao tác ghi dữ liệu đơn hàng đi qua đây, mỗi thao tác là 1 giao dịch.</summary>
public class OrderService : IOrderService
{
    private readonly ApplicationDbContext _db;
    private readonly IEligibilityService _elig;
    private readonly IInventoryService _inv;
    private readonly IAuditService _audit;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<OrderService> _log;

    public OrderService(ApplicationDbContext db, IEligibilityService elig, IInventoryService inv,
        IAuditService audit, UserManager<ApplicationUser> users, ILogger<OrderService> log)
    {
        _db = db; _elig = elig; _inv = inv; _audit = audit; _users = users; _log = log;
    }

    // ---------------------------------------------------------------- Đặt hàng + giữ tồn
    public async Task<ServiceResult<int>> PlaceAsync(string customerId, string idempotencyKey,
        IReadOnlyList<OrderLine> lines, CheckoutInfo info)
    {
        // 1) Kiểm tra dữ liệu đầu vào (không tin dữ liệu client)
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100)
            return ServiceResult<int>.Fail(ErrorCode.Validation, "Mã yêu cầu không hợp lệ.");
        if (lines.Count == 0)
            return ServiceResult<int>.Fail(ErrorCode.Validation, "Giỏ hàng đang trống.");
        if (string.IsNullOrWhiteSpace(info.ReceiverName) || string.IsNullOrWhiteSpace(info.Address)
            || string.IsNullOrWhiteSpace(info.Phone))
            return ServiceResult<int>.Fail(ErrorCode.Validation, "Vui lòng nhập đầy đủ thông tin nhận hàng.");

        // Gộp dòng trùng và SẮP XẾP theo MedicineId để mọi giao dịch khóa dòng theo cùng thứ tự (tránh deadlock)
        var merged = lines.GroupBy(l => l.MedicineId)
            .Select(g => new OrderLine(g.Key, g.Sum(x => x.Quantity)))
            .OrderBy(l => l.MedicineId).ToList();
        if (merged.Any(l => l.Quantity < 1 || l.Quantity > 100))
            return ServiceResult<int>.Fail(ErrorCode.Validation, "Số lượng mỗi mặt hàng phải từ 1 đến 100.");

        // 2) Idempotency: cùng key => trả về đơn cũ
        var existing = await FindByKeyAsync(customerId, idempotencyKey);
        if (existing != null)
            return ServiceResult<int>.Success(existing.Value, "Yêu cầu trùng: trả về đơn đã tạo trước đó.");

        // 3) Kiểm tra điều kiện bán (tầng service) - giá lấy từ CSDL, không lấy từ client
        var ids = merged.Select(l => l.MedicineId).ToList();
        var meds = await _db.Medicines.AsNoTracking().Where(m => ids.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id);
        foreach (var l in merged)
        {
            if (!meds.TryGetValue(l.MedicineId, out var m))
                return ServiceResult<int>.Fail(ErrorCode.NotFound, $"Không tìm thấy thuốc mã {l.MedicineId}.");
            var e = _elig.Check(m);
            if (!e.Allowed)
                return ServiceResult<int>.Fail(ErrorCode.NotEligible, $"{m.Name}: {e.Reason}");
        }

        // 4) Giao dịch: giữ tồn từng dòng -> tạo đơn -> ghi biến động + nhật ký -> commit
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            foreach (var l in merged)
            {
                if (!await _inv.TryReserveAsync(l.MedicineId, l.Quantity))
                {
                    await tx.RollbackAsync(); // hoàn tác cả các dòng đã giữ trước đó
                    return ServiceResult<int>.Fail(ErrorCode.OutOfStock,
                        $"Không đủ tồn khả dụng cho \"{meds[l.MedicineId].Name}\".");
                }
            }

            var order = new Order
            {
                CustomerId = customerId,
                IdempotencyKey = idempotencyKey,
                Status = OrderStatus.PendingReview,
                ReceiverName = info.ReceiverName.Trim(),
                Address = info.Address.Trim(),
                Phone = info.Phone.Trim()
            };
            foreach (var l in merged)
            {
                var m = meds[l.MedicineId];
                order.Items.Add(new OrderItem
                {
                    MedicineId = m.Id, MedicineName = m.Name, Quantity = l.Quantity, UnitPrice = m.Price
                });
                order.Reservations.Add(new StockReservation
                {
                    MedicineId = m.Id, Quantity = l.Quantity, Status = ReservationStatus.Active
                });
            }
            _db.Orders.Add(order);
            await _db.SaveChangesAsync(); // có order.Id

            foreach (var l in merged)
                _db.StockMovements.Add(new StockMovement
                {
                    MedicineId = l.MedicineId, OrderId = order.Id, Kind = "Reserve", Quantity = l.Quantity
                });
            _audit.Add(customerId, "Order.Created", $"Order #{order.Id}, {merged.Count} dòng, tổng {order.Total:N0}đ");
            await _db.SaveChangesAsync();

            await tx.CommitAsync();
            return ServiceResult<int>.Success(order.Id, "Đặt hàng thành công, đơn đang chờ dược sĩ duyệt.");
        }
        catch (DbUpdateException ex)
        {
            // Hai request cùng key chạy gần đồng thời: unique index (CustomerId, IdempotencyKey) chặn bản thứ hai.
            await tx.RollbackAsync();
            _db.ChangeTracker.Clear();
            var dup = await FindByKeyAsync(customerId, idempotencyKey);
            if (dup != null)
                return ServiceResult<int>.Success(dup.Value, "Yêu cầu trùng: trả về đơn đã tạo trước đó.");
            _log.LogError(ex, "Lỗi lưu đơn hàng của {Customer}", customerId);
            throw;
        }
    }

    private Task<int?> FindByKeyAsync(string customerId, string key) =>
        _db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.IdempotencyKey == key)
            .Select(o => (int?)o.Id).FirstOrDefaultAsync();

    // ---------------------------------------------------------------- Dược sĩ duyệt / từ chối
    public async Task<ServiceResult> ReviewAsync(int orderId, bool approve, string? note, string actor)
    {
        if (!approve && string.IsNullOrWhiteSpace(note))
            return ServiceResult.Fail(ErrorCode.Validation, "Phải nhập lý do khi từ chối đơn.");

        var order = await _db.Orders.AsNoTracking().Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null) return ServiceResult.Fail(ErrorCode.NotFound, "Không tìm thấy đơn hàng.");

        var newStatus = approve ? OrderStatus.Approved : OrderStatus.Rejected;
        var now = (DateTime?)DateTime.UtcNow;

        await using var tx = await _db.Database.BeginTransactionAsync();

        // Chuyển trạng thái có điều kiện: chỉ 1 người thắng nếu 2 dược sĩ bấm cùng lúc / bấm lặp
        var rows = await _db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.PendingReview)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.Status, newStatus)
                .SetProperty(o => o.ReviewedBy, actor)
                .SetProperty(o => o.ReviewedAt, now)
                .SetProperty(o => o.ReviewNote, note));
        if (rows == 0)
        {
            await tx.RollbackAsync();
            return ServiceResult.Fail(ErrorCode.InvalidState, "Đơn đã được xử lý hoặc không còn ở trạng thái chờ duyệt.");
        }

        if (approve)
            _db.Invoices.Add(new Invoice { OrderId = orderId, Total = order.Total, State = InvoiceState.Unpaid });
        else
            await _inv.ReleaseAsync(orderId);

        _audit.Add(actor, approve ? "Order.Approved" : "Order.Rejected", $"Order #{orderId}. {note}");
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Success(approve ? "Đã duyệt đơn và lập hóa đơn COD." : "Đã từ chối đơn, hàng giữ được hoàn lại kho.");
    }

    // ---------------------------------------------------------------- Khách hủy đơn
    public async Task<ServiceResult> CancelAsync(int orderId, string customerId, string actor)
    {
        var owned = await _db.Orders.AsNoTracking().AnyAsync(o => o.Id == orderId && o.CustomerId == customerId);
        if (!owned) return ServiceResult.Fail(ErrorCode.NotFound, "Không tìm thấy đơn hàng của bạn.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var rows = await _db.Orders
            .Where(o => o.Id == orderId && o.CustomerId == customerId
                        && (o.Status == OrderStatus.PendingReview || o.Status == OrderStatus.Approved))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));
        if (rows == 0)
        {
            await tx.RollbackAsync();
            return ServiceResult.Fail(ErrorCode.InvalidState, "Chỉ hủy được đơn đang chờ duyệt hoặc đã duyệt.");
        }

        await _inv.ReleaseAsync(orderId);
        await _db.Invoices.Where(i => i.OrderId == orderId && i.State == InvoiceState.Unpaid)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.State, InvoiceState.Void));
        _audit.Add(actor, "Order.Cancelled", $"Order #{orderId}");
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Success("Đã hủy đơn, hàng giữ đã trả về kho.");
    }

    // ---------------------------------------------------------------- Nhân viên gán shipper
    public async Task<ServiceResult> AssignAsync(int orderId, string shipperId, string actor)
    {
        var shipper = await _users.FindByIdAsync(shipperId);
        if (shipper == null || !await _users.IsInRoleAsync(shipper, Roles.Shipper))
            return ServiceResult.Fail(ErrorCode.Validation, "Tài khoản được chọn không phải nhân viên giao nhận.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var rows = await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Approved)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Shipping));
        if (rows == 0)
        {
            await tx.RollbackAsync();
            return ServiceResult.Fail(ErrorCode.InvalidState, "Chỉ gán giao nhận cho đơn đã được duyệt.");
        }

        _db.Shipments.Add(new Shipment { OrderId = orderId, ShipperId = shipperId, State = ShipmentState.Assigned });
        _audit.Add(actor, "Shipment.Assigned", $"Order #{orderId} -> {shipper.Email}");
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Success("Đã phân công giao nhận.");
    }

    // ---------------------------------------------------------------- Shipper: nhận hàng / giao / thất bại
    public async Task<ServiceResult> ShipmentAsync(int orderId, string shipperId, string action, string actor)
    {
        var now = DateTime.UtcNow;
        await using var tx = await _db.Database.BeginTransactionAsync();

        switch (action)
        {
            case "pickup":
            {
                var rows = await _db.Shipments
                    .Where(s => s.OrderId == orderId && s.ShipperId == shipperId && s.State == ShipmentState.Assigned)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, ShipmentState.PickedUp)
                                              .SetProperty(x => x.UpdatedAt, now));
                if (rows == 0) return await Abort(tx, "Vận đơn không hợp lệ hoặc đã nhận hàng.");
                await _inv.ConsumeAsync(orderId); // xuất kho: giảm tồn thực + lượng giữ
                _audit.Add(actor, "Shipment.Pickup", $"Order #{orderId}");
                break;
            }
            case "deliver":
            {
                var rows = await _db.Shipments
                    .Where(s => s.OrderId == orderId && s.ShipperId == shipperId && s.State == ShipmentState.PickedUp)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, ShipmentState.Delivered)
                                              .SetProperty(x => x.UpdatedAt, now));
                if (rows == 0) return await Abort(tx, "Chỉ giao thành công được khi đã nhận hàng.");
                await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Shipping)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Delivered));
                await _db.Invoices.Where(i => i.OrderId == orderId && i.State == InvoiceState.Unpaid)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.State, InvoiceState.Paid)); // thu COD
                _audit.Add(actor, "Shipment.Deliver", $"Order #{orderId}");
                break;
            }
            case "fail":
            {
                var rows = await _db.Shipments
                    .Where(s => s.OrderId == orderId && s.ShipperId == shipperId && s.State == ShipmentState.PickedUp)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, ShipmentState.Failed)
                                              .SetProperty(x => x.UpdatedAt, now));
                if (rows == 0) return await Abort(tx, "Chỉ báo thất bại được khi đã nhận hàng.");
                await _db.Orders.Where(o => o.Id == orderId && o.Status == OrderStatus.Shipping)
                    .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Failed));
                await _db.Invoices.Where(i => i.OrderId == orderId && i.State == InvoiceState.Unpaid)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.State, InvoiceState.Void));
                _audit.Add(actor, "Shipment.Failed", $"Order #{orderId}");
                break;
            }
            default:
                await tx.RollbackAsync();
                return ServiceResult.Fail(ErrorCode.Validation, "Thao tác giao nhận không hợp lệ.");
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Success("Đã cập nhật vận đơn.");
    }

    private static async Task<ServiceResult> Abort(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, string msg)
    {
        await tx.RollbackAsync();
        return ServiceResult.Fail(ErrorCode.InvalidState, msg);
    }
}
