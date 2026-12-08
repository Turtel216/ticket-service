using System.ComponentModel.DataAnnotations;

namespace Ticketing.Infrastructure.Seeding;

/// <summary>The <c>Seed</c> section: the Admin a development stack starts with.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    [Required]
    public string AdminEmail { get; set; } = string.Empty;

    [Required]
    public string AdminPassword { get; set; } = string.Empty;
}
