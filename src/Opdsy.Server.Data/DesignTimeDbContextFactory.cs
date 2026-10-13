using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Opdsy.Server.Data;

internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OpdsyDbContext>
{
    public OpdsyDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<OpdsyDbContext>().UseSqlite("Data Source=:memory:").Options);
}
