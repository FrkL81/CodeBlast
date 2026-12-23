using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBlast.Core.Services;

namespace CodeBlast.Tests;

public class UpdateCheckServiceTests
{
    private const string ValidReleaseUrl = "https://github.com/FrkL81/CodeBlast/releases/tag/v1.3.0";

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public string? LastUserAgent { get; private set; }
        public string? LastAccept { get; private set; }

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastUserAgent = request.Headers.UserAgent.ToString();
            LastAccept = request.Headers.Accept.ToString();
            return Task.FromResult(_responder(request));
        }
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static UpdateCheckService CreateService(FakeHandler handler, out HttpClient client)
    {
        client = new HttpClient(handler);
        return new UpdateCheckService(client);
    }

    [Fact]
    public async Task NewerTag_ReturnsUpdateAvailable_WithValidReleaseUrl()
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"tag_name\":\"v1.3.0\",\"html_url\":\"{ValidReleaseUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
            Assert.Equal("v1.3.0", result.LatestVersion);
            Assert.Equal(ValidReleaseUrl, result.ReleaseUrl);
            Assert.Contains("CodeBlast/", handler.LastUserAgent);
            Assert.Contains("application/vnd.github+json", handler.LastAccept);
        }
    }

    [Fact]
    public async Task SameVersionWithRevision_ReturnsUpToDate()
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"tag_name\":\"v1.2.0\",\"html_url\":\"{ValidReleaseUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0, 0));
            Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
            Assert.Null(result.ReleaseUrl);
        }
    }

    [Fact]
    public async Task OlderTag_ReturnsUpToDate()
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"tag_name\":\"v1.1.0\",\"html_url\":\"{ValidReleaseUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.UpToDate, result.Status);
        }
    }

    [Theory]
    [InlineData("v1.2.1-beta.1", "1.2.1")]
    [InlineData("v1.2.0+build.5", "1.2.0")]
    public void TryParseVersion_HandlesPreReleaseAndBuildMetadata(string raw, string expected)
    {
        Assert.True(UpdateCheckService.TryParseVersion(raw, out var parsed));
        Assert.Equal(new Version(expected), parsed);
    }

    [Fact]
    public async Task PreReleaseTag_NewerThanCurrent_ReturnsUpdateAvailable()
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"tag_name\":\"v1.2.1-beta.1\",\"html_url\":\"{ValidReleaseUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
            Assert.Equal("v1.2.1", result.LatestVersion);
        }
    }

    [Theory]
    [InlineData("https://evil.example/CodeBlast")]
    [InlineData("http://github.com/FrkL81/CodeBlast/releases/tag/v1.3.0")]
    public async Task UntrustedHtmlUrl_ReturnsErrorWithoutUrl(string unsafeUrl)
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"tag_name\":\"v1.3.0\",\"html_url\":\"{unsafeUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.Error, result.Status);
            Assert.Null(result.ReleaseUrl);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
        }
    }

    [Fact]
    public async Task MalformedTag_ReturnsError()
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"tag_name\":\"latest\",\"html_url\":\"{ValidReleaseUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.Error, result.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
        }
    }

    [Theory]
    [InlineData(403)]
    [InlineData(404)]
    public async Task HttpErrorStatus_ReturnsFriendlyError(int statusCode)
    {
        var handler = new FakeHandler(_ => JsonResponse("{}", (HttpStatusCode)statusCode));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.Error, result.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
        }
    }

    [Fact]
    public async Task HttpRequestException_ReturnsErrorWithoutThrowing()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("sin red"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.Error, result.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
        }
    }

    [Fact]
    public async Task InvalidJson_ReturnsErrorWithoutThrowing()
    {
        var handler = new FakeHandler(_ => JsonResponse("{ not valid json"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.Error, result.Status);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
        }
    }

    [Fact]
    public async Task CaseInsensitiveJsonKeys_AreAccepted()
    {
        var handler = new FakeHandler(_ => JsonResponse(
            $"{{\"TAG_NAME\":\"v1.3.0\",\"HTML_URL\":\"{ValidReleaseUrl}\"}}"));
        var service = CreateService(handler, out var client);
        using (client)
        {
            var result = await service.CheckForUpdatesAsync(new Version(1, 2, 0));
            Assert.Equal(UpdateCheckStatus.UpdateAvailable, result.Status);
            Assert.Equal("v1.3.0", result.LatestVersion);
        }
    }

    [Fact]
    public void IsAllowedReleaseUrl_ValidatesSchemeHostAndPrefix()
    {
        Assert.True(UpdateCheckService.IsAllowedReleaseUrl(ValidReleaseUrl));
        Assert.False(UpdateCheckService.IsAllowedReleaseUrl("https://evil.example/CodeBlast"));
        Assert.False(UpdateCheckService.IsAllowedReleaseUrl("http://github.com/FrkL81/CodeBlast/releases/tag/v1.3.0"));
        Assert.False(UpdateCheckService.IsAllowedReleaseUrl("https://github.com/other/repo/releases/tag/v1.3.0"));
        Assert.False(UpdateCheckService.IsAllowedReleaseUrl(null));
    }
}
