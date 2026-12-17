using Microsoft.AspNetCore.Mvc;
using OPMS.Services;

namespace OPMS.Controllers;

/// <summary>API JSON duy nhất của demo: GET /api/medicines (đọc công khai, không có API ghi).</summary>
[ApiController]
[Route("api/medicines")]
public class CatalogApiController : ControllerBase
{
    private readonly IDrugService _drugs;
    public CatalogApiController(IDrugService drugs) => _drugs = drugs;

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? q, [FromQuery] int? categoryId)
    {
        var list = await _drugs.SearchAsync(q, categoryId, onlyActive: true);
        return Ok(list.Select(m => new
        {
            m.Id,
            m.Name,
            m.Price,
            Category = m.Category?.Name,
            m.IsPrescription,
            m.OnlineSaleAllowed,
            Available = m.Inventory?.Available ?? 0
        }));
    }
}
