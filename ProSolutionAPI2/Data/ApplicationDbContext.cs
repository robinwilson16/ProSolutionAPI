using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ProSolutionAPI2.Data
{
    // Use IdentityDbContext to include Identity schema (Users, Roles, Claims, etc.)
    public class ApplicationDbContext : IdentityDbContext<IdentityUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<ProSolutionAPI2.Models.RefreshToken> RefreshTokens { get; set; } = null!;
    }
}
