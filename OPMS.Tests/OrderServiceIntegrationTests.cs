using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OPMS.Common;
using OPMS.Data;
using OPMS.Models;
using OPMS.Services;
using Xunit;

namespace OPMS.Tests;

/// <summary>
/// Integration test cần PostgreSQL THẬT. Đặt biến môi trường OPMS_TEST_CONNECTION, ví dụ:
///   Host=localhost;Port=5432;Database=opms_test;Username=postgres;Password=...
/// Tên database BẮT BUỘC bắt đầu bằng "opms_test" để không bao giờ xóa nhầm database demo "opms".
/// Nếu chưa đặt biến, các test này bỏ qua (trả về sớm).
/// </summary>
public class OrderServiceIntegrationTests
{
    private static string? ConnectionString()
    {
        var cs = Environment.GetEnvironmentVariable("OPMS_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(cs)) return null;
        var b = new Npgsql.NpgsqlConnectionStringBuilder(cs);
        if (b.Database == null || !b.Database.StartsWith("opms_test", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("TestDatabaseGuard: tên database phải bắt đầu bằng 'opms_test'.");
        return cs;
    }

    private static async Task<(ServiceProvider sp, int medicineId)> ArrangeAsync(string cs, int stock, bool prescription = false)
    {
        var services = new ServiceCollection();
        services.AddLogging(l => l.SetMinimumLevel(LogLevel.Warning));
        services.AddDbContext<ApplicationDbContext>(o => o.UseNpgsql(cs));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<ApplicationDbContext>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IEligibilityService, EligibilityService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IOrderService, OrderService>();
        var sp = services.BuildServiceProvider();

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var cat = new Category { Name = "Test" };
        db.Categories.Add(cat);
        var med = new Medicine
        {
            Name = "Thuoc test", Category = cat, Price = 1000, IsPrescription = prescription,
            OnlineSaleAllowed = !prescription, Inventory = new Inventory { QuantityOnHand = stock }
        };
        db.Medicines.Add(med);
        await db.SaveChangesAsync();
        return (sp, med.Id);
    }

    private static CheckoutInfo Info => new("Test", "Dia chi", "0900000000");

    [Fact]
    public async Task Fifty_concurrent_orders_for_ten_units_never_oversell()
    {
        var cs = ConnectionString();
        if (cs == null) return;
        var (sp, medId) = await ArrangeAsync(cs, stock: 10);

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(async () =>
        {
            using var scope = sp.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IOrderService>();
            return await svc.PlaceAsync("cust-1", Guid.NewGuid().ToString("N"), new[] { new OrderLine(medId, 1) }, Info);
        })));

        Assert.Equal(10, results.Count(r => r.Ok));
        Assert.Equal(40, results.Count(r => r.Error == ErrorCode.OutOfStock));

        using var check = sp.CreateScope();
        var inv = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Inventories.AsNoTracking().SingleAsync(i => i.MedicineId == medId);
        Assert.Equal(10, inv.QuantityOnHand);
        Assert.Equal(10, inv.QuantityReserved);
        Assert.Equal(0, inv.Available);
    }

    [Fact]
    public async Task Prescription_drug_cannot_be_ordered_and_reserves_nothing()
    {
        var cs = ConnectionString();
        if (cs == null) return;
        var (sp, medId) = await ArrangeAsync(cs, stock: 10, prescription: true);

        using var scope = sp.CreateScope();
        var r = await scope.ServiceProvider.GetRequiredService<IOrderService>()
            .PlaceAsync("cust-1", "k1", new[] { new OrderLine(medId, 1) }, Info);

        Assert.Equal(ErrorCode.NotEligible, r.Error);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, (await db.Inventories.SingleAsync(i => i.MedicineId == medId)).QuantityReserved);
        Assert.Equal(0, await db.Orders.CountAsync());
    }

    [Fact]
    public async Task Same_idempotency_key_returns_same_order()
    {
        var cs = ConnectionString();
        if (cs == null) return;
        var (sp, medId) = await ArrangeAsync(cs, stock: 10);

        using var scope = sp.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var a = await svc.PlaceAsync("cust-1", "same-key", new[] { new OrderLine(medId, 2) }, Info);
        var b = await svc.PlaceAsync("cust-1", "same-key", new[] { new OrderLine(medId, 2) }, Info);

        Assert.True(a.Ok && b.Ok);
        Assert.Equal(a.Data, b.Data);
        var inv = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Inventories.AsNoTracking().SingleAsync(i => i.MedicineId == medId);
        Assert.Equal(2, inv.QuantityReserved); // chỉ giữ 1 lần
    }

    [Fact]
    public async Task Reject_releases_reserved_stock_and_double_review_is_refused()
    {
        var cs = ConnectionString();
        if (cs == null) return;
        var (sp, medId) = await ArrangeAsync(cs, stock: 10);

        using var scope = sp.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<IOrderService>();
        var placed = await svc.PlaceAsync("cust-1", "k-reject", new[] { new OrderLine(medId, 3) }, Info);
        Assert.True(placed.Ok);

        var rejected = await svc.ReviewAsync(placed.Data, approve: false, note: "Sai thông tin", actor: "pharmacist");
        Assert.True(rejected.Ok);
        var again = await svc.ReviewAsync(placed.Data, approve: true, note: null, actor: "pharmacist");
        Assert.Equal(ErrorCode.InvalidState, again.Error);

        var inv = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Inventories.AsNoTracking().SingleAsync(i => i.MedicineId == medId);
        Assert.Equal(0, inv.QuantityReserved);
    }
}
