using System;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace kcsj.I18n;

/// <summary>
/// XAML 标记扩展：{loc:Loc Semantic_Key}，语言切换时自动刷新绑定。
/// </summary>
public sealed class LocExtension : MarkupExtension
{
    public LocExtension()
    {
    }

    public LocExtension(string key)
    {
        Key = key;
    }

    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]")
        {
            Source = Localization.Instance,
            Mode = BindingMode.OneWay
        };
}
