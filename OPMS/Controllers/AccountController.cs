using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using OPMS.Common;
using OPMS.Models;
using OPMS.ViewModels;

namespace OPMS.Controllers;

public class AccountController : AppController
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;

    public AccountController(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users)
    {
        _signIn = signIn;
        _users = users;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginVm { ReturnUrl = returnUrl });

    [HttpPost]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var result = await _signIn.PasswordSignInAsync(vm.Email, vm.Password, isPersistent: false, lockoutOnFailure: true);
        if (result.Succeeded)
            return !string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)
                ? Redirect(vm.ReturnUrl)
                : RedirectToAction("Index", "Shop");

        // Thông báo chung, không tiết lộ email có tồn tại hay không
        ModelState.AddModelError("", result.IsLockedOut
            ? "Tài khoản tạm khóa 5 phút do đăng nhập sai nhiều lần."
            : "Email hoặc mật khẩu không đúng.");
        return View(vm);
    }

    [HttpGet]
    public IActionResult Register() => View(new RegisterVm());

    [HttpPost]
    public async Task<IActionResult> Register(RegisterVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = new ApplicationUser { UserName = vm.Email, Email = vm.Email, FullName = vm.FullName, EmailConfirmed = true };
        var result = await _users.CreateAsync(user, vm.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(vm);
        }

        // Tự đăng ký luôn là Khách hàng (không cho chọn vai trò từ form)
        await _users.AddToRoleAsync(user, Roles.Customer);
        await _signIn.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Index", "Shop");
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return RedirectToAction("Index", "Shop");
    }

    public IActionResult Denied() => View();
}
