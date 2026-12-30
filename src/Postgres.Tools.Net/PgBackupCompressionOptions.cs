using System.Globalization;

namespace Postgres.Tools.Net;

/// <summary>
/// Compression method and level for <see cref="PgBackupOptions.Compression"/>
/// </summary>
/// <remarks>
/// Create it with <see cref="Format"/>, or with <see cref="Raw"/> for a value that is passed to <c>pg_dump</c> as is
/// </remarks>
public sealed class PgBackupCompressionOptions
{
    private readonly string _value;

    private PgBackupCompressionOptions(string value, PgBackupCompression? format, int? level, string? options, string? rawValue)
    {
        _value = value;
        CompressionFormat = format;
        Level = level;
        Options = options;
        RawValue = rawValue;
    }

    /// <summary>
    /// Compression format, or <see langword="null"/> if this was created with <see cref="Raw"/>
    /// </summary>
    public PgBackupCompression? CompressionFormat { get; }

    /// <summary>
    /// Compression level, or <see langword="null"/> for the default
    /// </summary>
    public int? Level { get; }

    /// <summary>
    /// Other options of the compression format, such as <c>long=on</c>. Multiple options are separated by commas
    /// </summary>
    public string? Options { get; }

    /// <summary>
    /// The value that was specified with <see cref="Raw"/>
    /// </summary>
    public string? RawValue { get; }

    /// <summary>
    /// Uses a value for the <c>--compress</c> option as is
    /// </summary>
    /// <param name="value">
    /// The value, which isn't validated. The format is <c>level</c> or <c>method[:detail]</c>, e.g. <c>9</c> or <c>zstd:level=3,long</c>
    /// </param>
    public static PgBackupCompressionOptions Raw(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        return new PgBackupCompressionOptions(value, null, null, null, value);
    }

    /// <summary>
    /// Uses a compression format
    /// </summary>
    /// <remarks>
    /// <c>pg_dump</c> 14 and 15 only support <see cref="PgBackupCompression.None"/>, and <see cref="PgBackupCompression.Gzip"/> with a level.
    /// For anything else, version 14 doesn't compress the backup, and version 15 fails
    /// </remarks>
    /// <param name="format">Compression format</param>
    /// <param name="level">
    /// Compression level, or <see langword="null"/> for the default. <c>pg_dump</c> supports 1 to 9 for <c>gzip</c>, 1 to 12 for <c>lz4</c>,
    /// and up to 22 for <c>zstd</c>, which also has negative levels
    /// </param>
    /// <param name="options">
    /// Other options of the format. <c>pg_dump</c> supports <c>long</c> for <c>zstd</c>, which may improve the compression ratio but uses more memory.
    /// If a value is empty, then only the name is used
    /// </param>
    /// <exception cref="ArgumentException">
    /// The options are not valid, or a level or options are specified for <see cref="PgBackupCompression.None"/>
    /// </exception>
    public static PgBackupCompressionOptions Format(
        PgBackupCompression format,
        int? level = null,
        Dictionary<string, string>? options = null)
    {
        var method = format switch
        {
            PgBackupCompression.None => "none",
            PgBackupCompression.Gzip => "gzip",
            PgBackupCompression.Lz4 => "lz4",
            PgBackupCompression.Zstd => "zstd",
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
        };
        var optionsValue = options is { Count: > 0 } ? string.Join(",", options.Select(o => FormatOption(o.Key, o.Value))) : null;
        if (format == PgBackupCompression.None && (level != null || optionsValue != null))
            throw new ArgumentException("A level or options can't be specified without compression", nameof(format));
        if (level != null && options?.ContainsKey(LevelOption) == true)
            throw new ArgumentException("The level is specified twice", nameof(options));

        var levelValue = level?.ToString(CultureInfo.InvariantCulture);
        var value = (format, levelValue, optionsValue) switch
        {
            // A number is the same as these for version 16 and later, and is the only value that earlier versions support
            (PgBackupCompression.None, _, _) => "0",
            (PgBackupCompression.Gzip, not null, null) when level > 0 => levelValue,
            (_, null, null) => method,
            (_, not null, null) => $"{method}:{levelValue}",
            (_, null, not null) => $"{method}:{optionsValue}",
            _ => $"{method}:{LevelOption}={levelValue},{optionsValue}"
        };
        return new PgBackupCompressionOptions(value, format, level, optionsValue, null);
    }

    private const string LevelOption = "level";

    private static string FormatOption(string name, string? value)
    {
        // These separate the options
        if (string.IsNullOrEmpty(name) || name.IndexOfAny([',', '=']) >= 0)
            throw new ArgumentException($"Invalid name of a compression option: '{name}'", "options");
        if (value?.Contains(',') == true)
            throw new ArgumentException($"Invalid value of the compression option '{name}': '{value}'", "options");
        return string.IsNullOrEmpty(value) ? name : $"{name}={value}";
    }

    /// <summary>
    /// Gets the value of the <c>--compress</c> option of <c>pg_dump</c>
    /// </summary>
    public override string ToString() => _value;
}
