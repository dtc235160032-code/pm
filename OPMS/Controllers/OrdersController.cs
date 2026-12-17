using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using OPMS.Common;
using OPMS.Data;
using OPMS.Services;

namespace OPMS.Controllers;

[Authorize(Roles = Roles.Customer)]
public class OrdersController : AppController
{
    private readonly ApplicationDbContext _db;
    private readonly IOrderService _orders;

    public OrdersController(ApplicationDbContext db, IOrderService orders)
    {
        _db = db;
        _orders = orders;
    }

    public async Task<IActionResult> Index(string? status)
    {
        var q = _db.Orders.AsNoTracking().Include(o => o.Items).Where(o => o.CustomerId == UserId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(o => o.Status == status);
        ViewBag.Status = status;
        return View(await q.OrderByDescending(o => o.Id).Take(100).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        // Luôn lọc theo CustomerId: khách không xem được đơn của người khác dù đoán URL
        var order = await _db.Orders.AsNoTracking()
            .Include(o => o.Items).Include(o => o.Invoice).Include(o => o.Shipment)
            .FirstOrDefaultAsync(o => o.Id == id && o.CustomerId == UserId);
        return order == null ? NotFound() : View(order);
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id)
    {
        Flash(await _orders.CancelAsync(id, UserId, Actor));
        return RedirectToAction(nameof(Details), new { id });
    }
}
