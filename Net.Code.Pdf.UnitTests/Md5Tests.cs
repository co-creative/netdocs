using System.Security.Cryptography;
using System.Text;
using Net.Code.Pdf.Templating.Rendering.Pdf;

namespace Net.Code.Pdf.UnitTests;

/// <summary>
/// The library's own MD5 (the browser has none): the RFC 1321 test suite, and the same digest as the platform's MD5
/// for every length around the block and padding boundaries, whole and fed in pieces.
/// </summary>
public sealed class Md5Tests
{
    [Theory]
    [InlineData("", "d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("a", "0cc175b9c0f1b6a831c399e269772661")]
    [InlineData("abc", "900150983cd24fb0d6963f7d28e17f72")]
    [InlineData("message digest", "f96b697d7cb7938d525a2f31aaf161d0")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "c3fcd3d76192e4007dfb496cca67e13b")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", "d174ab98d277d9f5a5611c2c9f419d9f")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "57edf4a22be3c955ac49da2e2107b67a")]
    public void HashData_Rfc1321TestSuite(string input, string expected)
    {
        Assert.Equal(expected, Convert.ToHexStringLower(Md5.HashData(Encoding.ASCII.GetBytes(input))));
    }

    [Fact]
    public void HashData_MatchesPlatformMd5_ForEveryLengthUpTo300()
    {
        var data = new byte[300];
        new Random(1321).NextBytes(data);

        for (var length = 0; length <= data.Length; length++)
        {
            var input = data.AsSpan(0, length);
#pragma warning disable CA5351 // The platform's MD5 is the reference here.
            Assert.Equal(MD5.HashData(input), Md5.HashData(input));
#pragma warning restore CA5351
        }
    }

    [Fact]
    public void Append_InPieces_GivesTheSameHashAsWhole()
    {
        var data = new byte[1000];
        new Random(7).NextBytes(data);
        var pieces = new[] { 0, 1, 63, 64, 65, 3, 127, 128, 200, 349 };

        var md5 = new Md5();
        var offset = 0;
        foreach (var piece in pieces)
        {
            md5.Append(data.AsSpan(offset, piece));
            offset += piece;
        }

        Assert.Equal(data.Length, offset);
        Assert.Equal(Md5.HashData(data), md5.GetHash());
    }
}
