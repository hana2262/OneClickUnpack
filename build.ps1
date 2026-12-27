[CmdletBinding()]
param([switch]$Test, [string]$SevenZip = "$env:ProgramFiles\7-Zip\7z.exe")

$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$finder = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = & $finder -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (!$msbuild) { throw 'Install MSBuild and the .NET Framework 4.8 targeting pack.' }

$deps = Join-Path $PSScriptRoot 'artifacts\deps'
New-Item -ItemType Directory -Force -Path $deps | Out-Null
function Get-VerifiedFile([string]$Name, [string]$Digest) {
    $file = Join-Path $deps $Name
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/ip7z/7zip/releases/download/26.06/$Name" -OutFile $file
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $Digest) { throw "SHA-256 mismatch: $Name" }
    return $file
}

$installer = Get-VerifiedFile '7z2606-x64.exe' '9b697f65ecc2d9b0152f5ee96d72dde522a7827690349d9307935dacf40f42ec'
$source = Get-VerifiedFile '7z2606-src.7z' 'e0364d39e8208557d939472c9a12d02ed1c12f45ca402e3b408bcaa63b36dd93'
& $SevenZip e $installer "-o$deps\7zip" 7z.exe 7z.dll License.txt -y -bso0
if ($LASTEXITCODE) { throw 'Cannot unpack 7-Zip' }
& $SevenZip e $source "-o$deps\7zip" DOC\copying.txt -y -bso0
if ($LASTEXITCODE) { throw 'Cannot unpack the LGPL text' }

& $msbuild 'src\OneClickUnpack.csproj' /nologo /verbosity:minimal /t:Rebuild
if ($LASTEXITCODE) { throw 'Build failed' }
Get-FileHash 'artifacts\bin\OneClickUnpack.exe' | Format-List

if ($Test) {
    $csc = Join-Path (Split-Path $msbuild) 'Roslyn\csc.exe'
    & $csc /nologo /codepage:65001 /langversion:7.3 /r:System.IO.Compression.dll /r:System.Security.dll /r:System.Runtime.Serialization.dll /out:artifacts\Integration.exe src\Core\*.cs tests\Integration.cs
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & .\artifacts\Integration.exe "$deps\7zip\7z.exe" "artifacts\tests\$([Guid]::NewGuid().ToString('N'))"
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
