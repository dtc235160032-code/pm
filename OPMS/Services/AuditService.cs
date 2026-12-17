using OPMS.Data;
using OPMS.Models;

namespace OPMS.Services;

public interface IAuditService
{
    /// <summary>Thêm bản ghi vào DbContext hiện tại (chưa SaveChanges) để cùng giao dịch với nghiệp vụ.</summary>
    void Add(string actor, string action, string detail);
}

public class AuditService : IAuditService
{
    private readonly ApplicationDbContext _db;
    public AuditService(ApplicationDbContext db) => _db = db;

    public void Add(string actor, string action, string detail)
    {
        if (detail.Length > 500) detail = detail[..500];
        _db.AuditLogs.Add(new AuditLog { Actor = actor, Action = action, Detail = detail, At = DateTime.UtcNow });
    }
}
