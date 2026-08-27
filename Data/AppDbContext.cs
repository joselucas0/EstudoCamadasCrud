using apiCrud.Models;
using Microsoft.EntityFrameworkCore;

namespace apiCrud.Data { 

        public class AppDbContext : DbContext
        {
            public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
            {
            }
            public DbSet<User> Users { get; set; }
        

    }
}
