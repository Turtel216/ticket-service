namespace Ticketing.Domain.Common;

/// <summary>The single value of an operation that succeeds without producing anything.</summary>
public readonly record struct Unit
{
    public static Unit Value => default;
}
