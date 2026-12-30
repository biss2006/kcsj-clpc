using System.Collections;
using System.Globalization;
using System.Resources;
using kcsj.I18n;
using kcsj.Services;

namespace kcsj.Tests;

public class LocalizationTests
{
    [Fact]
    public void ResourceSets_HaveSameKeys()
    {
        ResourceManager manager = new("kcsj.Resources.Strings", typeof(Localization).Assembly);
        ResourceSet? english = manager.GetResourceSet(
            CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        ResourceSet? chinese = manager.GetResourceSet(
            CultureInfo.GetCultureInfo("zh"), createIfNotExists: true, tryParents: false);

        Assert.NotNull(english);
        Assert.NotNull(chinese);

        HashSet<string> englishKeys = GetKeys(english!);
        HashSet<string> chineseKeys = GetKeys(chinese!);

        Assert.NotEmpty(englishKeys);
        Assert.True(englishKeys.SetEquals(chineseKeys),
            $"Missing in zh: {string.Join(", ", englishKeys.Except(chineseKeys))}; " +
            $"Missing in en: {string.Join(", ", chineseKeys.Except(englishKeys))}");
    }

    [Fact]
    public void SetLanguage_SwitchesOutputLanguage()
    {
        try
        {
            Localization.SetLanguage("zh-CN");
            Assert.Equal("水准网平差报告", Localization.Get("Report_Title"));
            Assert.Equal("单位权中误差：0.500000 m", Localization.Format("Report_Sigma0", "0.500000 m"));

            Localization.SetLanguage("en");
            Assert.Equal("Leveling Network Adjustment Report", Localization.Get("Report_Title"));
            Assert.Equal("Unit weight standard error: 0.500000 m", Localization.Format("Report_Sigma0", "0.500000 m"));
        }
        finally
        {
            Localization.SetLanguage("zh-CN");
        }
    }

    [Fact]
    public void Translate_ReturnsOriginalTextForNonKeys()
    {
        try
        {
            Localization.SetLanguage("zh-CN");
            Assert.Equal("文件导入", Localization.Translate("DataSource_FileImport"));
            Assert.Equal("自定义来源", Localization.Translate("自定义来源"));

            Localization.SetLanguage("en");
            Assert.Equal("File Import", Localization.Translate("DataSource_FileImport"));
            Assert.Equal("自定义来源", Localization.Translate("自定义来源"));
        }
        finally
        {
            Localization.SetLanguage("zh-CN");
        }
    }

    [Fact]
    public void UnknownKey_FallsBackToKey()
    {
        Assert.Equal("Unknown_Key", Localization.Get("Unknown_Key"));
    }

    [Fact]
    public void DataStore_SourceKeyIsLocalizedAtDisplayTime()
    {
        try
        {
            Localization.SetLanguage("zh-CN");
            DataStore.SetData(
                [new kcsj.Models.KnownPoint("BM1", 100.0)],
                [new kcsj.Models.Observation("BM1", "P", 1.0, 1.0)],
                "DataSource_ManualInput");
            Assert.Equal("手动输入", DataStore.LocalizedDataSource);

            Localization.SetLanguage("en");
            Assert.Equal("Manual Input", DataStore.LocalizedDataSource);
        }
        finally
        {
            Localization.SetLanguage("zh-CN");
            DataStore.Clear();
        }
    }

    private static HashSet<string> GetKeys(ResourceSet resourceSet)
    {
        HashSet<string> keys = [];
        foreach (DictionaryEntry entry in resourceSet)
        {
            if (entry.Key is string key)
            {
                keys.Add(key);
            }
        }

        return keys;
    }
}
