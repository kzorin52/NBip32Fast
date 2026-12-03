using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace NBip32Fast;

public struct KeyPath(KeyPathElement[] elements) : IEquatable<KeyPath>
{
    public static readonly KeyPath Empty = new([]);

    public readonly KeyPathElement[] Elements = elements;
    private string? _str = null;

    #region To string

    public override string ToString()
    {
        return _str ??= ToStringPrivate();
    }

    private readonly string ToStringPrivate()
    {
        var elements = Elements.AsSpan(); // default(KeyPath) has no array
        if (elements.Length == 0) return "m";

        var maxLen = 2 + elements.Length * 12;

        var sb = maxLen <= 1024
            ? new ValueStringBuilder(stackalloc char[maxLen])
            : new ValueStringBuilder(maxLen);

        sb.Append("m/");

        for (var i = 0; i < elements.Length; i++)
        {
            if (i != 0) sb.Append('/');

            var num = elements[i].Number;

            sb.AppendSpanFormattable(num & 0x7FFFFFFFu);

            if (num >= KeyPathElement.HardenedOffset)
                sb.Append('\'');
        }

        return sb.ToString();
    }

    public static implicit operator string(KeyPath path)
    {
        return path.ToString();
    }

    #endregion

    #region From string

    /// <summary>
    /// Parses <c>m/44'/0'/0/1</c>-style paths. The <c>m/</c> prefix is optional, <c>h</c> or <c>H</c> may mark a
    /// hardened index, and empty segments are skipped. Every index must be a decimal number below 2^31.
    /// </summary>
    /// <exception cref="FormatException">A segment is not a decimal index below 2^31.</exception>
    public static KeyPath Parse(string keyPathStr)
    {
        ArgumentNullException.ThrowIfNull(keyPathStr);
        var span = keyPathStr.AsSpan();

        // the input becomes the cached ToString only if it is already canonical ("m/44'/0'/0")
        var canonical = true;
        switch (span)
        {
            case ['m', '/', ..]:
                span = span[2..];
                break;
            case ['m']:
                return new KeyPath([]) { _str = keyPathStr };
            default:
                canonical = false;
                break;
        }

        if (span.IsEmpty)
            return new KeyPath([]);

        var elements = new KeyPathElement[span.Count('/') + 1];
        var i = 0;

        foreach (var range in span.Split('/'))
        {
            var segment = span[range];
            if (segment.IsEmpty)
            {
                canonical = false; // e.g. "m/44'//0'"
                continue;
            }

            var hardened = segment[^1] is '\'' or 'h' or 'H';
            if (hardened && segment[^1] is not '\'') canonical = false;

            var digits = hardened ? segment[..^1] : segment;
            if (digits.Length > 1 && digits[0] == '0') canonical = false;
            elements[i++] = new KeyPathElement(ParseIndex(digits, keyPathStr), hardened);
        }

        if (i != elements.Length)
            elements = elements.AsSpan(0, i).ToArray();

        return new KeyPath(elements) { _str = canonical ? keyPathStr : null };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ParseIndex(ReadOnlySpan<char> digits, string path)
    {
        if (digits.IsEmpty || digits.Length > 10) throw InvalidIndex(path);

        var result = 0ul;
        foreach (var c in digits)
        {
            var digit = (uint)(c - '0');
            if (digit > 9) throw InvalidIndex(path);
            result = result * 10 + digit;
        }

        if (result >= KeyPathElement.HardenedOffset) throw InvalidIndex(path);
        return (uint)result;
    }

    private static FormatException InvalidIndex(string path) =>
        new($"Invalid key path \"{path}\": every index must be a decimal number below 2^31, optionally followed by ', h or H.");

    public static implicit operator KeyPath(string str)
    {
        return Parse(str);
    }

    #endregion

    #region Equality

    [OverloadResolutionPriority(1)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Equals(ref readonly KeyPath other)
    {
        return MemoryMarshal.AsBytes(Elements.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(other.Elements.AsSpan()));
    }

    bool IEquatable<KeyPath>.Equals(KeyPath other)
    {
        return Equals(ref other);
    }
    
    public readonly override bool Equals(object? obj) => obj is KeyPath other && Equals(in other);

    public readonly override int GetHashCode()
    {
        var hc = new HashCode();
        hc.AddBytes(MemoryMarshal.AsBytes(Elements.AsSpan()));
        return hc.ToHashCode();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(in KeyPath left, in KeyPath right) => left.Equals(in right);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(in KeyPath left, in KeyPath right) => !left.Equals(in right);

    #endregion
}