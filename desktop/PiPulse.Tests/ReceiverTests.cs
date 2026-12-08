using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using PiPulse.Core;

namespace PiPulse.Tests;

public class ReceiverTests
{
    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("8.8.8.8")]
    [InlineData("127.0.0.1")]
    [InlineData("::")]
    public void RejectsInvalidGuestAddress(string address)
    {
        foreach (var setting in new[] { "PI_PULSE_HTTP_ADDRESS", "PI_PULSE_HTTPS_ADDRESS" })
        {
            string? Read(string name) => name == setting ? address : null;
            Assert.Throws<InvalidOperationException>(() => ReceiverOptions.FromEnvironment(Read));
        }
    }

    [Theory]
    [InlineData("192.168.1.010")]
    [InlineData("0xc0a80108")]
    [InlineData("192.168.264")]
    public void RejectsNoncanonicalLanHttpAddresses(string address)
    {
        string? Read(string name) => name == "PI_PULSE_HTTP_ADDRESS" ? address : null;
        Assert.Throws<InvalidOperationException>(() => ReceiverOptions.FromEnvironment(Read));
    }

    [Fact]
    public void GuestHttpIsOptInAndDoesNotRequireTokenOrCertificate()
    {
        var defaults = ReceiverOptions.FromEnvironment(_ => null);
        Assert.Null(defaults.HttpAddress);
        Assert.Null(defaults.HttpsAddress);

        string? Read(string name) => name == "PI_PULSE_HTTP_ADDRESS" ? "192.168.1.2" : null;
        var options = ReceiverOptions.FromEnvironment(Read);
        Assert.Equal(IPAddress.Parse("192.168.1.2"), options.HttpAddress);
        Assert.Null(options.HttpsAddress);
        Assert.Null(options.Token);
        Assert.Null(options.CertificatePath);
    }

    [Theory]
    [InlineData("PI_PULSE_HTTPS_ADDRESS", "192.168.1.3")]
    [InlineData("PI_PULSE_CERT_PATH", "test.pfx")]
    [InlineData("PI_PULSE_TOKEN", "0123456789abcdef0123456789abcdef")]
    public void RejectsConflictingLanHttpSettings(string key, string value)
    {
        string? Read(string name) => name == "PI_PULSE_HTTP_ADDRESS" ? "192.168.1.2" : name == key ? value : null;
        var error = Assert.Throws<InvalidOperationException>(() => ReceiverOptions.FromEnvironment(Read));
        Assert.StartsWith("PI_PULSE_HTTP_ADDRESS", error.Message);
    }

    [Fact]
    public void GuestHttpsRequiresTokenAndCertificate()
    {
        string? Read(string name) => name == "PI_PULSE_HTTPS_ADDRESS" ? "192.168.1.2" : null;
        Assert.Throws<InvalidOperationException>(() => ReceiverOptions.FromEnvironment(Read));
    }

    [Fact]
    public async Task LoopbackReceiverValidatesAuthHostAndPayload()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        string? Read(string name) => name switch
        {
            "PI_PULSE_PORT" => port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "PI_PULSE_TOKEN" => token,
            _ => null,
        };

        var store = new SessionStore();
        await using var receiver = new Receiver(ReceiverOptions.FromEnvironment(Read), store);
        await receiver.StartAsync(timeout.Token);
        using var client = new HttpClient();
        client.BaseAddress = new Uri($"http://127.0.0.1:{port}");

        using var health = await client.GetAsync("/health", timeout.Token);
        Assert.Equal(HttpStatusCode.NoContent, health.StatusCode);
        using var unexpectedHost = new HttpRequestMessage(HttpMethod.Get, "/health");
        unexpectedHost.Headers.Host = "unexpected.invalid";
        using var badHost = await client.SendAsync(unexpectedHost, timeout.Token);
        Assert.Equal(HttpStatusCode.BadRequest, badHost.StatusCode);

        var snapshot = new Snapshot(Guid.NewGuid(), 1, "Project", "Host", "ready", null, false);
        using var unauthorized = await client.PostAsJsonAsync("/v1/snapshot", snapshot, timeout.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Empty(
            store.Read()
                .Rows);

        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var good = await client.PostAsJsonAsync("/v1/snapshot", snapshot, timeout.Token);
        Assert.Equal(HttpStatusCode.NoContent, good.StatusCode);
        var legacyRow = Assert.Single(
            store.Read()
                .Rows);
        Assert.Equal(snapshot.InstanceId, legacyRow.InstanceId);
        Assert.Null(legacyRow.DirectorySubtitle);

        const string directory = "pi-pulse % café";
        const string directoryHeader = "Pi-Pulse-Directory";
        client.DefaultRequestHeaders.Add(directoryHeader, Uri.EscapeDataString(directory));
        using var named = await client.PostAsJsonAsync(
            "/v1/snapshot",
            snapshot with { Sequence = 2, Title = "Redesign the panel" },
            timeout.Token);
        Assert.Equal(HttpStatusCode.NoContent, named.StatusCode);
        Assert.Equal(
            directory,
            Assert.Single(
                    store.Read()
                        .Rows)
                .DirectorySubtitle);

        using var unnamed = await client.PostAsJsonAsync(
            "/v1/snapshot",
            snapshot with { Sequence = 3, Title = directory },
            timeout.Token);
        Assert.Equal(HttpStatusCode.NoContent, unnamed.StatusCode);
        Assert.Null(
            Assert.Single(
                    store.Read()
                        .Rows)
                .DirectorySubtitle);
        client.DefaultRequestHeaders.Remove(directoryHeader);

        long sequence = 3;
        foreach (var badDirectory in new[]
                     { @"C:\private\pi-pulse", "/private/pi-pulse", "bad\nname", new string('x', 161) })
        {
            client.DefaultRequestHeaders.Add(directoryHeader, Uri.EscapeDataString(badDirectory));
            using var ignored = await client.PostAsJsonAsync(
                "/v1/snapshot",
                snapshot with { Sequence = ++sequence },
                timeout.Token);
            Assert.Equal(HttpStatusCode.NoContent, ignored.StatusCode);
            Assert.Null(
                Assert.Single(
                        store.Read()
                            .Rows)
                    .Directory);
            client.DefaultRequestHeaders.Remove(directoryHeader);
        }

        using var invalid = await client.PostAsJsonAsync(
            "/v1/snapshot",
            snapshot with { State = "ask" },
            timeout.Token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var unknown = await client.PostAsJsonAsync(
            "/v1/snapshot",
            new { unknown = "not display metadata" },
            timeout.Token);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        using var tooLarge = await client.PostAsJsonAsync(
            "/v1/snapshot",
            snapshot with { Title = new string('x', 5_000) },
            timeout.Token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
    }
}
