using Microsoft.EntityFrameworkCore;
using ProSolutionAPI2.Models;

namespace ProSolutionAPI2.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; } = null!;
    }
}
