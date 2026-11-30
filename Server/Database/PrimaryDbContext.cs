using Microsoft.EntityFrameworkCore;
using Server.Configuration;

namespace Server.Data
{
    public class PrimaryDbContext : AppDbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlServer(ServerConfig.PrimaryConnectionString);
        }
    }
}
