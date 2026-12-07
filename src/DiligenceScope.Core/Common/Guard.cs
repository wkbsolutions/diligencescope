namespace DiligenceScope.Core.Common;

/// <summary>Argument checks shared by the domain entities.</summary>
public static class Guard
{
    /// <summary>Trims <paramref name="value"/> and checks its length is within the bounds.</summary>
    public static string RequiredText(string? value, int minLength, int maxLength, string paramName)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length < minLength || trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Must be between {minLength} and {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    /// <summary>Checks a timestamp is in UTC (offset zero), as CLAUDE.md section 4 requires.</summary>
    public static DateTimeOffset Utc(DateTimeOffset value, string paramName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("Must be a UTC timestamp (offset zero).", paramName);
        }

        return value;
    }

    /// <summary>Checks an ID is not <see cref="Guid.Empty"/>.</summary>
    public static Guid NotEmpty(Guid value, string paramName)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("Must not be empty.", paramName);
        }

        return value;
    }
}
