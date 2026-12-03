using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace NBip32Fast;

/// <summary>
/// An extended private key: 32-byte key || 32-byte chain code. A plain 64-byte value type: copies are independent,
/// and it can live in arrays, fields and <c>stackalloc</c> spans (e.g. one key per tree depth).
/// </summary>
[InlineArray(Size)]
public struct Bip32Key
{
    public const int Size = 64;

    private byte _element0;

    [UnscopedRef]
    public Span<byte> Span => this;

    [UnscopedRef]
    public readonly ReadOnlySpan<byte> Key => ((ReadOnlySpan<byte>)this)[..32];

    [UnscopedRef]
    public readonly ReadOnlySpan<byte> ChainCode => ((ReadOnlySpan<byte>)this)[32..];
}
