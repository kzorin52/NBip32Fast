using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using NBip32Fast.Interfaces;
using NBip32Fast.Utils;

namespace NBip32Fast.Ed25519;

public sealed class Ed25519HdKey : IBip32Deriver
{
    public static readonly IBip32Deriver Instance = new Ed25519HdKey();
    private static ReadOnlySpan<byte> CurveBytes => "ed25519 seed"u8;

    private Ed25519HdKey()
    {
    }

    public int PublicKeySize => 32;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void GetMasterKeyFromSeed(ReadOnlySpan<byte> seed, ref Bip32Key result)
    {
        HMACSHA512.HashData(CurveBytes, seed, result.Span);
    }

    public void Derive(ref readonly Bip32Key parent, KeyPathElement index, ref Bip32Key result)
    {
        if (!index.Hardened)
            throw new ArgumentException("SLIP-0010 ed25519 defines hardened derivation only.", nameof(index));

        // in-place derivation: keep the HMAC key (parent chain code) out of the output buffer
        scoped ReadOnlySpan<byte> chainCode = parent.ChainCode;
        Span<byte> snapshot = stackalloc byte[32];
        if (chainCode.Overlaps(result.Span))
        {
            chainCode.CopyTo(snapshot);
            chainCode = snapshot;
        }

        Bip32Utils.Bip32Hash(chainCode, index, 0x0, parent.Key, result.Span);
    }


    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void GetPublic(ReadOnlySpan<byte> privateKey, Span<byte> publicKey)
    {
        Org.BouncyCastle.Math.EC.Rfc8032.Ed25519.GeneratePublicKey(privateKey, publicKey);
    }

    /* some my benchamrks:
       | Method          | Mean        | Error    | StdDev   |
       |---------------- |------------:|---------:|---------:|
       | NSecPub         |    24.89 us | 0.030 us | 0.026 us |
       | GeraltPub       |    19.39 us | 0.032 us | 0.029 us | << fastest
       | MonocypherPub   |    22.93 us | 0.094 us | 0.088 us |
       | ChaosNaClPub    |    49.54 us | 0.163 us | 0.152 us |
       | BouncyCastlePub |    19.46 us | 0.087 us | 0.082 us | << also fast, but managed.
       | TweetNaClPub    | 1,013.73 us | 5.763 us | 5.391 us |
     */
}