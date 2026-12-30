using System.Runtime.CompilerServices;
using kcsj.I18n;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace kcsj.Tests;

internal static class TestSetup
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        // 现有测试断言基于中文输出，固定默认语言确保跨平台/CI 下结果确定。
        Localization.SetLanguage("zh-CN");
    }
}
