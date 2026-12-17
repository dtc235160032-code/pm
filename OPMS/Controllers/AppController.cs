using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using OPMS.Common;

namespace OPMS.Controllers;

/// <summary>Lớp cơ sở: tiện ích lấy người dùng hiện tại và hiển thị thông báo (flash message).</summary>
public abstract class AppController : Controller
{
    protected string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    protected string Actor => User.Identity?.Name ?? "anonymous";

    protected void Flash(ServiceResult r)
    {
        if (r.Ok) TempData["ok"] = r.Message;
        else TempData["err"] = r.Message;
    }
}
