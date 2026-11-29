using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text;
using MicaKoma.Localization;

internal static class Languages
{
    public static void Verify()
    {
        var resources = new ResourceManager("MicaKoma.Localization.Strings", typeof(Strings).Assembly);
        var english = resources.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        foreach (var tag in new[] { "zh-Hant", "zh-Hans", "ja" })
        {
            var translated = resources.GetResourceSet(CultureInfo.GetCultureInfo(tag), true, false)
                ?? throw new InvalidOperationException($"Missing language: {tag}");
            foreach (DictionaryEntry entry in english)
            {
                var text = translated.GetString((string)entry.Key)
                    ?? throw new InvalidOperationException($"Missing {tag} translation: {entry.Key}");
                if (CompositeFormat.Parse(text).MinimumArgumentCount != CompositeFormat.Parse((string)entry.Value!).MinimumArgumentCount)
                    throw new InvalidOperationException($"Invalid {tag} placeholders: {entry.Key}");
            }
        }
        foreach (var (system, expected) in new[] { ("zh-HK", "zh-Hant"), ("zh-TW", "zh-Hant"),
            ("zh-SG", "zh-Hans"), ("zh-CN", "zh-Hans"), ("ja-JP", "ja"), ("de-DE", "en") })
        {
            var culture = CultureInfo.GetCultureInfo(system);
            if (Strings.Resolve("system", culture) != expected || Strings.Resolve("en", culture) != "en")
                throw new InvalidOperationException($"Language preference: {system}");
        }
        Console.WriteLine("Passed: language resources, format placeholders, system language and explicit preference.");
    }
}
