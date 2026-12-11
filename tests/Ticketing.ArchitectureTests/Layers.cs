using System.Reflection;
using NetArchTest.Rules;

namespace Ticketing.ArchitectureTests;

internal static class Layers
{
    public static Assembly Domain { get; } = typeof(Domain.Common.DomainError).Assembly;

    public static Assembly Application { get; } = typeof(Application.Abstractions.IAppDbContext).Assembly;

    public static Assembly Infrastructure { get; } = typeof(Infrastructure.DependencyInjection).Assembly;

    // Every Api type is internal, Program included, so the assembly is loaded by name.
    public static Assembly Api { get; } = Assembly.Load("Ticketing.Api");

    /// <summary>Every layer's assembly name, for theories that hold a rule over all four.</summary>
    public static TheoryData<string> Names { get; } =
        [.. new[] { Domain, Application, Infrastructure, Api }.Select(static layer => layer.GetName().Name!)];

    public static Assembly Named(string name) => Assembly.Load(name);

    /// <summary>
    /// The types written in a layer. Types the compiler adds next to them, such as <c>&lt;&gt;z__ReadOnlyList`1</c>
    /// for collection expressions, sit in the global namespace and are left out.
    /// </summary>
    public static PredicateList TypesOf(Assembly layer) =>
        Types.InAssembly(layer).That().DoNotHaveNameStartingWith("<");
}
