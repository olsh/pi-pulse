using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace PiPulse.Core;

public sealed class ReceiverOptions
{
    public int Port { get; }
    public string? Token { get; }
    public IPAddress? HttpsAddress { get; }
    public string? CertificatePath { get; }
    public string? CertificatePassword { get; }

    private ReceiverOptions(int port, string? token, IPAddress? address, string? path, string? password)
    {
        Port = port;
        Token = token;
        HttpsAddress = address;
        CertificatePath = path;
        CertificatePassword = password;
    }

    public static ReceiverOptions FromEnvironment(Func<string, string?>? read = null)
    {
        read ??= System.Environment.GetEnvironmentVariable;
        var portText = read("PI_PULSE_PORT");
        var port = 47832;
        if (!string.IsNullOrEmpty(portText) &&
            (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
            throw new InvalidOperationException("PI_PULSE_PORT must be between 1 and 65535.");

        var token = read("PI_PULSE_TOKEN");
        if (!string.IsNullOrEmpty(token) && (token.Length is < 32 or > 256 || token.Any(c => c is < '!' or > '~')))
            throw new InvalidOperationException("PI_PULSE_TOKEN must be 32–256 printable ASCII characters without spaces.");
        if (token == "") token = null;

        var addressText = read("PI_PULSE_HTTPS_ADDRESS");
        var path = read("PI_PULSE_CERT_PATH");
        var password = read("PI_PULSE_CERT_PASSWORD");
        if (string.IsNullOrEmpty(addressText) && string.IsNullOrEmpty(path) && string.IsNullOrEmpty(password))
            return new(port, token, null, null, null);

        if (!IPAddress.TryParse(addressText, out var address) || !IsPrivateV4(address))
            throw new InvalidOperationException("PI_PULSE_HTTPS_ADDRESS must be a specific private IPv4 address.");
        if (token == null || string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Guest HTTPS requires PI_PULSE_TOKEN and PI_PULSE_CERT_PATH.");
        return new(port, token, address, path, password);
    }

    private static bool IsPrivateV4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168;
    }
}

public sealed class Receiver : IAsyncDisposable
{
    private const int BodyLimit = 4096;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private readonly WebApplication _app;
    private readonly X509Certificate2Collection? _certificates;

    public Receiver(ReceiverOptions options, SessionStore store)
    {
        byte[]? authHash = options.Token is { } token ? Hash("Bearer " + token) : null;
        try
        {
            X509Certificate2? leaf = null;
            var chain = new X509Certificate2Collection();
            if (options.HttpsAddress != null)
            {
                // Windows Schannel needs a user key handle, not an ephemeral private key.
                _certificates = X509CertificateLoader.LoadPkcs12CollectionFromFile(
                    options.CertificatePath!, options.CertificatePassword, X509KeyStorageFlags.UserKeySet);
                leaf = _certificates.Cast<X509Certificate2>().SingleOrDefault(cert => cert.HasPrivateKey)
                    ?? throw new InvalidOperationException("PI_PULSE_CERT_PATH must contain one server certificate with a private key.");
                foreach (var cert in _certificates)
                    if (cert != leaf && !cert.SubjectName.RawData.AsSpan().SequenceEqual(cert.IssuerName.RawData))
                        chain.Add(cert);
            }

            // No default ASP.NET endpoint/config sources. Only the bindings below are allowed.
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { Args = [] });
            builder.WebHost.UseKestrel(server =>
            {
                server.AddServerHeader = false;
                server.Limits.MaxRequestBodySize = BodyLimit;
                server.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
                server.Listen(IPAddress.Loopback, options.Port);
                if (options.HttpsAddress != null)
                    server.Listen(options.HttpsAddress, options.Port, listen => listen.UseHttps(https =>
                    {
                        https.ServerCertificate = leaf;
                        https.ServerCertificateChain = chain;
                    }));
            });
            builder.Services.AddRouting();
            _app = builder.Build();

            _app.MapGet("/health", (HttpRequest request) =>
                AllowedHost(request) ? Results.NoContent() : Results.BadRequest());

            _app.MapPost("/v1/snapshot", async (HttpRequest request) =>
            {
                if (!AllowedHost(request)) return Results.BadRequest();
                if (authHash != null && (request.Headers.Authorization.Count != 1 ||
                    !CryptographicOperations.FixedTimeEquals(authHash, Hash(request.Headers.Authorization.ToString()))))
                    return Results.Unauthorized();

                if (!request.HasJsonContentType()) return Results.StatusCode(415);
                if (request.ContentLength > BodyLimit) return Results.StatusCode(413);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(request.HttpContext.RequestAborted);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                Snapshot? snapshot;
                try
                {
                    snapshot = await JsonSerializer.DeserializeAsync<Snapshot>(request.Body, Json, timeout.Token);
                }
                catch (JsonException) { return Results.BadRequest(); }
                catch (BadHttpRequestException error) { return Results.StatusCode(error.StatusCode); }
                catch (OperationCanceledException) { return Results.StatusCode(408); }

                if (snapshot is null || !snapshot.IsValid()) return Results.BadRequest();
                return store.Accept(snapshot) ? Results.NoContent() : Results.StatusCode(503);
            });
        }
        catch
        {
            DisposeCertificates();
            throw;
        }
    }

    public Task StartAsync(CancellationToken cancellationToken = default) => _app.StartAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await _app.StopAsync(timeout.Token); }
        finally
        {
            try { await _app.DisposeAsync(); }
            finally { DisposeCertificates(); }
        }
    }

    private void DisposeCertificates()
    {
        if (_certificates == null) return;
        foreach (var certificate in _certificates) certificate.Dispose();
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static bool AllowedHost(HttpRequest request) =>
        request.IsHttps || request.Host.Host is "127.0.0.1" or "localhost";
}
