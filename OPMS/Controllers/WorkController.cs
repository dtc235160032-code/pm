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

/// <summary>Khu xử lý đơn: Dược sĩ duyệt, Nhân viên gán giao nhận, Shipper giao hàng.</summary>
[Authorize(Roles = $"{Roles.Pharmacist},{Roles.Staff},{Roles.Shipper},{Roles.Admin}")]
public class WorkController : AppController
{
    private readonly ApplicationDbContext _db;
    private readonly IOrderService _orders;
    private readonly UserManager<ApplicationUser> _users;

    public WorkController(ApplicationDbContext db, IOrderService orders, UserManager<ApplicationUser> users)
    {
        _db = db;
        _orders = orders;
        _users = users;
    }

    public async Task<IActionResult> Index()
    {
        var vm = new WorkVm();

        if (User.IsInRole(Roles.Pharmacist))
            vm.PendingReview = await _db.Orders.AsNoTracking().Include(o => o.Items)
                .Where(o => o.Status == OrderStatus.PendingReview)
                .OrderBy(o => o.Id).Take(100).ToListAsync();

        if (User.IsInRole(Roles.Staff) || User.IsInRole(Roles.Admin))
        {
            vm.ToAssign = await _db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.Invoice)
                .Where(o => o.Status == OrderStatus.Approved)
                .OrderBy(o => o.Id).Take(100).ToListAsync();
            vm.Shippers = (await _users.GetUsersInRoleAsync(Roles.Shipper)).ToList();
        }

        if (User.IsInRole(Roles.Shipper))
            // Shipper chỉ thấy vận đơn của chính mình
            vm.MyDeliveries = await _db.Orders.AsNoTracking().Include(o => o.Items)
                .Include(o => o.Invoice).Include(o => o.Shipment)
                .Where(o => o.Shipment != null && o.Shipment.ShipperId == UserId
                            && (o.Shipment.State == ShipmentState.Assigned || o.Shipment.State == ShipmentState.PickedUp))
                .OrderBy(o => o.Id).Take(100).ToListAsync();

        return View(vm);
    }

    [HttpPost, Authorize(Roles = Roles.Pharmacist)]
    public async Task<IActionResult> Review(int id, bool approve, string? note)
    {
        Flash(await _orders.ReviewAsync(id, approve, note, Actor));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, Authorize(Roles = $"{Roles.Staff},{Roles.Admin}")]
    public async Task<IActionResult> Assign(int id, string shipperId)
    {
        Flash(await _orders.AssignAsync(id, shipperId, Actor));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, Authorize(Roles = Roles.Shipper)]
    public async Task<IActionResult> Ship(int id, string action)
    {
        Flash(await _orders.ShipmentAsync(id, UserId, action, Actor));
        return RedirectToAction(nameof(Index));
    }
}
