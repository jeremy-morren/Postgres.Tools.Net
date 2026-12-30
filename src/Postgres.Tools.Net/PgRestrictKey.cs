namespace Postgres.Tools.Net;

/// <summary>
/// Key for the <c>\restrict</c> command in the plain-text output of <c>pg_dump</c> and <c>pg_restore</c>
/// </summary>
public sealed class PgRestrictKey
{
    private readonly string _value;

    /// <summary>
    /// Creates a key
    /// </summary>
    /// <param name="value">The key. It must only have ASCII letters and digits</param>
    /// <exception cref="ArgumentException">The key is empty, or has other characters</exception>
    public PgRestrictKey(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        // Same as valid_restrict_key
        if (!value.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("The key must only have letters and digits", nameof(value));
        _value = value;
    }

    /// <summary>
    /// Gets the key
    /// </summary>
    public override string ToString() => _value;
}
