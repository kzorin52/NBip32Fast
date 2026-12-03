using System.Security.Cryptography;
using NBip32Fast.Interfaces;
using NBip32Fast.Utils;
using Nethermind.Int256;

namespace NBip32Fast.NistP256;

public sealed class NistP256HdKey : IBip32Deriver
{
    public static readonly IBip32Deriver Instance = new NistP256HdKey();
    private static ReadOnlySpan<byte> CurveBytes => "Nist256p1 seed"u8;

    private static readonly UInt256 N =
        UInt256.Parse("115792089210356248762697446949407573529996955224135760342422259061068512044369");

    private NistP256HdKey()
    {
    }

    public int PublicKeySize => 33;

    public void GetMasterKeyFromSeed(ReadOnlySpan<byte> seed, ref Bip32Key result)
    {
        var resultSpan = result.Span;
        HMACSHA512.HashData(CurveBytes, seed, resultSpan);

        // SLIP-0010: while I_L is 0 or >= n (probability 2^-32 for P-256), S := I and hash again
        Span<byte> previous = stackalloc byte[Bip32Key.Size];
        while (!IsValidKey(new UInt256(resultSpan[..32], isBigEndian: true)))
        {
            resultSpan.CopyTo(previous);
            HMACSHA512.HashData(CurveBytes, previous, resultSpan);
        }
    }

    public void Derive(ref readonly Bip32Key parent, KeyPathElement index, ref Bip32Key result)
    {
        Derive(in parent, [], index, ref result);
    }

    public void Derive(ref readonly Bip32Key parent, scoped ReadOnlySpan<byte> parentPublicKey, KeyPathElement index, ref Bip32Key result)
    {
        // in-place derivation: the chain code is still read after the result is written, so snapshot it
        scoped ReadOnlySpan<byte> parentKeyBytes = parent.Key, parentChainCode = parent.ChainCode;
        Span<byte> snapshot = stackalloc byte[Bip32Key.Size];
        if (parentKeyBytes.Overlaps(result.Span))
        {
            parentKeyBytes.CopyTo(snapshot);
            parentChainCode.CopyTo(snapshot[32..]);
            parentKeyBytes = snapshot[..32];
            parentChainCode = snapshot[32..];
        }

        var parentKey = new UInt256(parentKeyBytes, isBigEndian: true);
        var resultSpan = result.Span;

        if (index.Hardened)
            Bip32Utils.Bip32Hash(parentChainCode, index, 0x00, parentKeyBytes, resultSpan);
        else if (parentPublicKey.IsEmpty)
            Bip32Utils.Bip32SoftHash(parentChainCode, index, parentKeyBytes, this, resultSpan);
        else
            Bip32Utils.Bip32SoftHash(parentChainCode, index, parentPublicKey, resultSpan);

        var key = resultSpan[..32];
        var cc = resultSpan[32..];

        while (true)
        {
            var keyInt = new UInt256(key, isBigEndian: true);
            UInt256.AddMod(keyInt, parentKey, N, out var res);

            // SLIP-0010: if I_L >= n or the child key is 0, hash 0x01 || I_R || ser32(i) and retry
            if (keyInt >= N || res.IsZero)
            {
                Bip32Utils.Bip32Hash(parentChainCode, index, 0x01, cc, resultSpan);
                continue;
            }

            res.ToBigEndian(key);
            return;
        }
    }

    /// <summary>Compressed SEC1 public key (33 bytes), via the platform's P-256 (OpenSSL / CNG / Apple).</summary>
    public void GetPublic(ReadOnlySpan<byte> privateKey, Span<byte> publicKey)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(publicKey.Length, PublicKeySize, nameof(publicKey));

        var d = privateKey.ToArray();
        try
        {
            using var ecdsa = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = d });
            var q = ecdsa.ExportParameters(false).Q;
            publicKey[0] = (byte)(0x02 | (q.Y![^1] & 1));
            q.X.CopyTo(publicKey[1..]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(d);
        }
    }

    private static bool IsValidKey(in UInt256 key) => !key.IsZero && key < N;

    /*
       | Method          | Mean       |
       |---------------- |-----------:|
       | BouncyCastlePub | 1,149.3 us |
       | NativePub       |   143.1 us | // NistP256Net (rust-crypto/p256): no glibc Linux build
       | ECDsa (OpenSSL) |    22.7 us | // used; Linux x64, Threadripper 7980X
     */
}
