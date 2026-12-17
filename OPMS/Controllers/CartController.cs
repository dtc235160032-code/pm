using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OPMS.Common;
using OPMS.Services;
using OPMS.ViewModels;

namespace OPMS.Controllers;

[Authorize(Roles = Roles.Customer)]
public class CartController : AppController
{
    private readonly IDrugService _drugs;
    private readonly IOrderService _orders;
    private readonly IEligibilityService _elig;

    public CartController(IDrugService drugs, IOrderService orders, IEligibilityService elig)
    {
        _drugs = drugs;
        _orders = orders;
        _elig = elig;
    }

    public async Task<IActionResult> Index()
    {
        var cart = CartState.Load(HttpContext.Session);
        var vm = new CartVm { CheckoutKey = cart.CheckoutKey };
        foreach (var (id, qty) in cart.Items)
        {
            var m = await _drugs.GetAsync(id);
            if (m != null) vm.Lines.Add(new CartLineVm { Medicine = m, Quantity = qty });
        }
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Add(int medicineId, int qty = 1)
    {
        if (qty < 1 || qty > 100)
        {
            TempData["err"] = "Số lượng phải từ 1 đến 100.";
            return RedirectToAction("Index", "Shop");
        }

        var m = await _drugs.GetAsync(medicineId);
        if (m == null) return NotFound();

        // Chặn ngay khi thêm giỏ (OrderService sẽ kiểm tra lại khi đặt hàng)
        var e = _elig.Check(m);
        if (!e.Allowed)
        {
            TempData["err"] = $"{m.Name}: {e.Reason}";
            return RedirectToAction("Index", "Shop");
        }

        var cart = CartState.Load(HttpContext.Session);
        cart.Items[medicineId] = Math.Min(100, cart.Items.GetValueOrDefault(medicineId) + qty);
        cart.Touch();
        cart.Save(HttpContext.Session);
        TempData["ok"] = $"Đã thêm {m.Name} vào giỏ.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public IActionResult Remove(int medicineId)
    {
        var cart = CartState.Load(HttpContext.Session);
        cart.Items.Remove(medicineId);
        cart.Touch();
        cart.Save(HttpContext.Session);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Checkout(CheckoutVm vm)
    {
        if (!ModelState.IsValid)
        {
            TempData["err"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        var cart = CartState.Load(HttpContext.Session);
        if (cart.Items.Count == 0)
        {
            TempData["err"] = "Giỏ hàng đang trống.";
            return RedirectToAction(nameof(Index));
        }

        var lines = cart.Items.Select(kv => new OrderLine(kv.Key, kv.Value)).ToList();
        var result = await _orders.PlaceAsync(UserId, vm.Key, lines,
            new CheckoutInfo(vm.ReceiverName, vm.Address, vm.Phone));

        if (!result.Ok)
        {
            Flash(result); // giữ nguyên giỏ + key để khách chỉnh số lượng
            return RedirectToAction(nameof(Index));
        }

        CartState.Clear(HttpContext.Session);
        TempData["ok"] = result.Message;
        return RedirectToAction("Details", "Orders", new { id = result.Data });
    }
}
