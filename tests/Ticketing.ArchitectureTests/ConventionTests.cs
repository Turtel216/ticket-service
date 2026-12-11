using Ticketing.ArchitectureTests.Rules;

namespace Ticketing.ArchitectureTests;

public sealed class ConventionTests
{
    [Theory]
    [MemberData(nameof(Layers.Names), MemberType = typeof(Layers))]
    public void Classes_are_sealed_unless_something_derives_from_them(string layer) =>
        Layers.TypesOf(Layers.Named(layer))
            // Generated code: dotnet ef writes the migrations, the compiler writes Program for top-level statements.
            .And().DoNotResideInNamespace("Ticketing.Infrastructure.Persistence.Migrations")
            .And().DoNotHaveName("Program")
            .Should().MeetCustomRule(CodeRules.SealedByDefault)
            .ShouldPass("Classes and records are sealed by default.");

    [Fact]
    public void Commands_and_queries_are_sealed_records() =>
        Layers.TypesOf(Layers.Application).And().HaveNameMatching("(Command|Query)$").ThatExist()
            .Should().BeSealed().And().MeetCustomRule(CodeRules.Record)
            .ShouldPass("Commands and queries are sealed records.");
}
