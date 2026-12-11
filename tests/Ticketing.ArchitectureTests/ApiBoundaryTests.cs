namespace Ticketing.ArchitectureTests;

/// <summary>
/// The Api calls handlers and registers Infrastructure in DI, nothing more: it never touches the database
/// itself.
/// </summary>
public sealed class ApiBoundaryTests
{
    [Fact]
    public void Api_never_touches_the_database_directly() =>
        Layers.TypesOf(Layers.Api).Should()
            .NotHaveDependencyOnAny(
                "Ticketing.Infrastructure.Persistence",
                "Ticketing.Application.Abstractions.IAppDbContext",
                "Microsoft.EntityFrameworkCore",
                "Npgsql")
            .ShouldPass("The Api reads and writes through Application handlers, never AppDbContext or IAppDbContext (Section 4).");

    [Fact]
    public void Endpoints_do_not_depend_on_Infrastructure() =>
        Layers.TypesOf(Layers.Api).And().ResideInNamespace("Ticketing.Api.Endpoints").ThatExist().Should()
            .NotHaveDependencyOn("Ticketing.Infrastructure")
            .ShouldPass("Endpoints bind, call a handler and map the Result; only the composition root touches Infrastructure (Section 4).");

    [Fact]
    public void Only_Program_configures_Serilog() =>
        Layers.TypesOf(Layers.Api).And().DoNotHaveName("Program").Should()
            .NotHaveDependencyOn("Serilog")
            .ShouldPass("Serilog is set up in Program.cs; everything else logs through ILogger<T> (Section 12).");
}
