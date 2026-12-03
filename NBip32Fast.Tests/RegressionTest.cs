using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NBip32Fast.Interfaces;

namespace NBip32Fast.Tests;

[TestClass]
public class RegressionTest
{
    private static readonly byte[] Seed = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");

    public static System.Collections.Generic.IEnumerable<object[]> Derivers =>
    [
        [Secp256K1.Secp256K1HdKey.Instance, true],
        [NistP256.NistP256HdKey.Instance, true],
        [Ed25519.Ed25519HdKey.Instance, false],
    ];

    [TestMethod]
    [DynamicData(nameof(Derivers))]
    public void In_place_derivation_matches_separate_result(IBip32Deriver deriver, bool soft)
    {
        var parent = new Bip32Key();
        deriver.DerivePath(KeyPath.Parse("m/44'/0'"), Seed, ref parent);

        foreach (var index in soft
                     ? new[] { KeyPathElement.Hard(7), KeyPathElement.Soft(7) }
                     : new[] { KeyPathElement.Hard(7) })
        {
            var expected = new Bip32Key();
            deriver.Derive(in parent, index, ref expected);

            var inPlace = parent;
            deriver.Derive(in inPlace, index, ref inPlace);

            Assert.IsTrue(inPlace.Span.SequenceEqual(expected.Span), $"index {index.Number:x8}");
        }
    }

    [TestMethod]
    public void Bip32Parent_keeps_its_own_copy_of_the_parent()
    {
        var deriver = Secp256K1.Secp256K1HdKey.Instance;
        var node = new Bip32Key();
        deriver.DerivePath(KeyPath.Parse("m/501'/0'/0"), Seed, ref node);

        var expected = new Bip32Key();
        deriver.Derive(in node, KeyPathElement.Soft(1), ref expected);

        var parent = new Bip32Parent(in node, deriver);
        deriver.DerivePath(KeyPath.Parse("m/44'/60'/0'/0"), Seed, ref node); // reuse the source variable

        var actual = new Bip32Key();
        parent.Derive(KeyPathElement.Soft(1), ref actual);
        Assert.IsTrue(actual.Span.SequenceEqual(expected.Span));
    }

    [TestMethod]
    public void Bip32Key_is_a_value_type_usable_in_spans()
    {
        Span<Bip32Key> keys = stackalloc Bip32Key[2];
        keys[0].Span.Fill(1);
        keys[1] = keys[0];
        keys[0].Span.Clear();

        Assert.AreEqual(1, keys[1].Key[0]);
    }

    [TestMethod]
    public void Hardened_index_must_be_below_2_pow_31()
    {
        Assert.AreEqual(0xFFFFFFFFu, KeyPathElement.Hard(0x7FFFFFFF).Number);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyPathElement.Hard(0x80000000));
        Assert.IsTrue(KeyPathElement.Hard(5) == new KeyPathElement(5, true));
        Assert.IsTrue(KeyPathElement.Hard(5) != KeyPathElement.Soft(5));
    }

    [TestMethod]
    [DataRow("m/44'/0'/1", "m/44'/0'/1")]
    [DataRow("44'/0'/1", "m/44'/0'/1")]
    [DataRow("m/44h/0H/1", "m/44'/0'/1")]
    [DataRow("m/44'//0'/1", "m/44'/0'/1")]
    [DataRow("m/044'/0'/01", "m/44'/0'/1")]
    [DataRow("m/2147483647'", "m/2147483647'")]
    [DataRow("m", "m")]
    [DataRow("", "m")]
    public void Equivalent_notations_parse_to_one_canonical_path(string input, string canonical)
    {
        var path = KeyPath.Parse(input);
        Assert.AreEqual(canonical, path.ToString());
        Assert.AreEqual(KeyPath.Parse(canonical), path);
        Assert.AreEqual(KeyPath.Parse(canonical).GetHashCode(), path.GetHashCode());
    }

    [TestMethod]
    [DataRow("m/44x")]
    [DataRow("m/4a'")]
    [DataRow("m/'")]
    [DataRow("m/-1")]
    [DataRow("m/2147483648")]
    [DataRow("m/2147483648'")]
    [DataRow("m/4294967296")]
    [DataRow("m/99999999999")]
    [DataRow("x/44'")]
    public void Invalid_paths_are_rejected(string input)
    {
        Assert.ThrowsExactly<FormatException>(() => KeyPath.Parse(input));
    }

    [TestMethod]
    public void Default_path_is_the_root()
    {
        var path = default(KeyPath);
        Assert.AreEqual("m", path.ToString());
        Assert.AreEqual(KeyPath.Empty, path);
    }
}
