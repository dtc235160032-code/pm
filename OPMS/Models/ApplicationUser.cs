using Microsoft.AspNetCore.Identity;

namespace OPMS.Models;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = "";
}
