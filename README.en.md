<p align="center">
  <img src="docs/banner-en.png" width="100%" alt="OneClickUnpack · Drop any part and unpack nested archives on Windows">
</p>

<p align="center">
  <a href="README.md">简体中文</a> &nbsp; · &nbsp; <strong>English</strong><br>
  <a href="https://github.com/hana2262/OneClickUnpack/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/hana2262/OneClickUnpack?style=flat&amp;labelColor=243E39&amp;color=08755F"></a>
  <a href="https://github.com/hana2262/OneClickUnpack/releases"><img alt="EXE downloads" src="https://img.shields.io/github/downloads/hana2262/OneClickUnpack/OneClickUnpack.exe?displayAssetName=false&amp;label=EXE%20downloads&amp;style=flat&amp;labelColor=243E39&amp;color=08755F"></a>
  <a href="https://github.com/hana2262/OneClickUnpack/stargazers"><img alt="GitHub Stars" src="https://img.shields.io/github/stars/hana2262/OneClickUnpack?style=flat&amp;labelColor=243E39&amp;color=08755F"></a>
</p>

Four RAR parts unpack to a ZIP. Inside the ZIP is a 2.5 GB `.jpg`. If it’s actually a renamed archive, **OneClickUnpack** recognizes the file signature and keeps extracting.

<p align="center">
  <a href="https://github.com/hana2262/OneClickUnpack/releases/latest/download/OneClickUnpack.exe"><img src="docs/download-en.svg" width="248" alt="Download OneClickUnpack.exe for Windows x64"></a><br>
  <a href="https://github.com/hana2262/OneClickUnpack/releases/latest">Releases and SHA-256</a> &nbsp; · &nbsp; <a href="https://github.com/hana2262/OneClickUnpack/issues/new">Report an issue</a>
</p>

**The app is in Simplified Chinese.** See the button translations below. [OneClickUnpack.exe](https://github.com/hana2262/OneClickUnpack/releases/latest/download/OneClickUnpack.exe) (about 2.5 MiB) includes 7-Zip and runs on Windows 10 / 11 x64 with .NET Framework 4.8 or later. Windows may flag the unsigned executable as coming from an unknown publisher.

## Start with any part

1. Put all parts in one folder and keep their original names.
2. Drag any part, such as `assets.zip.002`, into the window and click **一键解压** (Extract).
3. If the archives form a single chain, click **打开最内层** (Open innermost folder) to see the final files. The original parts stay in place.

<p align="center">
  <img src="docs/demo.gif" width="530" alt="Dropping part .002, starting extraction, watching the speed and time estimate, and reaching the final folder after four layers">
</p>

The demo uses a test archive split into four parts. Inside are three more ZIPs, one renamed to `.jpg`. Some frames are held longer for readability. [Main window](docs/main.png) · [Progress view](docs/progress.png)

If this saved you a few clicks, **star the repository** to find it again next time.

## Split files, renamed archives and output folders

| Files in the same folder | Drop this part | First file opened |
| --- | --- | --- |
| `game.7z.001`, `game.7z.002`, … | `game.7z.002` | `game.7z.001` |
| `game.zip.001`, `game.zip.002`, … | `game.zip.002` | `game.zip.001` |
| `game.part01.rar`, `game.part02.rar`, … | `game.part02.rar` | `game.part01.rar` |
| `game.rar`, `game.r00`, `game.r01`, … | `game.r00` | `game.rar` |
| `game.z01`, `game.z02`, `game.zip` | `game.z02` | `game.zip` |

- **Multiple inputs.** Each set runs once even if you select several parts. Download any missing parts first. Dropping a folder scans only its top level. The app searches subfolders in the extracted output.
- **Renamed files.** Drop the large image directly to resume where you stopped. The app checks for ZIP, RAR and 7Z signatures in extensionless files and files ending in `.jpg`, `.jpeg`, `.png`, `.gif`, `.webp`, `.bmp` or `.txt`. It skips ordinary images, text and other assets such as APK, JAR, PAK and DOCX files.
- **Destination.** The app creates a folder beside the archive, appending `(2)`, `(3)`, etc. if the name is taken. Under **保存位置** (Destination), click **更改** (Change) to use another drive. Temporary output stays on that drive and the app renames the folder on success.
- **Just one layer.** Uncheck **自动解压内层压缩包** (Extract nested archives) if a game needs ZIP assets to stay intact.

## How much disk I/O can this save?

**减少中间文件** (Reduce intermediate files) is on by default. When a wrapper contains a single supported archive, the app can stream it into the next layer. In this test, it skipped three intermediate files, reducing total extracted file sizes from **10.07 GB to 2.52 GB** and avoiding the need to read them back.

| Four parts, four layers, all the way to the final files | 7-Zip 26.06 | OneClickUnpack 1.2.0 |
| --- | ---: | ---: |
| External drive to internal SSD | 142.14 s | **104.90 s** |
| Internal SSD, 7-Zip first | 69.14 s | **11.66 s** |
| Internal SSD, OneClickUnpack first | 79.27 s | **10.84 s** |

These timings come from one test case on one computer. All four layers used store mode without encryption. Relative paths and SHA-256 hashes matched for all 401 final files. Results depend on compression, storage and available Windows components.

<details>
<summary>Benchmark method, fallback behavior and time estimates</summary>

Four RAR5 volumes totaling 2.52 GB contained a ZIP, which contained a RAR5 renamed to JPG, which contained another ZIP. The reference run chained four `7z x -y -snz` commands, timed from the first launch until the last process exited. OneClickUnpack was timed from clicking Extract until the UI reported completion, including checks and scanning. Each run used an empty destination. Input staging, hashing and cleanup were outside the timer. Each row is a single pair of runs. System caches were left intact and external drive throughput varied noticeably. The byte totals refer to extracted file sizes. Physical device writes were not measured.

Streaming supports eligible unencrypted ZIP and RAR5 inner archives. The bundled 7-Zip handles outer archives and volumes. Encryption, nested split sets, conflicting names, extra files alongside a nested archive or missing system features can trigger extraction one layer at a time. This can require rereading a file. Leave space for intermediate archives and use **查看记录** (View log) to check how the job ran. Disable **减少中间文件** if you need every intermediate archive or precise timestamps.

The app updates speed and time remaining every half second using about three seconds of recent activity. It measures bytes passing through the pipe when streaming and estimates bytes written by 7-Zip otherwise. The estimate covers the **current stage** only. It excludes undiscovered layers, password prompts and final checks.

</details>

## Different passwords at different layers

Open **常用密码库** (Saved passwords), click **新增** (Add), enter a label and password, then click **保存** (Save). Leave the password field in the main window empty to use your rules.

| Goal | Setting |
| --- | --- |
| Use one password for most files | Check **没有关键词匹配时，用作默认密码** (Use as default). Only one entry can be the default. |
| Associate a password with certain names | Enter a keyword under **文件名关键词**. For example, `base` matches `Base.7z`. Matching is case-insensitive. |
| Pick a saved password manually | Leave the keyword blank and the default unchecked. Double-click the label when prompted. |

For example, set A as the default for the outer archive and associate B with `base`. The app uses B for `Base.7z` and passes B on to `assets.zip` inside it unless another rule matches.

<details>
<summary>Password window, rule priority and upgrades from 1.0</summary>

<img src="docs/passwords.png" width="638" alt="Saved passwords window with labels, filename keywords and the default password option">

A password entered in the main window takes priority for outer archives. Inner archives use a unique keyword match first, then the parent password, then the default. Ambiguous rules, a missing password or an incorrect password prompt you to choose or type one. The app does not try every saved entry. **跳过此包** (Skip this archive) preserves completed results.

When upgrading from 1.0, each nonempty password becomes a manual entry. Duplicates within a profile are merged. Opening the library leaves the old file unchanged. Saving or deleting an entry writes the new format, which older versions cannot read.

The app passes passwords to 7-Zip through standard input and clears the main password field after the job. It stores labels, keywords and passwords in `%LOCALAPPDATA%\OneClickUnpack\profiles.dat` using [Windows DPAPI with CurrentUser scope](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.dataprotectionscope?view=netframework-4.8). Other software running under the same Windows account may be able to decrypt the file. Keep it private.

</details>

## Safety and limits

- Extract files only from trusted sources. The app checks paths and local free space, rejects detected path traversal, links and alternate data streams, and does not launch extracted files. It does not scan for malware.
- A job handles up to 128 archives and 8 nested levels, with up to 500,000 entries per archive. You can drop a remaining archive separately after reaching a limit. A shorter destination path may help with long filenames.
- Streamed layers count as one stage. If you cancel or a stage fails, the app tries to remove that stage's temporary output and keeps completed stages. Check **查看记录** for any leftover temporary folder.

When [reporting an issue](https://github.com/hana2262/OneClickUnpack/issues/new), include the Windows and app versions, example part names and the layer that failed. Replace private names and paths with examples. Keep passwords, password files and private archives out of reports.

## Build from source

Install Visual Studio 2022 or Build Tools with the .NET desktop build tools, the .NET Framework 4.8 targeting pack and 7-Zip. Run the following in PowerShell from the repository root.

```powershell
.\build.ps1 -Test
```

Add `-SevenZip 'D:\Tools\7-Zip\7z.exe'` for a custom 7-Zip path. The script downloads and verifies the pinned official installer and source archive, then builds `artifacts\bin\OneClickUnpack.exe`. [Integration tests](tests/Integration.cs) create samples in `artifacts\tests` and leave personal download folders alone.

Additional volume tests used [rarfile fixtures](https://github.com/markokr/rarfile/tree/d2f7df6fc843dae356fd6b0a85971dc36fd6e757/test/files) and [Apache Commons Compress split ZIP samples](https://github.com/apache/commons-compress/tree/2336ed171aad62d9ee93993b62149813912f9f84/src/test/resources/COMPRESS-477/split_zip_created_by_winrar). These external samples are not distributed with the repository.

## License and third-party components

OneClickUnpack's own code is copyright hana2262 and is available under the [MIT License](LICENSE). Third-party components retain their respective licenses.

- The executable bundles unmodified `7z.exe` and `7z.dll` from [7-Zip 26.06](https://www.7-zip.org/), copyright Igor Pavlov and contributors. 7-Zip uses the GNU LGPL with additional unRAR and BSD terms for some components. See **关于与许可** (About and licenses) in the app, the [7-Zip license](https://www.7-zip.org/license.txt) and the [matching source archive](https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z). The same source archive is attached to the release.
- Streaming can use the optional Windows system copy of `archiveint.dll` (libarchive 3.8.9 or later with the required interfaces). The app never downloads this DLL. If it is unavailable, extraction continues with 7-Zip.
