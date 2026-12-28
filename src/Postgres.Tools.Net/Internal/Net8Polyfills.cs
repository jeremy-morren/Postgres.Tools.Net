#if !NET8_0_OR_GREATER
using System.Runtime.CompilerServices;

namespace Postgres.Tools.Net.Internal;

/// <summary>
/// Members that .NET 8 added, and that the Polyfill package doesn't include
/// </summary>
internal static class Net8Polyfills
{
    extension(ArgumentException)
    {
        public static void ThrowIfNullOrEmpty(string? argument, [CallerArgumentExpression(nameof(argument))] string? paramName = null)
        {
            if (argument is null)
                throw new ArgumentNullException(paramName);
            if (argument.Length == 0)
                throw new ArgumentException("The value cannot be an empty string.", paramName);
        }
    }

    extension(ArgumentOutOfRangeException)
    {
        public static void ThrowIfNegativeOrZero(long value, [CallerArgumentExpression(nameof(value))] string? paramName = null)
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(paramName, value, "The value must be positive.");
        }
    }
}

/// <summary>
/// Same as <c>System.Text.Ascii</c>
/// </summary>
internal static class Ascii
{
    public static bool IsValid(ReadOnlySpan<byte> value)
    {
        foreach (var b in value)
        {
            if (b > 127) return false;
        }
        return true;
    }

    public static bool EqualsIgnoreCase(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        if (left.Length != right.Length) return false;
        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] > 127 || ToLower(left[i]) != ToLower(right[i])) return false;
        }
        return true;

        static int ToLower(byte b) => b is >= (byte)'A' and <= (byte)'Z' ? b | 0x20 : b;
    }

    public static bool IsValid(string value) => value.All(c => c <= 127);
}
#endif
