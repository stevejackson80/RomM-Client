using System.Net;

namespace RommFrontend.Core.Api;

/// <summary>The RomM server could not be reached or answered with an error; carries the status code when there was one.</summary>
public sealed class RommApiException(string message, HttpStatusCode? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    public HttpStatusCode? StatusCode { get; } = status;
}
