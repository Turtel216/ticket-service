using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ticketing.Domain.Common;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <summary>Named because the register handler recognises its unique violation as <c>email_taken</c>.</summary>
    public const string EmailIndex = "ux_users_email";

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", static table =>
            table.HasCheckConstraint("ck_users_role", Sql.IsDefined<UserRole>("role")));

        builder.HasKey(static u => u.Id);
        builder.Property(static u => u.Id).ValueGeneratedNever();

        // Get-only properties are not mapped by convention.
        builder.Property(static u => u.PasswordHash);
        builder.Property(static u => u.Role);
        builder.Property(static u => u.CreatedAt);

        builder.Property(static u => u.Email)
            .HasConversion(static email => email.Value, static value => ToEmail(value));

        // Email is trimmed and lower-cased before it gets here, so one mailbox is one row.
        builder.HasIndex(static u => u.Email).HasDatabaseName(EmailIndex).IsUnique();
    }

    // Rows were validated on the way in; a row that fails now is corrupt, not a user error.
    private static Email ToEmail(string value) =>
        Email.Create(value) is Result<Email>.Success(var email)
            ? email
            : throw new InvalidOperationException("The users table holds a malformed email address.");
}
