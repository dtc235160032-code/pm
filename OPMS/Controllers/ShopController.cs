using Microsoft.AspNetCore.Mvc;
using OPMS.Services;

namespace OPMS.Controllers;

/// <summary>Tra cứu danh mục thuốc công khai (tìm kiếm + lọc theo danh mục).</summary>
public class ShopController : AppController
{
    private readonly IDrugService _drugs;
    public ShopController(IDrugService drugs) => _drugs = drugs;

    public async Task<IActionResult> Index(string? q, int? categoryId)
    {
        ViewBag.Categories = await _drugs.GetCategoriesAsync();
        ViewBag.Q = q;
        ViewBag.CategoryId = categoryId;
        return View(await _drugs.SearchAsync(q, categoryId, onlyActive: true));
    }

    public async Task<IActionResult> Details(int id)
    {
        var m = await _drugs.GetAsync(id);
        if (m == null || !m.IsActive) return NotFound();
        return View(m);
    }

    [Route("Shop/Error"), IgnoreAntiforgeryToken]
    public IActionResult Error(int? code)
    {
        ViewBag.Code = code ?? 500;
        ViewBag.Message = code switch
        {
            404 => "Không tìm thấy trang hoặc dữ liệu bạn yêu cầu.",
            403 => "Bạn không có quyền thực hiện thao tác này.",
            400 => "Yêu cầu không hợp lệ.",
            _ => "Hệ thống gặp sự cố. Dữ liệu chưa bị thay đổi, vui lòng thử lại sau."
        };
        return View();
    }
}
