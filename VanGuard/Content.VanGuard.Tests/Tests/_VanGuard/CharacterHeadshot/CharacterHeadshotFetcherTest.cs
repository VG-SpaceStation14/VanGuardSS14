#nullable enable
using System.Net;
using Content.Server._VanGuard.CharacterHeadshot;

namespace Content.IntegrationTests.Tests._VanGuard.CharacterHeadshot;

[TestFixture]
public sealed class CharacterHeadshotFetcherTest
{
    [TestCase("8.8.8.8", ExpectedResult = true)]
    [TestCase("1.1.1.1", ExpectedResult = true)]
    [TestCase("127.0.0.1", ExpectedResult = false)]
    [TestCase("0.0.0.0", ExpectedResult = false)]
    [TestCase("10.10.10.10", ExpectedResult = false)]
    [TestCase("100.64.0.1", ExpectedResult = false)]
    [TestCase("169.254.1.1", ExpectedResult = false)]
    [TestCase("172.16.0.1", ExpectedResult = false)]
    [TestCase("192.168.0.1", ExpectedResult = false)]
    [TestCase("192.0.2.1", ExpectedResult = false)]
    [TestCase("198.18.0.1", ExpectedResult = false)]
    [TestCase("203.0.113.1", ExpectedResult = false)]
    [TestCase("224.0.0.1", ExpectedResult = false)]
    [TestCase("255.255.255.255", ExpectedResult = false)]
    [TestCase("::1", ExpectedResult = false)]
    [TestCase("::", ExpectedResult = false)]
    [TestCase("fe80::1", ExpectedResult = false)]
    [TestCase("fc00::1", ExpectedResult = false)]
    [TestCase("ff02::1", ExpectedResult = false)]
    [TestCase("2001:db8::1", ExpectedResult = false)]
    [TestCase("2001:4860:4860::8888", ExpectedResult = true)]
    public bool PublicAddressClassification(string address)
    {
        return CharacterHeadshotFetcher.IsPublicAddress(IPAddress.Parse(address));
    }

    [Test]
    public void MappedLoopbackIsRejected()
    {
        Assert.That(CharacterHeadshotFetcher.IsPublicAddress(IPAddress.Parse("::ffff:127.0.0.1")), Is.False);
    }
}
