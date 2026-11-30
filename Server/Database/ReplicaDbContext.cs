using Microsoft.EntityFrameworkCore;
using Server.Configuration;

namespace Server.Data
{
    public class ReplicaDbContext : AppDbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            optionsBuilder.UseSqlServer(ServerConfig.ReplicaConnectionString);
        }
    }
}
