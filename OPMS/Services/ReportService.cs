using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Data;
using OPMS.Models;

namespace OPMS.Services;

public class DashboardDto
{
    public int MedicineCount { get; set; }
    public int OrderCount { get; set; }
    public int DeliveredCount { get; set; }
    public decimal CodPaidRevenue { get; set; }
    public Dictionary<string, int> OrdersByStatus { get; set; } = new();
    public List<Inventory> LowStock { get; set; } = new();
}

public interface IReportService
{
    Task<DashboardDto> GetDashboardAsync();
}

public class ReportService : IReportService
{
    private readonly ApplicationDbContext _db;
    public ReportService(ApplicationDbContext db) => _db = db;

    public async Task<DashboardDto> GetDashboardAsync()
    {
        var dto = new DashboardDto
        {
            MedicineCount = await _db.Medicines.CountAsync(m => m.IsActive),
            OrderCount = await _db.Orders.CountAsync(),
            DeliveredCount = await _db.Orders.CountAsync(o => o.Status == OrderStatus.Delivered),
            CodPaidRevenue = await _db.Invoices.Where(i => i.State == InvoiceState.Paid)
                .Select(i => (decimal?)i.Total).SumAsync() ?? 0m
        };
        dto.OrdersByStatus = await _db.Orders.GroupBy(o => o.Status)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        dto.LowStock = await _db.Inventories.AsNoTracking().Include(i => i.Medicine)
            .Where(i => i.QuantityOnHand - i.QuantityReserved <= 5)
            .OrderBy(i => i.QuantityOnHand - i.QuantityReserved).Take(10).ToListAsync();
        return dto;
    }
}
