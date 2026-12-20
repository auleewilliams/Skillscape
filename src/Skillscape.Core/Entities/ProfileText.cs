using System.Runtime.CompilerServices;

namespace Skillscape.Core.Entities;

/// <summary>Text limits shared by member profiles and skill catalog entries.</summary>
public static class ProfileText
{
    /// <summary>Maximum length of a trimmed profile or skill field.</summary>
    public const int MaxLength = 200;

    internal static string Required(string value, [CallerArgumentExpression(nameof(value))] string? parameter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameter);
        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
        {
            throw new ArgumentException($"Use at most {MaxLength} characters.", parameter);
        }

        return trimmed;
    }

    internal static string? Optional(string? value, [CallerArgumentExpression(nameof(value))] string? parameter = null)
        => string.IsNullOrWhiteSpace(value) ? null : Required(value, parameter);
}
