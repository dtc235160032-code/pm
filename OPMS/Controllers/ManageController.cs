using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OPMS.Common;
using OPMS.Data;
using OPMS.Services;
using OPMS.ViewModels;

namespace OPMS.Controllers;

/// <summary>Quản lý danh mục thuốc và tồn kho (Nhân viên kho / Admin): thêm, sửa, xóa, tìm kiếm, lọc, nhập kho.</summary>
[Authorize(Roles = $"{Roles.Staff},{Roles.Admin}")]
public class ManageController : AppController
{
    private readonly IDrugService _drugs;
    private readonly IInventoryService _inventory;
    private readonly ApplicationDbContext _db;

    public ManageController(IDrugService drugs, IInventoryService inventory, ApplicationDbContext db)
    {
        _drugs = drugs;
        _inventory = inventory;
        _db = db;
    }

    public async Task<IActionResult> Index(string? q, int? categoryId)
    {
        ViewBag.Categories = await _drugs.GetCategoriesAsync();
        ViewBag.Q = q;
        ViewBag.CategoryId = categoryId;
        return View(await _drugs.SearchAsync(q, categoryId, onlyActive: false));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        ViewBag.Categories = await _drugs.GetCategoriesAsync();
        return View("Form", new MedicineFormVm());
    }

    [HttpPost]
    public async Task<IActionResult> Create(MedicineFormVm vm)
    {
        ViewBag.Categories = await _drugs.GetCategoriesAsync();
        if (!ModelState.IsValid) return View("Form", vm);

        var r = await _drugs.CreateAsync(vm.ToInput(), Actor);
        if (!r.Ok)
        {
            ModelState.AddModelError("", r.Message);
            return View("Form", vm);
        }
        Flash(r);
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var m = await _drugs.GetAsync(id);
        if (m == null) return NotFound();

        ViewBag.Categories = await _drugs.GetCategoriesAsync();
        ViewBag.IsEdit = true;

        return View("Form", new MedicineFormVm
        {
            Id = m.Id,
            Name = m.Name,
            ActiveIngredient = m.ActiveIngredient,
            CategoryId = m.CategoryId,
            Price = m.Price,
            ImageUrl = m.ImageUrl,
            IsPrescription = m.IsPrescription,
            OnlineSaleAllowed = m.OnlineSaleAllowed,
            InitialStock = m.Inventory?.QuantityOnHand ?? 0
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, MedicineFormVm vm)
    {
        ViewBag.Categories = await _drugs.GetCategoriesAsync();
        ViewBag.IsEdit = true;
        if (!ModelState.IsValid) return View("Form", vm);

        var r = await _drugs.UpdateAsync(id, vm.ToInput(), Actor);
        if (!r.Ok)
        {
            ModelState.AddModelError("", r.Message);
            return View("Form", vm);
        }
        Flash(r);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        Flash(await _drugs.DeleteAsync(id, Actor));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Toggle(int id)
    {
        Flash(await _drugs.ToggleActiveAsync(id, Actor));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Receive(int medicineId, int qty)
    {
        Flash(await _inventory.ReceiveAsync(medicineId, qty, Actor));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> AddCategory(string name)
    {
        Flash(await _drugs.AddCategoryAsync(name, Actor));
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Movements()
    {
        var list = await _db.StockMovements.AsNoTracking()
            .OrderByDescending(m => m.Id).Take(100).ToListAsync();
        var names = await _db.Medicines.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.Name);
        ViewBag.Names = names;
        return View(list);
    }
}
