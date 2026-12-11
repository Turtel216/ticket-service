using Ticketing.Application.Common;
using Ticketing.Domain.Users;
using Ticketing.IntegrationTests.Auth;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Persistence;

/// <summary>
/// <c>AppDbContext</c> turns the provider's write failures into Application exceptions, so handlers never
/// see EF Core's or Npgsql's types.
/// </summary>
public sealed class ExceptionTranslationTests(PostgresFixture postgres) : IntegrationTest(postgres)
{
    [Fact]
    public async Task Breaking_a_unique_index_names_the_index()
    {
        var email = Email.Create(AuthApi.NewEmail()).Value();
        await using (var db = CreateDbContext())
        {
            db.Users.Add(User.Register(email, "hash", UserRole.Customer, Now));
            await db.SaveChangesAsync(Ct);
        }

        await using var again = CreateDbContext();
        again.Users.Add(User.Register(email, "hash", UserRole.Customer, Now));

        (await Should.ThrowAsync<UniqueConstraintException>(() => again.SaveChangesAsync(Ct)))
            .Constraint.ShouldBe(UniqueIndexes.UsersEmail);
    }
}
