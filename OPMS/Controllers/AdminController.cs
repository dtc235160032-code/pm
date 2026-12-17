using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Data;
using OPMS.Models;
using OPMS.Services;
using OPMS.ViewModels;

namespace OPMS.Controllers;

[Authorize(Roles = Roles.Admin)]
public class AdminController : AppController
{
    private readonly ApplicationDbContext _db;
    private readonly IReportService _report;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditService _audit;
    private readonly IServiceScopeFactory _scopes;
    private readonly IWebHostEnvironment _env;

    public AdminController(ApplicationDbContext db, IReportService report, UserManager<ApplicationUser> users,
        IAuditService audit, IServiceScopeFactory scopes, IWebHostEnvironment env)
    {
        _db = db; _report = report; _users = users; _audit = audit; _scopes = scopes; _env = env;
    }

    public async Task<IActionResult> Index() => View(await _report.GetDashboardAsync());

    public async Task<IActionResult> Users()
    {
        var list = new List<(ApplicationUser User, IList<string> RoleNames)>();
        foreach (var u in await _users.Users.OrderBy(u => u.Email).Take(200).ToListAsync())
            list.Add((u, await _users.GetRolesAsync(u)));
        return View(list);
    }

    [HttpPost]
    public async Task<IActionResult> AddRole(string userId, string role)
    {
        if (!Roles.All.Contains(role))
        {
            TempData["err"] = "Vai trò không hợp lệ.";
            return RedirectToAction(nameof(Users));
        }
        var u = await _users.FindByIdAsync(userId);
        if (u == null)
        {
            TempData["err"] = "Không tìm thấy tài khoản.";
            return RedirectToAction(nameof(Users));
        }
        if (!await _users.IsInRoleAsync(u, role))
        {
            await _users.AddToRoleAsync(u, role);
            _audit.Add(Actor, "User.AddRole", $"{u.Email} + {role}");
            await _db.SaveChangesAsync();
        }
        TempData["ok"] = $"Đã gán vai trò {role} cho {u.Email}.";
        return RedirectToAction(nameof(Users));
    }

    public async Task<IActionResult> AuditLogs(string? q)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var kw = q.Trim();
            query = query.Where(a => a.Action.Contains(kw) || a.Actor.Contains(kw) || a.Detail.Contains(kw));
        }
        ViewBag.Q = q;
        return View(await query.OrderByDescending(a => a.Id).Take(100).ToListAsync());
    }

    // ---- Chạy thử tranh chấp tồn kho (QAS-2): chỉ Development ----
    [HttpGet]
    public IActionResult Concurrency() => _env.IsDevelopment() ? View() : NotFound();

    [HttpPost]
    public async Task<IActionResult> ConcurrencyRun(int requests = 50, int stock = 10)
    {
        if (!_env.IsDevelopment()) return NotFound();
        requests = Math.Clamp(requests, 2, 200);
        stock = Math.Clamp(stock, 1, 1000);

        var cat = await _db.Categories.FirstAsync();
        var med = new Medicine
        {
            Name = $"CONCURRENCY TEST {DateTime.UtcNow:HHmmss}", CategoryId = cat.Id, Price = 1000,
            Inventory = new Inventory { QuantityOnHand = stock }
        };
        _db.Medicines.Add(med);
        await _db.SaveChangesAsync();

        var customerId = UserId;
        var sw = Stopwatch.StartNew();
        // Mỗi request chạy trong scope + DbContext riêng, song song như nhiều khách đặt cùng lúc
        var tasks = Enumerable.Range(0, requests).Select(_ => Task.Run(async () =>
        {
            using var scope = _scopes.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IOrderService>();
            return await svc.PlaceAsync(customerId, Guid.NewGuid().ToString("N"),
                new[] { new OrderLine(med.Id, 1) },
                new CheckoutInfo("Load test", "N/A", "0900000000"));
        })).ToList();
        var results = await Task.WhenAll(tasks);
        sw.Stop();

        _db.ChangeTracker.Clear();
        var inv = await _db.Inventories.AsNoTracking().FirstAsync(i => i.MedicineId == med.Id);

        return View("ConcurrencyResult", new ConcurrencyResultVm
        {
            Requests = requests, Stock = stock, MedicineName = med.Name,
            Succeeded = results.Count(r => r.Ok),
            OutOfStock = results.Count(r => r.Error == ErrorCode.OutOfStock),
            Other = results.Count(r => !r.Ok && r.Error != ErrorCode.OutOfStock),
            FinalOnHand = inv.QuantityOnHand, FinalReserved = inv.QuantityReserved,
            ElapsedMs = sw.ElapsedMilliseconds
        });
    }
}
