namespace AFMReforge.Adapter.AFM;

/// <summary>
/// Rejects every request before it reaches the network. The HTTP clients handed to
/// AFM Core are used only for uploads, so this keeps captured market data local.
/// Reference-data downloads use a separate client and are not affected.
/// </summary>
public sealed class BlockedUploadHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
        => Task.FromException<HttpResponseMessage>(
            new HttpRequestException("Outbound upload is blocked by AFM Reforge."));
}
