# 水准网平差程序

基于 .NET 11 与 Avalonia 12 的跨平台桌面应用，可在 Windows、macOS 和 Linux 上运行。

## 运行

```powershell
dotnet run --project kcsj.csproj
```

运行自动化测试：

```powershell
dotnet test tests/kcsj.Tests/kcsj.Tests.csproj
```

## 国际化

界面、对话框、日志、报告与异常消息中的中文均已替换为英文语义键，所有中文和英文文案集中存放在语言资源文件中：

- `Resources/Strings.resx`：英文（中性资源）
- `Resources/Strings.zh.resx`：中文

代码通过 `I18n/Localization` 提供的 `Localization.Get`、`Localization.Format` 与 `Localization.Translate` 读取文案，XAML 使用 `{loc:Loc 语义键}` 标记扩展并支持运行时刷新。主界面菜单“语言 / Language”可在中文与 English 之间切换，状态栏与界面文本会同步更新。自动化测试固定使用 `zh-CN`，保证输出断言稳定。

## 算法说明

- 采用间接平差模型 `v = Bx - L`、`N = BᵀPB`、`x = N⁻¹W`
- 法方程使用列尺度化 Cholesky 分解求解，并进行秩亏/病态检查
- 默认按水准路线长度定权 `p = 1 / S`（S 单位 km），界面和 API 均可选择按测站数定权、等权或自定义权
- 支持 Huber、Tukey 双权抗差估计（IRLS），自动降低疑似粗差观测的权重
- 输出每条观测的基准权、有效权、抗差因子、改正数、平差后高差、残差协因数、冗余度贡献和标准化残差
- 数据检查会按当前定权模型校验测站数或自定义权是否齐全
- 自动进行闭合环闭合差、已知点附合路线不符值检核，并对超限标准化残差给出粗差提示
- 自动计算单位权中误差、未知点高程中误差、平差后高差中误差、最弱点，并提供协因数阵、协方差阵和任意两点相对高程中误差计算

## 发布

以下命令生成依赖目标计算机 .NET 11 运行时的发布包：

```powershell
dotnet publish kcsj.csproj -c Release -r win-x64 --self-contained false
dotnet publish kcsj.csproj -c Release -r linux-x64 --self-contained false
dotnet publish kcsj.csproj -c Release -r osx-x64 --self-contained false
```

如需不依赖目标计算机预装 .NET，将 `--self-contained false` 改为 `--self-contained true`。

## 自动构建与发布

项目使用 GitHub Actions 自动构建以下平台的自包含发布包：

- Windows：`win-x64`、`win-arm64`
- Linux：`linux-x64`、`linux-arm64`
- macOS：`osx-x64`（Intel）、`osx-arm64`（Apple Silicon）

推送到 `master`/`main` 分支、提交或更新拉取请求以及手动触发工作流时，会自动构建各平台并上传构建产物。推送以 `v` 开头的版本标签会额外创建 GitHub Release，包含各平台发布包及 `SHA256SUMS.txt` 校验文件。

正式版本使用不带预发布后缀的标签：

```powershell
git tag v1.2.3
git push origin v1.2.3
```

包含 `-` 后缀的 SemVer 标签会自动创建 Pre-release：

```powershell
git tag v1.3.0-rc.1
git push origin v1.3.0-rc.1
```

## 输入格式

已知点文件每行包含点名和高程：

```text
BM1 100.0000
```

观测文件每行包含起点、终点、高差、距离（km），可选填写测站数和自定义权：

```text
BM1 P1 1.2345 2.5
BM1 P1 1.2345 2.5 12
BM1 P1 1.2345 2.5 12 0.8
BM1 P1 1.2345 2.5 - 0.8
```

字段可以使用空格、Tab、英文逗号或中文逗号分隔。空行以及以 `#` 或 `//` 开头的行会被忽略。距离单位为 km，用于按路线长度定权；第五列测站数用于按测站数定权；第六列自定义权用于按自定义权定权；不需要填写的可选列可以用 `-` 占位。
