using System.Globalization;
using System.Resources;
using System.Windows.Markup;
using MicaKoma.Services;

namespace MicaKoma.Localization;

internal static class Strings
{
    private static readonly ResourceManager Resources = new("MicaKoma.Localization.Strings", typeof(Strings).Assembly);
    private static string PreferenceFile => Path.Combine(LibraryStore.Home, "language.txt");
    internal static string Preference { get; private set; } = "system";

    public static string Get(string key) => Resources.GetString(key) ?? throw new MissingManifestResourceException(key);
    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentUICulture, Get(key), args);

    internal static string Resolve(string preference, CultureInfo system)
    {
        if (preference is "zh-Hant" or "zh-Hans" or "en" or "ja") return preference;
        for (var culture = system; culture.Name.Length > 0; culture = culture.Parent)
        {
            if (culture.Name is "zh-Hant" or "zh-TW" or "zh-HK" or "zh-MO") return "zh-Hant";
            if (culture.Name is "zh-Hans" or "zh-CN" or "zh-SG") return "zh-Hans";
            if (culture.Name == "ja") return "ja";
        }
        return system.TwoLetterISOLanguageName == "zh" ? "zh-Hans" : "en";
    }

    internal static void Initialize()
    {
        try { if (File.Exists(PreferenceFile)) Preference = File.ReadAllText(PreferenceFile).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (Preference is not ("en" or "ja" or "zh-Hant" or "zh-Hans")) Preference = "system";
        var culture = CultureInfo.GetCultureInfo(Resolve(Preference, CultureInfo.CurrentUICulture));
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    internal static void SavePreference(string value)
    {
        Directory.CreateDirectory(LibraryStore.Home);
        string temp = PreferenceFile + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, value);
            File.Move(temp, PreferenceFile, true);
            Preference = value;
        }
        finally { File.Delete(temp); }
    }
}

public sealed class LocExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Strings.Get(key);
}
