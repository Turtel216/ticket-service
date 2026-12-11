namespace Ticketing.ArchitectureTests;

/// <summary>Dependencies point inward only: Api and Infrastructure, then Application, then Domain.</summary>
public sealed class LayerDependencyTests
{
    [Fact]
    public void Domain_depends_on_no_other_layer_or_package() =>
        Layers.TypesOf(Layers.Domain).Should()
            .OnlyHaveDependenciesOn("System", "Ticketing.Domain")
            .ShouldPass("Domain references nothing but the base class library (Section 4).");

    [Fact]
    public void Application_depends_on_neither_Infrastructure_nor_Api() =>
        Layers.TypesOf(Layers.Application).Should()
            .NotHaveDependencyOnAny("Ticketing.Infrastructure", "Ticketing.Api")
            .ShouldPass("Application owns the ports; Infrastructure implements them and Api calls them (Section 4).");

    [Fact]
    public void Application_uses_no_database_driver_web_framework_or_logging_library() =>
        Layers.TypesOf(Layers.Application).Should()
            .NotHaveDependencyOnAny("Npgsql", "NpgsqlTypes", "Microsoft.AspNetCore", "Serilog")
            .ShouldPass("Application references only the EF Core abstractions; never Npgsql, ASP.NET Core or Serilog (Section 4, Must not 5).");

    [Fact]
    public void Infrastructure_does_not_depend_on_Api() =>
        Layers.TypesOf(Layers.Infrastructure).Should()
            .NotHaveDependencyOn("Ticketing.Api")
            .ShouldPass("Api registers Infrastructure, never the other way round (Section 4).");

    [Theory]
    [InlineData("Ticketing.Domain")]
    [InlineData("Ticketing.Application")]
    [InlineData("Ticketing.Infrastructure")]
    public void Only_Api_uses_Serilog(string layer) =>
        Layers.TypesOf(Layers.Named(layer)).Should()
            .NotHaveDependencyOn("Serilog")
            .ShouldPass($"{layer} logs through ILogger<T>; only Program.cs configures Serilog (Section 12).");
}
