using System.Net.Http;
using System.Threading.Tasks;
using AFMReforge.Adapter.AFM;

namespace AFMReforge.Adapter.AFM.Tests;

public sealed class BlockedUploadHandlerTests
{
    [Fact]
    public async Task RejectsUploadChallengeRequest()
    {
        using var client = new HttpClient(new BlockedUploadHandler());

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync("https://upload.invalid/pow"));
    }

    [Fact]
    public async Task RejectsUploadPostRequest()
    {
        using var client = new HttpClient(new BlockedUploadHandler());

        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.PostAsync("https://upload.invalid/pow/marketorders.ingest", new StringContent("x")));
    }
}
