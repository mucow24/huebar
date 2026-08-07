using System.Net;
using HueBar.Core;

namespace HueBar.Tests;

/// <summary>
/// A fake <see cref="HttpMessageHandler"/> so <see cref="HueBar.Core.HueClient"/> can be
/// exercised end-to-end against canned bridge responses, and so tests can assert on the
/// exact request (method, URL, body, headers) the client sent.
/// </summary>
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage> _responder;

    /// <summary>Every request the handler saw, with its body already read, in order.</summary>
    public List<CapturedRequest> Requests { get; } = new();

    private StubHttpMessageHandler(Func<HttpResponseMessage> responder) => _responder = responder;

    /// <summary>Always replies with the given body (HTTP 200 by default). A fresh response per
    /// request, because the client disposes each one it receives.</summary>
    public static StubHttpMessageHandler AlwaysReturns(string body, HttpStatusCode status = HttpStatusCode.OK)
        => new(() => new HttpResponseMessage(status) { Content = new StringContent(body) });

    /// <summary>
    /// Replies with each body in turn, then repeats the last one. Needed because some v2 reads take
    /// two hops — the bridge resource names a device, and the friendly name lives on the device — so
    /// a single canned response cannot exercise them.
    /// </summary>
    public static StubHttpMessageHandler Returns(params string[] bodies)
    {
        int next = 0;
        return new(() =>
        {
            var body = bodies[Math.Min(next, bodies.Length - 1)];
            next++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        });
    }

    /// <summary>Throws, simulating a network failure / unreachable host.</summary>
    public static StubHttpMessageHandler AlwaysThrows()
        => new(() => throw new HttpRequestException("simulated network failure"));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        request.Headers.TryGetValues("hue-application-key", out var keys);
        Requests.Add(new CapturedRequest(
            request.Method,
            request.RequestUri!,
            body,
            keys?.FirstOrDefault()));
        cancellationToken.ThrowIfCancellationRequested();
        return _responder();
    }

    /// <summary>A client bound to a bridge, as the app uses it.</summary>
    public HueClient NewClient(string address = "10.0.0.5", string applicationKey = "USERKEY")
        => new(new HttpClient(this), address, applicationKey);

    /// <summary>A client for the two operations that precede having a key: discovery and pairing.</summary>
    public HueClient NewUnauthenticatedClient() => HueClient.Unauthenticated(new HttpClient(this));

    /// <param name="ApplicationKey">The <c>hue-application-key</c> header, or null if absent.
    /// Captured because in v2 the key is a header rather than part of the path, so it is no longer
    /// visible in <paramref name="Uri"/> — and "we forgot to send it" would otherwise be invisible
    /// to a test that only checks the URL.</param>
    internal sealed record CapturedRequest(
        HttpMethod Method,
        Uri Uri,
        string Body,
        string? ApplicationKey);
}
