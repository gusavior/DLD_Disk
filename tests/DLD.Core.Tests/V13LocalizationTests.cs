using DLD.Core.Health;
using DLD.Core.Localization;
using DLD.Core.Models;
using Xunit;

namespace DLD.Core.Tests;

public sealed class V13LocalizationTests
{
    private static readonly AppLanguage[] AllConcreteLanguages =
    [
        AppLanguage.PtBr,
        AppLanguage.EnUs,
        AppLanguage.EsEs,
        AppLanguage.FrFr,
        AppLanguage.ItIt,
        AppLanguage.DeDe,
        AppLanguage.JaJp,
        AppLanguage.RuRu
    ];

    [Fact]
    public void Localization_AllEightLanguagesHaveExactKeyParityAndNonEmptyValues()
    {
        var ptKeys = DldStrings.GetKeys(AppLanguage.PtBr).OrderBy(k => k).ToArray();
        Assert.NotEmpty(ptKeys);

        foreach (AppLanguage lang in AllConcreteLanguages)
        {
            var keys = DldStrings.GetKeys(lang).OrderBy(k => k).ToArray();
            Assert.Equal(ptKeys, keys);

            foreach (string key in ptKeys)
            {
                string value = DldStrings.Get(key, lang);
                Assert.False(string.IsNullOrWhiteSpace(value), $"Empty key '{key}' for {lang}");
            }
        }
    }

    [Fact]
    public void Localization_ContainsMotivationDevAboutCardsAndVersion130()
    {
        string[] requiredKeys =
        [
            "AboutMotivationTitle",
            "AboutMotivationDesc",
            "AboutDevTitle",
            "AboutDevDesc",
            "AboutSupportKofiBtn",
            "LangFrFr",
            "LangItIt",
            "LangDeDe",
            "LangJaJp",
            "LangRuRu"
        ];

        foreach (AppLanguage lang in AllConcreteLanguages)
        {
            foreach (string key in requiredKeys)
            {
                string val = DldStrings.Get(key, lang);
                Assert.False(string.IsNullOrWhiteSpace(val), $"Missing/empty {key} in {lang}");
                Assert.NotEqual(key, val);
            }

            Assert.Contains("1.3.0", DldStrings.Get("AboutVersion", lang), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("pt", AppLanguage.PtBr, "pt-BR")]
    [InlineData("en", AppLanguage.EnUs, "en-US")]
    [InlineData("es", AppLanguage.EsEs, "es-ES")]
    [InlineData("fr", AppLanguage.FrFr, "fr-FR")]
    [InlineData("it", AppLanguage.ItIt, "it-IT")]
    [InlineData("de", AppLanguage.DeDe, "de-DE")]
    [InlineData("ja", AppLanguage.JaJp, "ja-JP")]
    [InlineData("ru", AppLanguage.RuRu, "ru-RU")]
    [InlineData("ko", AppLanguage.EnUs, "en-US")]
    public void Localization_ResolvesIsoAndCultureCorrectly(string iso, AppLanguage expectedLang, string expectedCulture)
    {
        Assert.Equal(expectedLang, DldStrings.ResolveFromIso(iso));
        Assert.Equal(expectedCulture, DldStrings.GetCulture(expectedLang).Name);
    }

    [Fact]
    public void CompositeHealthCalculator_LocalizesReadOnlyAlertInAllNewLanguages()
    {
        var smart = new SmartHealthData
        {
            Source = HealthSource.NvmeDirect,
            CriticalWarning = 0x08,
            PercentageUsed = 10,
            AvailableSpare = 100,
            AvailableSpareThreshold = 10
        };

        string ptTitle = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, 40, 15, AppLanguage.PtBr)
            .Alerts.Single(a => a.Code == "DISK_READ_ONLY").Title;

        foreach (AppLanguage lang in new[] { AppLanguage.FrFr, AppLanguage.ItIt, AppLanguage.DeDe, AppLanguage.JaJp, AppLanguage.RuRu })
        {
            var result = CompositeHealthCalculator.Evaluate(smart, DiskMediaKind.Ssd, false, 40, 15, lang);
            var alert = Assert.Single(result.Alerts, a => a.Code == "DISK_READ_ONLY");
            Assert.NotEqual(ptTitle, alert.Title);
            Assert.False(string.IsNullOrWhiteSpace(alert.Message));
        }
    }
}
