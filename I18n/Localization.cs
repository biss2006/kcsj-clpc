using System;
using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace kcsj.I18n;

/// <summary>
/// 运行时本地化服务：所有界面与日志文本通过英文语义键从资源文件读取。
/// </summary>
public sealed class Localization : INotifyPropertyChanged
{
    private static readonly ResourceManager ResourceManager =
        new("kcsj.Resources.Strings", typeof(Localization).Assembly);

    private static CultureInfo currentCulture = CultureInfo.CurrentUICulture;

    public static Localization Instance { get; } = new();

    private Localization()
    {
    }

    public static CultureInfo CurrentCulture => currentCulture;

    public static string CurrentLanguage => currentCulture.Name;

    public string this[string key] => Get(key);

    public event PropertyChangedEventHandler? PropertyChanged;

    public static event EventHandler? LanguageChanged;

    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return key;
        }

        string? value = ResourceManager.GetString(key, currentCulture);
        if (value is not null)
        {
            return value;
        }

        value = ResourceManager.GetString(key, CultureInfo.InvariantCulture);
        return value ?? key;
    }

    public static string Format(string key, params object?[] args) =>
        string.Format(currentCulture, Get(key), args);

    /// <summary>
    /// 如果 <paramref name="value"/> 是资源键则返回当前语言文本，否则原样返回。
    /// 用于数据来源等可能在运行时切换语言的持久化值。
    /// </summary>
    public static string Translate(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        string? localized = ResourceManager.GetString(value, currentCulture);
        return localized ?? value;
    }

    public static void SetLanguage(string cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName))
        {
            throw new ArgumentException(Get("Error_LanguageNameEmpty"), nameof(cultureName));
        }

        SetLanguage(CultureInfo.GetCultureInfo(cultureName));
    }

    public static void SetLanguage(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        currentCulture = culture;
        Instance.PropertyChanged?.Invoke(
            Instance,
            new PropertyChangedEventArgs(string.Empty));
        Instance.PropertyChanged?.Invoke(
            Instance,
            new PropertyChangedEventArgs("Item"));
        Instance.PropertyChanged?.Invoke(
            Instance,
            new PropertyChangedEventArgs("Item[]"));
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }
}
