using System.Net;
using System.Net.Http;
using System.Text.Json;
using MicaKoma.Services;
using MicaKoma.ViewModels;

internal static class Updates
{
    private sealed class ReleaseHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string Tag { get; set; } = "v99.0.0";
        public HttpStatusCode Code { get; set; } = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(Code)
            { Content = new StringContent(JsonSerializer.Serialize(new { tag_name = Tag })) });
        }
    }

    public static async Task Verify()
    {
        var store = new LibraryStore();
        using var handler = new ReleaseHandler();
        using var http = new HttpClient(handler);
        var updates = new UpdateViewModel(store, http);
        await updates.CheckAsync(automatic: true);
        if (updates.Automatic || handler.Calls != 0) throw new InvalidOperationException("Startup opt-in");
        updates.SetAutomatic(true);
        await updates.CheckAsync(automatic: true);
        var restarted = new UpdateViewModel(store, http);
        await restarted.CheckAsync(automatic: true);
        if (!restarted.Available || handler.Calls != 1) throw new InvalidOperationException("Daily check and cached badge");
        handler.Tag = "v" + UpdateViewModel.Installed;
        await restarted.CheckAsync();
        if (restarted.Available || handler.Calls != 2) throw new InvalidOperationException("Manual refresh");
        handler.Code = HttpStatusCode.ServiceUnavailable;
        await restarted.CheckAsync();
        if (restarted.Checking || restarted.Status != MicaKoma.Localization.Strings.Get("CheckFailed")) throw new InvalidOperationException("Offline status");
        Console.WriteLine("Passed: update opt-in, daily limit, restart, manual check and service failure.");
    }
}
