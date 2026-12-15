using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StarChat.API.Services.LinkPreview;

namespace StarChat.Tests.Services;

public class LinkPreviewTests
{
    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.1.10", true)]
    [InlineData("fd00::1", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::ffff:10.0.0.1", true)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    public void LanMode_AllowsOnlyPrivateRanges(string ip, bool expected) =>
        Assert.Equal(expected, UrlSafety.IsAllowedAddress(IPAddress.Parse(ip), LinkPreviewMode.Lan));

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("10.0.0.1", false)]
    [InlineData("192.168.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fc00::1", false)]
    [InlineData("::ffff:192.168.0.1", false)]
    [InlineData("64:ff9b::7f00:1", false)]
    public void PublicMode_BlocksPrivateAndSpecialRanges(string ip, bool expected) =>
        Assert.Equal(expected, UrlSafety.IsAllowedAddress(IPAddress.Parse(ip), LinkPreviewMode.Public));

    [Fact]
    public void OffMode_AllowsNothing() => Assert.False(UrlSafety.IsAllowedAddress(IPAddress.Parse("10.0.0.1"), LinkPreviewMode.Off));

    [Theory]
    [InlineData("http://exemplo.lan/a", true)]
    [InlineData("https://exemplo.lan/a", true)]
    [InlineData("ftp://exemplo.lan/", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("http://user:pass@exemplo.lan/", false)]
    [InlineData("http://exemplo.lan:5432/", false)]
    [InlineData("/relativo", false)]
    [InlineData("", false)]
    public void TryParse_AcceptsOnlyHttpOnAllowedPorts(string url, bool expected) =>
        Assert.Equal(expected, UrlSafety.TryParse(url, new LinkPreviewOptions(), out _));

    [Fact]
    public void Parser_ReadsOpenGraphAndEncodesNothing()
    {
        var data = OpenGraphParser.Parse("""
            <html><head><title>Fallback</title>
            <meta property="og:title" content="Olá &amp; <b>mundo</b>">
            <meta content='Desc&#10;linha' name='description'>
            <meta property="og:image" content="/img.png"></head><body><meta property="og:title" content="tarde"></body></html>
            """);
        Assert.Equal("Olá & <b>mundo</b>", data.Title); // texto puro: quem exibe escapa
        Assert.Equal("Desc linha", data.Description);
        Assert.Equal("/img.png", data.Image);
    }

    [Fact]
    public void Parser_FallsBackToTitleAndTruncates()
    {
        var data = OpenGraphParser.Parse("<title>" + new string('a', 400) + "</title>");
        Assert.Equal(OpenGraphParser.MaxTitle, data.Title!.Length);
    }

    private static LinkPreviewService Create(LinkPreviewMode mode, params int[] ports) =>
        new(Options.Create(new LinkPreviewOptions { Mode = mode, AllowedPorts = ports, TimeoutSeconds = 3 }), NullLogger<LinkPreviewService>.Instance);

    [Fact]
    public async Task Service_Off_ReturnsNull()
    {
        using var service = Create(LinkPreviewMode.Off, 80);
        Assert.Null(await service.GetAsync("http://192.168.0.1/", default));
    }

    [Fact]
    public async Task Service_Lan_NeverConnectsToLoopback()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var service = Create(LinkPreviewMode.Lan, port);

        Assert.Null(await service.GetAsync($"http://127.0.0.1:{port}/", default));
        Assert.Null(await service.GetAsync($"http://localhost:{port}/", default));
        Assert.False(listener.Pending());
    }

    [Fact]
    public async Task Service_Public_BlocksPrivateLiteral()
    {
        using var service = Create(LinkPreviewMode.Public, 80);
        Assert.Null(await service.GetAsync("http://169.254.169.254/latest/meta-data", default));
    }

    [Fact]
    public void SniffImage_RejectsSvgAndHtml()
    {
        Assert.Null(LinkPreviewService.SniffImage("<svg onload=alert(1)>"u8.ToArray()));
        Assert.Equal("image/png", LinkPreviewService.SniffImage([0x89, 0x50, 0x4E, 0x47, 0, 0, 0, 0]));
    }
}
