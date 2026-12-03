using System.Security.Cryptography;
using NBip32Fast.Interfaces;
using NBip32Fast.Utils;
using Temnij.Crypto;

namespace NBip32Fast.Secp256K1;

public sealed class Secp256K1HdKey : IBip32Deriver
{
    public static readonly IBip32Deriver Instance = new Secp256K1HdKey();
    private static ReadOnlySpan<byte> CurveBytes => "Bitcoin seed"u8;

    private Secp256K1HdKey() { }

    public int PublicKeySize => 33;

    public void GetMasterKeyFromSeed(ReadOnlySpan<byte> seed, ref Bip32Key result)
    {
        var resultSpan = result.Span;
        HMACSHA512.HashData(CurveBytes, seed, resultSpan);

        // SLIP-0010: while I_L is not a valid key (probability < 2^-127), S := I and hash again
        Span<byte> previous = stackalloc byte[Bip32Key.Size];
        while (!SecP256k1Native.VerifyPrivateKey(resultSpan[..32]))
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
        // in-place derivation: the parent key is still read after the result is written, so snapshot it
        scoped ReadOnlySpan<byte> parentKey = parent.Key, parentCc = parent.ChainCode;
        Span<byte> snapshot = stackalloc byte[Bip32Key.Size];
        if (parentKey.Overlaps(result.Span))
        {
            parentKey.CopyTo(snapshot);
            parentCc.CopyTo(snapshot[32..]);
            parentKey = snapshot[..32];
            parentCc = snapshot[32..];
        }

        var resultSpan = result.Span;

        if (index.Hardened)
            Bip32Utils.Bip32Hash(parentCc, index, 0x00, parentKey, resultSpan);
        else if (parentPublicKey.IsEmpty)
            Bip32Utils.Bip32SoftHash(parentCc, index, parentKey, this, resultSpan);
        else
            Bip32Utils.Bip32SoftHash(parentCc, index, parentPublicKey, resultSpan);

        var key = resultSpan[..32];
        var cc  = resultSpan[32..];

        while (true)
        {
            if (SecP256k1Native.Tweak(key, parentKey, SecP256k1Native.KeyType.PrivateKey, SecP256k1Native.TweakMode.Add))
                return;

            Bip32Utils.Bip32Hash(parentCc, index, 0x01, cc, resultSpan);
        }
    }

    public void GetPublic(ReadOnlySpan<byte> privateKey, Span<byte> publicKey)
    {
        SecP256k1.GetPublicKey(publicKey, privateKey, SecP256k1Native.ECType.Compressed);
    }

    /* some my benchamrks:
       | Method               | Mean      | Error     | StdDev    |
       |--------------------- |----------:|----------:|----------:|
       | BouncyCastlePub      | 484.89 us |  7.248 us |  6.780 us |
       | NBitcoinSecp256K1Pub | 123.40 us |  0.765 us |  0.716 us |
       | NBitcoinPub          | 114.46 us |  0.973 us |  0.862 us |
       | NativePub            |  36.64 us |  0.432 us |  0.404 us |
       | EcdsaLibPub          |  80.81 us |  0.792 us |  0.702 us |
       | NethermindPub        |  25.18 us |  0.187 us |  0.166 us | <-- [fastest]
       | LibplanetPub         | 963.74 us | 13.782 us | 12.892 us | <-- [slowest]
    */
}