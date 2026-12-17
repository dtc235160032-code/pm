using System.ComponentModel.DataAnnotations;

namespace OPMS.Models;

public class AuditLog
{
    public int Id { get; set; }

    [StringLength(256)] public string Actor { get; set; } = "";
    [StringLength(60)] public string Action { get; set; } = "";
    [StringLength(500)] public string Detail { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
}
