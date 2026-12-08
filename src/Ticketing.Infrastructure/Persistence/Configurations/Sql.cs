namespace Ticketing.Infrastructure.Persistence.Configurations;

/// <summary>
/// SQL fragments for CHECK constraints and partial-index filters. Enum values are spelled
/// from the C# enums, which are stored as text, so a renamed member cannot leave a stale
/// literal behind: the model changes and the next migration rewrites the SQL.
/// </summary>
internal static class Sql
{
    /// <summary><c>column = 'A'</c>.</summary>
    public static string Is<TEnum>(string column, TEnum value)
        where TEnum : struct, Enum =>
        $"{column} = '{value}'";

    /// <summary><c>column IN ('A', 'B')</c>.</summary>
    public static string In<TEnum>(string column, params IEnumerable<TEnum> values)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", values.Select(static value => $"'{value}'"))})";

    /// <summary>Allows exactly the members of <typeparamref name="TEnum"/>.</summary>
    public static string IsDefined<TEnum>(string column)
        where TEnum : struct, Enum =>
        In(column, Enum.GetValues<TEnum>());


    /// <summary>Whenever <paramref name="condition"/> holds, so does <paramref name="consequence"/>.</summary>
    public static string Implies(string condition, string consequence) => $"NOT ({condition}) OR ({consequence})";

    /// <summary>Both conditions are true or both are false.</summary>
    public static string Iff(string left, string right) => $"({left}) = ({right})";
}
