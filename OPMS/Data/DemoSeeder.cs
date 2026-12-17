using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Models;

namespace OPMS.Data;

/// <summary>Khởi tạo vai trò, tài khoản demo và dữ liệu mẫu. Chỉ thêm bản ghi còn thiếu, không ghi đè.</summary>
public static class DemoSeeder
{
    public static async Task SeedAsync(IServiceProvider sp)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roleMgr = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userMgr = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        // Chưa có migration nào (lần đầu, hoặc đang chạy lệnh Add-Migration của EF tools) thì bỏ qua seed.
        if (!db.Database.GetMigrations().Any())
        {
            scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DemoSeeder")
                .LogWarning("Chưa có migration. Chạy Add-Migration InitialCreate rồi khởi động lại để tạo CSDL và dữ liệu mẫu.");
            return;
        }
        await db.Database.MigrateAsync();

        // 1) Vai trò
        foreach (var r in Roles.All)
            if (!await roleMgr.RoleExistsAsync(r))
                await roleMgr.CreateAsync(new IdentityRole(r));

        // 2) Tài khoản demo: mỗi vai trò một tài khoản riêng
        var pwd = cfg["Seed:Password"] ?? "Demo@12345";
        var accounts = new[]
        {
            ("admin@opms.test", "Quản trị viên", Roles.Admin),
            ("pharmacist@opms.test", "Dược sĩ Demo", Roles.Pharmacist),
            ("staff@opms.test", "Nhân viên kho", Roles.Staff),
            ("shipper@opms.test", "Nhân viên giao nhận", Roles.Shipper),
            ("customer@opms.test", "Khách hàng Demo", Roles.Customer),
        };
        foreach (var (email, name, role) in accounts)
        {
            if (await userMgr.FindByEmailAsync(email) != null) continue;
            var u = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = name };
            var res = await userMgr.CreateAsync(u, pwd);
            if (res.Succeeded) await userMgr.AddToRoleAsync(u, role);
        }

        // 3) Danh mục + thuốc mẫu
        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(
                new Category { Name = "Thuốc không kê đơn (OTC)" },
                new Category { Name = "Thực phẩm chức năng" },
                new Category { Name = "Thuốc kê đơn (Rx)" });
            await db.SaveChangesAsync();
        }
        var otc = await db.Categories.FirstAsync(c => c.Name.StartsWith("Thuốc không kê đơn"));
        var vit = await db.Categories.FirstAsync(c => c.Name.StartsWith("Thực phẩm"));
        var rx = await db.Categories.FirstAsync(c => c.Name.StartsWith("Thuốc kê đơn"));

        var samples = new (string name, int cat, decimal price, bool isRx, bool online, int stock)[]
        {
            ("OTC mẫu A", otc.Id, 25000, false, true, 10),
            ("OTC mẫu B", otc.Id, 42000, false, true, 20),
            ("Rx mẫu C", rx.Id, 35000, true, false, 15),
            ("OPMS VITA 01 - Viên sủi mẫu", vit.Id, 39000, false, true, 35),
            ("OPMS DROP 09 - Chai nhỏ giọt mẫu", otc.Id, 31000, false, true, 0),
            ("OPMS RX 11 - Viên nén mẫu", rx.Id, 89000, true, false, 12),
        };
        foreach (var s in samples)
        {
            if (await db.Medicines.AnyAsync(m => m.Name == s.name)) continue;
            db.Medicines.Add(new Medicine
            {
                Name = s.name, CategoryId = s.cat, Price = s.price,
                IsPrescription = s.isRx, OnlineSaleAllowed = s.online, IsActive = true,
                Inventory = new Inventory { QuantityOnHand = s.stock, QuantityReserved = 0 }
            });
        }
        await db.SaveChangesAsync();
    }
}
