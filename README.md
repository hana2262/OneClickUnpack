<p align="center">
  <img src="docs/banner.png" width="100%" alt="OneClickUnpack 一键解压器 · 拖入任意一卷，自动解开多层压缩包">
</p>

<p align="center">
  <strong>简体中文</strong> &nbsp; · &nbsp; <a href="README.en.md">English</a><br>
  <a href="https://github.com/hana2262/OneClickUnpack/releases/latest"><img alt="最新版本" src="https://img.shields.io/github/v/release/hana2262/OneClickUnpack?style=flat&amp;labelColor=243E39&amp;color=08755F"></a>
  <a href="https://github.com/hana2262/OneClickUnpack/releases"><img alt="历代 EXE 下载次数" src="https://img.shields.io/github/downloads/hana2262/OneClickUnpack/OneClickUnpack.exe?displayAssetName=false&amp;label=EXE%20downloads&amp;style=flat&amp;labelColor=243E39&amp;color=08755F"></a>
  <a href="https://github.com/hana2262/OneClickUnpack/stargazers"><img alt="GitHub Stars" src="https://img.shields.io/github/stars/hana2262/OneClickUnpack?style=flat&amp;labelColor=243E39&amp;color=08755F"></a>
</p>

解开四个 RAR 分卷，得到一个 ZIP，再解出一张 2.5 GB 的 `.jpg`？**一键解压器**会检查文件头。如果这张“图片”其实是压缩包，它就继续往里解，不用你手动改名。

<p align="center">
  <a href="https://github.com/hana2262/OneClickUnpack/releases/latest/download/OneClickUnpack.exe"><img src="docs/download.svg" width="248" alt="下载 Windows x64 版 OneClickUnpack.exe"></a><br>
  <a href="https://github.com/hana2262/OneClickUnpack/releases/latest">版本说明和 SHA-256 校验值</a> &nbsp; · &nbsp; <a href="https://github.com/hana2262/OneClickUnpack/issues/new">反馈问题</a>
</p>

只需下载 [OneClickUnpack.exe](https://github.com/hana2262/OneClickUnpack/releases/latest/download/OneClickUnpack.exe)（约 2.5 MiB），无需安装 7-Zip。支持 Windows 10 / 11 x64，需要 .NET Framework 4.8 或更高版本。程序未签名，Windows 可能提示发布者未知。

## 从第二卷开始也可以

1. 把同一组分卷放在同一文件夹，保留原文件名。
2. 拖入任意一卷，例如 `资源合集.zip.002`，点 **一键解压**。
3. 只有一条嵌套路径时，点 **打开最内层** 就能看到最终文件。原始分卷会保留。

<p align="center">
  <img src="docs/demo.gif" width="530" alt="拖入资源合集.zip.002，点击一键解压，查看速度和预计时间，四层完成后可打开最内层">
</p>

演示用的是自制样本。四个分卷中依次套着 `资源.zip`、后缀改成 `.jpg` 的 ZIP 和 `内容.zip`。为方便看清操作，部分画面延长了停留时间。[查看静态界面](docs/main.png) · [查看解压进度](docs/progress.png)

如果它帮你少点了几次鼠标，欢迎在仓库右上角点个 **Star ⭐**，下次遇到套娃包也好找回来。

## 分卷、改名包和保存位置

| 同一文件夹里的文件 | 拖入示例 | 自动找到的入口 |
| --- | --- | --- |
| `游戏.7z.001`、`游戏.7z.002` 等 | `游戏.7z.002` | `游戏.7z.001` |
| `游戏.zip.001`、`游戏.zip.002` 等 | `游戏.zip.002` | `游戏.zip.001` |
| `游戏.part01.rar`、`游戏.part02.rar` 等 | `游戏.part02.rar` | `游戏.part01.rar` |
| `游戏.rar`、`游戏.r00`、`游戏.r01` 等 | `游戏.r00` | `游戏.rar` |
| `游戏.z01`、`游戏.z02`、`游戏.zip` | `游戏.z02` | `游戏.zip` |

- **一次选了好几卷**，同一组也只解一次。缺卷时先补齐文件。可以同时选多个包，也可以拖入文件夹。程序只查找所选目录第一层，解出内容后才继续扫描子目录。
- **上次解到一张大图就停了**，可以直接把它拖进来。程序检查无后缀文件和 `.jpg`、`.jpeg`、`.png`、`.gif`、`.webp`、`.bmp`、`.txt` 的文件头，识别 ZIP、RAR 或 7Z。普通图片、文本以及 APK、JAR、PAK、DOCX 等资源文件不会因此展开。
- **默认在原包旁边新建同名文件夹**。重名时追加 `(2)`、`(3)` 等编号。想换盘，在 **保存位置** 点 **更改** 即可。临时目录也建在目标盘，完成后直接改名。
- **只想解一层**，取消勾选 **自动解压内层压缩包**。有些游戏需要原样保留 ZIP 资源文件，这时可以用这个选项。

## 四层解压能省多少读写

**减少中间文件** 默认开启。遇到外层只装了一个合适内包的情况，程序可以把数据直接传给下一层。下面这次测试跳过了三个中间包，写出的文件总大小从 **10.07 GB 降至 2.52 GB**，也省去了回读这三个包的步骤。

| 同一组四卷，解到最终文件 | 原生 7-Zip 26.06 | 一键解压器 1.2.0 |
| --- | ---: | ---: |
| 外接盘读取，内置 SSD 保存 | 142.14 秒 | **104.90 秒** |
| 内置 SSD 读写，先运行 7-Zip | 69.14 秒 | **11.66 秒** |
| 内置 SSD 读写，先运行一键解压器 | 79.27 秒 | **10.84 秒** |

这是同一台电脑上的单个样本。四层都未加密，采用存储模式，最终 401 个文件的相对路径和 SHA-256 逐一相同。其他包的耗时会随压缩算法、硬盘和系统组件变化。

<details>
<summary>查看测试方法、回退条件和进度估算方式</summary>

四个 RAR5 分卷共 2.52 GB，依次解开 RAR5、ZIP、改成 JPG 后缀的 RAR5 和 ZIP。原生 7-Zip 连续执行四次 `7z x -y -snz`，从第一次启动计到最后一次进程退出，层间自动衔接。一键解压器从点击按钮计到界面完成，包含检查和结果扫描。每轮写入独立空目录。复制输入、校验和清理不计时。表中每行各测一次，未清系统缓存，外接盘读速波动明显。读写比较按文件大小计算，未测设备物理写入量。

直接展开适用于部分未加密的 ZIP 和 RAR5 内包，外包和分卷由内置 7-Zip 处理。遇到加密、内层分卷、同名文件、内包旁还有其他文件或缺少系统组件时，程序会按需逐层解压。回退可能重新读取当前包，请为中间包预留空间。点 **查看记录** 可确认处理方式。需要保留所有中间包或精细时间戳时，关闭 **减少中间文件**。

速度和剩余时间每半秒刷新，依据最近约 3 秒的处理量估算。直接展开统计管道通过的字节，逐层解压估算 7-Zip 写出的字节。预计时间仅覆盖**当前阶段**，不包含尚未发现的内包、等待密码和收尾检查。

</details>

## 每层密码不同怎么办

打开 **常用密码库**，点 **新增**，填好名称和密码后点 **保存**。主窗口的密码框可以留空。

| 使用方式 | 设置方法 |
| --- | --- |
| 一批包用同一个密码 | 勾选 **没有关键词匹配时，用作默认密码**，只能设置一条默认密码。 |
| 某类内包有自己的密码 | 填文件名中固定出现的关键词。例如 `本体` 可以匹配 `本体.7z`，英文字母忽略大小写。 |
| 需要时自己选 | 留空关键词，不勾选默认密码。弹窗时双击左侧名称即可。 |

例如外包用 A，里面的 `本体.7z` 和更深一层的 `资源.zip` 都用 B。把 A 设为默认密码，给 B 填关键词 `本体`。程序会为 `本体.7z` 填 B，`资源.zip` 没有单独匹配时会沿用 B。

<details>
<summary>查看密码库界面、匹配顺序和旧版迁移说明</summary>

<img src="docs/passwords.png" width="638" alt="常用密码库的名称列表、关键词和默认密码设置">

主窗口手动填写的密码优先用于本次外包。内包优先用唯一匹配的关键词，其次沿用上层密码，再使用默认密码。多个关键词同时命中、没有可用密码或密码错误时，程序会请你选择或输入，不会逐个试遍密码库。选择 **跳过此包** 会保留已完成的内容。

从 1.0 升级时，旧方案中的非空密码会拆成单独条目，同一方案内重复的密码只保留一条。转换后默认供手选。仅打开密码库不会改写文件，第一次保存或删除时写入新格式，旧版不支持读取新格式。

程序通过子进程标准输入把密码传给 7-Zip，结束后清空本次输入。名称、关键词和密码通过 [Windows DPAPI 的 CurrentUser 范围](https://learn.microsoft.com/zh-cn/dotnet/api/system.security.cryptography.dataprotectionscope?view=netframework-4.8) 加密写入 `%LOCALAPPDATA%\OneClickUnpack\profiles.dat`。同一 Windows 账户下的程序也可能解密该文件，请勿共享或上传密码库。

</details>

## 安全与限制

- 请只解压可信来源的文件。工具会检查路径和本地磁盘可用空间，拒绝检测到的路径穿越、链接和备用数据流。它不会自动运行解出的游戏、安装程序或脚本，也不提供病毒扫描。
- 单次最多处理 128 个包、8 层嵌套，单个包最多 50 万个条目。遇到上限时，可以把剩余内包单独拖进来。路径过长时可改存到磁盘根目录附近。
- 直接展开的连续多层算一个阶段。失败或取消时程序会尝试清理当前临时目录，已完成的阶段会保留。如果文件被占用，可在 **查看记录** 中找到剩余临时目录。

[提交问题](https://github.com/hana2262/OneClickUnpack/issues/new)时，请写明系统和软件版本、分卷命名示例及出错层数。请把示例中的真实文件名和个人路径换掉，别贴密码、密码库或私人压缩包。

## 从源码构建

准备 Visual Studio 2022 或 Build Tools 的 .NET 桌面开发工具、.NET Framework 4.8 目标包和本地 7-Zip。在仓库根目录运行

```powershell
.\build.ps1 -Test
```

如需指定 7-Zip 路径，追加 `-SevenZip 'D:\Tools\7-Zip\7z.exe'`。脚本下载并校验固定版本的官方安装包和源码归档，输出 `artifacts\bin\OneClickUnpack.exe`。[集成测试](tests/Integration.cs)在 `artifacts\tests` 生成独立样本，不读取个人下载目录。

另外使用了 [rarfile 的 RAR 样本](https://github.com/markokr/rarfile/tree/d2f7df6fc843dae356fd6b0a85971dc36fd6e757/test/files) 和 [Apache Commons Compress 的分卷 ZIP 样本](https://github.com/apache/commons-compress/tree/2336ed171aad62d9ee93993b62149813912f9f84/src/test/resources/COMPRESS-477/split_zip_created_by_winrar) 验证传统分卷。外部样本未随仓库分发。

## 许可证与第三方组件

OneClickUnpack 自有代码采用 [MIT 许可证](LICENSE)，版权归 hana2262 所有。第三方组件保留各自的许可。

- 内置 [7-Zip 26.06](https://www.7-zip.org/) 的原版 `7z.exe` 和 `7z.dll`，版权归 Igor Pavlov 及相应贡献者所有。7-Zip 采用 GNU LGPL，部分代码另受 unRAR 条款及 BSD 许可约束。可在程序的 **关于与许可** 中查看许可全文，或查看 [7-Zip 许可](https://www.7-zip.org/license.txt) 和 [对应版本源码](https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z)。发布页也提供相同版本的源码归档。
- 直接展开可选用 Windows 系统目录内的 `archiveint.dll`（libarchive 3.8.9 或更高版本，需提供相应接口）。程序不会下载此 DLL，无需自行安装。缺少支持时仍可逐层解压。
