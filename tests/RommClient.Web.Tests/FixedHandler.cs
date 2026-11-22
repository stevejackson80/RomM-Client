using System.Net;

namespace RommClient.Web.Tests;

/// <summary>Answers every request with the same text (the release list), and counts them.</summary>
internal sealed class FixedHandler(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
{
    public int Requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Requests);
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
