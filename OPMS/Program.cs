using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OPMS.Data;
using OPMS.Models;
using OPMS.Services;

var builder = WebApplication.CreateBuilder(args);

// Chuỗi kết nối lấy từ appsettings / User Secrets / biến môi trường - không hard-code mật khẩu trong mã nguồn
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Thiếu ConnectionStrings:Default.");

builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseNpgsql(connectionString));

// Xác thực + phân quyền (ASP.NET Core Identity, Cookie, RBAC 5 vai trò)
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireUppercase = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireDigit = true;
        o.Password.RequireNonAlphanumeric = true;
        o.User.RequireUniqueEmail = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/Denied";
    o.Cookie.HttpOnly = true;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
});

// Chống CSRF cho mọi form ghi dữ liệu (POST/PUT/DELETE)
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromHours(2);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
});

// Service Layer (10 dịch vụ nghiệp vụ trong báo cáo; Account/Review/Invoice/Delivery nằm trong OrderService + Identity)
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IEligibilityService, EligibilityService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IDrugService, DrugService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IReportService, ReportService>();

builder.Services.AddHealthChecks(); // GET /health

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await DemoSeeder.SeedAsync(app.Services); // migrate + seed vai trò, tài khoản, thuốc mẫu
}
else
{
    app.UseExceptionHandler("/Shop/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Shop/Error", "?code={0}");
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllerRoute(name: "default", pattern: "{controller=Shop}/{action=Index}/{id?}");

app.Run();
