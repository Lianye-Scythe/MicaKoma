using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using MicaKoma.Services;
using Microsoft.Data.Sqlite;

namespace MicaKoma.ViewModels;

internal sealed partial class UpdateViewModel : ObservableObject
{
    public const string Repository = "https://github.com/Lianye-Scythe/MicaKoma";
    private const string Endpoint = "https://api.github.com/repos/Lianye-Scythe/MicaKoma/releases/latest";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly LibraryStore store;
    private readonly HttpClient http;
    public static Version Installed { get; } = Version.Parse(typeof(UpdateViewModel).Assembly.GetName().Version!.ToString(3));
    public string Identity => $"版本 {Installed}　·　作者 {typeof(UpdateViewModel).Assembly.GetCustomAttribute<AssemblyCompanyAttribute>()!.Company}";

    [ObservableProperty] private bool automatic;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanCheck))] private bool checking;
    [ObservableProperty] private string status = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SidebarLabel))] private bool available;
    public bool CanCheck => !Checking;
    public string SidebarLabel => Available ? "關於與更新　·　有新版" : "關於與更新";

    public UpdateViewModel(LibraryStore store, HttpClient? http = null)
    {
        this.store = store;
        this.http = http ?? Client;
        var settings = store.LoadUpdateSettings();
        automatic = settings.Enabled;
        if (Version.TryParse(settings.Latest, out var cached) && cached > Installed) ShowVersion(cached);
    }

    public void SetAutomatic(bool enabled)
    {
        try { store.SetAutomaticUpdates(enabled); Automatic = enabled; }
        catch (SqliteException) { Status = "無法儲存更新設定。"; OnPropertyChanged(nameof(Automatic)); }
    }

    public async Task CheckAsync(bool automatic = false)
    {
        if (Checking || (automatic && !Automatic)) return;
        try
        {
            if (automatic && !store.ClaimStartupCheck(DateOnly.FromDateTime(DateTime.Now).DayNumber)) return;
            Checking = true;
            Status = "正在向 GitHub 查詢…";
            using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
            request.Headers.UserAgent.ParseAdd($"MicaKoma/{Installed}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (data.RootElement.ValueKind != JsonValueKind.Object || !data.RootElement.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String
                || !Version.TryParse(tag.GetString()?.TrimStart('v'), out var latest))
                throw new JsonException();
            ShowVersion(latest);
            store.CacheRelease(latest.ToString());
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        { Status = "無法取得 GitHub 版本資訊，請稍後再試。"; }
        catch (SqliteException) { Status = "無法儲存更新檢查資訊。"; }
        finally { Checking = false; }
    }

    private void ShowVersion(Version latest)
    {
        Available = latest > Installed;
        Status = Available ? $"有新版本 {latest} 可供下載。" : "目前已是最新版本。";
    }
}
