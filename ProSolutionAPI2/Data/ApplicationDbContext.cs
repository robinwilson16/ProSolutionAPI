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
        public DbSet<ProSolutionAPI2.Models.AccessToken> AccessTokens { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // Configure AccessToken schema: limit Jti length so it can be indexed and index it
            builder.Entity<ProSolutionAPI2.Models.AccessToken>(b =>
            {
                b.Property(p => p.Jti).HasMaxLength(450).IsRequired();
                b.Property(p => p.UserId).HasMaxLength(450).IsRequired();
                b.HasIndex(p => p.Jti).HasDatabaseName("IX_AccessTokens_Jti").IsUnique();
            });
        }
    }
}
