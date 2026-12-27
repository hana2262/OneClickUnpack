# 一键解压器 · OneClickUnpack

把同一组分卷放在一起，拖进任意一卷，点 **一键解压**。程序会找到入口，继续解开里面的压缩包。只有一条嵌套路径时，完成后可以直接 **打开最内层**。

**[下载 Windows x64 单文件版](https://github.com/hana2262/OneClickUnpack/releases/latest/download/OneClickUnpack.exe)**　·　[版本记录和校验值](https://github.com/hana2262/OneClickUnpack/releases/latest)

适用于安装了 .NET Framework 4.8 或更高版本的 64 位 Windows 10 / 11。只需下载 `OneClickUnpack.exe`，无需另装 7-Zip。程序未做代码签名，Windows 可能提示发布者未知。

<img src="docs/main.png" width="598" alt="一键解压器主界面，可选择压缩包、文件夹、保存位置和常用密码库">

## 分卷怎么选

| 下载到的文件 | 拖进去的文件 | 程序会找到 |
| --- | --- | --- |
| `游戏.7z.001`、`游戏.7z.002` 等 | `游戏.7z.002` | `游戏.7z.001` |
| `游戏.zip.001`、`游戏.zip.002` 等 | 任意一卷 | `游戏.zip.001` |
| `游戏.part01.rar`、`游戏.part02.rar` 等 | 任意一卷 | `游戏.part01.rar` |
| `游戏.rar`、`游戏.r00`、`游戏.r01` 等 | `游戏.r00` | `游戏.rar` |
| `游戏.z01`、`游戏.z02`、`游戏.zip` | `游戏.z02` | `游戏.zip` |

- 缺卷时先把文件下齐，保留原文件名。选中整组也只解压一次。
- 如果之前解到一个很大的 `.jpg` 就停止了，可以把这个文件直接拖进新版，无需改名或重解前几层。
- 程序会检查无后缀文件和 `.jpg`、`.jpeg`、`.png`、`.gif`、`.webp`、`.bmp`、`.txt` 文件的开头。识别到 RAR、ZIP 或 7Z 的文件头后会交给 7-Zip 验证，在记录中注明实际格式。普通图片、文本以及 APK、JAR、PAK、DOCX 等资源文件不会因此被展开。
- 可一次选择多个压缩包。拖入文件夹时只找该目录第一层的包，避免误扫整个下载目录。解出的内容会继续扫描子目录。
- 想只解一层，可以取消勾选 **自动解压内层压缩包**。有些游戏本身会用 ZIP 存放运行资源，保留原包有助于保持文件结构。

## 怎么让程序自动填密码

打开 **常用密码库**，点 **新增**，填写密码和便于辨认的名称，点 **保存**。可以连续添加多条，保存后点 **关闭**。平时把主窗口的密码框留空即可。

| 想怎么使用 | 设置方法 |
| --- | --- |
| 每次都用同一个密码 | 勾选 **没有关键词匹配时，用作默认密码**。只能有一条默认密码。 |
| 某类压缩包有自己的密码 | 填入文件名中固定出现的关键词。例如填 `StudioA`，即可匹配 `StudioA_游戏.part1.rar`，忽略英文字母大小写。 |
| 只在需要时手动选择 | 将关键词留空，不勾选默认密码。弹窗时双击左侧名称即可。 |

<img src="docs/passwords.png" width="638" alt="常用密码库，左侧显示名称和规则，右侧可修改密码、文件名关键词或默认设置">

例如，外包用 A，里面的 `本体.7z` 和 `资源.zip` 都用 B。把 A 设置为默认密码，给 B 填关键词 `本体`。程序会按文件名给 `本体.7z` 填 B，`资源.zip` 没有单独匹配时会沿用 B。无需指定第几层。

主窗口直接填写的密码优先用于本次的外包。内包优先用唯一匹配的关键词，其次沿用上层密码，再使用默认密码。多条规则同时命中、没有可用密码或密码错误时，程序会请你选择或输入，不会逐个试遍密码库。选择 **跳过此包** 会保留已解完的内容。

**从 1.0 升级**时，旧方案中的非空密码会拆成单独条目，同一方案内重复的密码只保留一条。转换后的密码默认供手选，可自行指定关键词或默认密码。仅打开密码库不会改写文件，第一次保存或删除时会写入新格式，旧版不支持读取新格式。

密码通过子进程标准输入传给 7-Zip。任务结束后会清空本次输入。已保存的名称、关键词和密码通过 [Windows DPAPI 的 CurrentUser 范围](https://learn.microsoft.com/zh-cn/dotnet/api/system.security.cryptography.dataprotectionscope?view=netframework-4.8) 加密写入 `%LOCALAPPDATA%\OneClickUnpack\profiles.dat`。同一 Windows 账户下的程序也可能解密该文件，请勿共享账户或上传密码库。

## 结果和限制

- 默认在压缩包旁新建同名文件夹，重名时追加 `(2)`、`(3)` 等编号。原始分卷和中间压缩包都保留，请为每一层留足磁盘空间。
- 每层先解到临时目录，成功后再改名。失败或取消时尝试清理当前临时目录，已成功的层会保留。若文件被占用，可在 **查看记录** 中找到剩余临时目录。路径过长时可改存到磁盘根目录附近。
- 支持 ZIP、7Z、RAR。每次最多处理 128 个包、8 层嵌套，单个包最多 50 万个条目。遇到上限，可以把剩余内包单独拖进来。进度条表示当前压缩包的进度。
- 程序检查文件路径和本地磁盘的可用空间，拒绝检测到的路径穿越、链接及备用数据流。请只解压可信来源的文件。工具不会自动运行解出的游戏、安装程序或脚本，也不提供病毒扫描。

## 从源码构建

使用 Visual Studio 2022 或 Build Tools 的 .NET 桌面开发工具、.NET Framework 4.8 目标包和本地 7-Zip。进入仓库根目录后执行

```powershell
.\build.ps1 -Test
```

如果 7-Zip 安装在其他目录，使用 `-SevenZip 'D:\Tools\7-Zip\7z.exe'` 指定。脚本下载并校验固定版本的官方安装包和源码归档，提取所需文件后编译。输出为 `artifacts\bin\OneClickUnpack.exe`。测试在 `artifacts\tests` 中生成独立样本，不读取个人下载目录。

`tests/Integration.cs` 覆盖分卷去重、改名包识别、普通资源跳过、多层密码、密码库读写、缺卷、损坏、取消、越界路径及原件完整性。另用 [rarfile 的 RAR 样本](https://github.com/markokr/rarfile/tree/d2f7df6fc843dae356fd6b0a85971dc36fd6e757/test/files) 和 [Apache Commons Compress 的分卷 ZIP 样本](https://github.com/apache/commons-compress/tree/2336ed171aad62d9ee93993b62149813912f9f84/src/test/resources/COMPRESS-477/split_zip_created_by_winrar) 验证了上表中的传统分卷。外部样本未随仓库分发。

## 第三方组件

内置 [7-Zip 26.06](https://www.7-zip.org/) 的原版 `7z.exe` 和 `7z.dll`，版权归 Igor Pavlov 及相应贡献者所有。7-Zip 采用 GNU LGPL，部分代码另受 unRAR 条款及 BSD 许可约束。可在程序的 **关于与许可** 中查看许可全文，或查看 [7-Zip 许可](https://www.7-zip.org/license.txt) 和 [对应版本源码](https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z)。发布页也提供相同版本的源码归档。
