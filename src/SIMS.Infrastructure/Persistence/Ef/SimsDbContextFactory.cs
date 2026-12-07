// SIMS.Infrastructure/Persistence/Ef/SimsDbContextFactory.cs
// Design-time factory enabling `dotnet ef migrations add` without booting the web host.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SIMS.Infrastructure.Persistence.Ef;

public class SimsDbContextFactory : IDesignTimeDbContextFactory<SimsDbContext>
{
    public SimsDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SimsDbContext>();
        optionsBuilder.UseSqlite("Data Source=sims_design.db");
        return new SimsDbContext(optionsBuilder.Options);
    }
}
