#if !NET8_0_OR_GREATER

// ReSharper disable once CheckNamespace
namespace System.Text;

/// <summary>
/// The members that are used of the class that .NET 8 added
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
