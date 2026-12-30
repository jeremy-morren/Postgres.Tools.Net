using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Postgres.Tools.Net.Psql;

/// <summary>
/// Variables of a script (<c>src/bin/psql/variables.c</c>)
/// </summary>
public sealed class PsqlVariables : IReadOnlyCollection<KeyValuePair<string, string>>
{
    private readonly SortedDictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a variable. Is <c>null</c> if it isn't defined. Names are case-sensitive
    /// </summary>
    /// <exception cref="PsqlCommandException">The name or value isn't valid</exception>
    public string? this[string name]
    {
        get => _values.GetValueOrDefault(name);
        set
        {
            if (!IsValidName(name))
                throw new PsqlCommandException($"invalid variable name: \"{name}\"");

            switch (name)
            {
                case OnErrorStopName:
                    // Unset is the default
                    OnErrorStop = value != null && ParseBoolean(value.Length == 0 ? "on" : value, name);
                    break;
                case "SINGLELINE":
                    SingleLine = value != null && ParseBoolean(value.Length == 0 ? "on" : value, name);
                    break;
                case "AUTOCOMMIT":
                    if (value != null && !ParseBoolean(value.Length == 0 ? "on" : value, name))
                        throw new PsqlNotSupportedException("Disabling AUTOCOMMIT is not supported");
                    break;
                case "ON_ERROR_ROLLBACK":
                    // "interactive" doesn't apply to scripts
                    if (value != null && !value.Equals("interactive", StringComparison.OrdinalIgnoreCase)
                                      && ParseBoolean(value.Length == 0 ? "on" : value, name))
                        throw new PsqlNotSupportedException("Enabling ON_ERROR_ROLLBACK is not supported");
                    break;
            }

            if (value == null)
                _values.Remove(name);
            else
                _values[name] = value;
        }
    }

    internal const string OnErrorStopName = "ON_ERROR_STOP";
    internal const string RowCountName = "ROW_COUNT";

    internal bool OnErrorStop { get; private set; }

    internal bool SingleLine { get; private set; }

    /// <summary>
    /// Gets a variable
    /// </summary>
    public bool TryGetValue(string name, [NotNullWhen(true)] out string? value) => _values.TryGetValue(name, out value);

    /// <inheritdoc />
    public int Count => _values.Count;

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Check whether a variable's name is allowed (<c>valid_variable_name</c>)
    /// </summary>
    /// <remarks>
    /// We allow any non-ASCII character, as well as ASCII letters, digits, and underscore
    /// </remarks>
    private static bool IsValidName(string name) =>
        name.Length > 0 && name.All(c => !char.IsAscii(c) || char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>
    /// Try to interpret value as a boolean value (<c>ParseVariableBool</c>)
    /// </summary>
    /// <remarks>
    /// Valid values are: <c>true</c>, <c>false</c>, <c>yes</c>, <c>no</c>, <c>on</c>, <c>off</c>, <c>1</c>, <c>0</c>; as well as unique prefixes thereof.
    /// </remarks>
    /// <exception cref="PsqlCommandException">The value isn't valid</exception>
    internal static bool ParseBoolean(string value, string name)
    {
        if (IsPrefix("true", 1)) return true;
        if (IsPrefix("false", 1)) return false;
        if (IsPrefix("yes", 1)) return true;
        if (IsPrefix("no", 1)) return false;
        /* 'o' is not unique enough */
        if (IsPrefix("on", 2)) return true;
        if (IsPrefix("off", 2)) return false;
        return value switch
        {
            "1" => true,
            "0" => false,
            _ => throw new PsqlCommandException($"unrecognized value \"{value}\" for \"{name}\": Boolean expected")
        };

        bool IsPrefix(string expected, int minLength) =>
            value.Length >= minLength && expected.StartsWith(value, StringComparison.OrdinalIgnoreCase);
    }
}
