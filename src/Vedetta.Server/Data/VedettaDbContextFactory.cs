using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Vedetta.Server.Data;

/// <summary>
/// Usata solo da "dotnet ef" (scripts/migrazione.sh): crea il DbContext senza avviare il server
/// e senza collegarsi al database, che per generare una migrazione non serve.
/// </summary>
public sealed class VedettaDbContextFactory : IDesignTimeDbContextFactory<VedettaDbContext>
{
    public VedettaDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<VedettaDbContext>();
        VedettaDbContext.Configure(options, "Host=localhost;Database=vedetta_design");
        return new VedettaDbContext(options.Options);
    }
}
