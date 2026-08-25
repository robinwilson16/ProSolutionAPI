using Microsoft.EntityFrameworkCore;
using ProSolutionAPI2.Interfaces;
using ProSolutionAPI2.Models;

namespace ProSolutionAPI2.Data
{
    public class MISDbContext : DbContext
    {
        public MISDbContext(DbContextOptions<MISDbContext> options)
            : base(options)
        {
        }

        public DbSet<Models.CourseMarketingDataModel> CourseMarketingData { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<CourseMarketingDataModel>().ToView("CourseMarketingData");
        }
    }
}
