# v2.7 Android build — UTF-8 BOM
# 源码在 安卓源码\GuoBiaoMahjong.Android，成品输出到 v2.7\成品；SDK/JDK 复用 v2.5\安卓源码 目录下的副本
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root 'GuoBiaoMahjong.Android'
$base = 'D:\AI编程工作文件\国标麻将'
$sdk = Join-Path $base 'v2.5\安卓源码\android-sdk'
$jdk = Join-Path $base 'v2.5\安卓源码\jdk17'
$out = Join-Path $base 'v2.7\成品'
$temp = Join-Path $env:TEMP 'gbapk27'
# aapt2 在中文路径下无法读取资源目录/中文文件名，所有中间资源改用 ASCII 路径
$asciiRoot = Join-Path $env:TEMP 'gb27-ascii'
$sdkLink = Join-Path $asciiRoot 'android-sdk'
$assets = Join-Path $asciiRoot 'assets'

if (-not (Test-Path (Join-Path $jdk 'bin\java.exe'))) { throw "JDK17 not found at $jdk" }

New-Item -ItemType Directory -Force -Path $asciiRoot | Out-Null
if (-not (Test-Path $sdkLink)) { New-Item -ItemType Junction -Path $sdkLink -Target $sdk | Out-Null }
if (Test-Path $assets) { Remove-Item -LiteralPath $assets -Recurse -Force }
New-Item -ItemType Directory -Force -Path $assets | Out-Null
$oldAssets = Join-Path $proj 'obj\Release\net8.0-android34.0\assets'
if (Test-Path -LiteralPath $oldAssets) { Remove-Item -LiteralPath $oldAssets -Recurse -Force }

$env:DOTNET_ROOT = 'C:\dotnet'
$env:PATH = 'C:\dotnet;' + $env:PATH
$env:JAVA_HOME = $jdk
$env:ANDROID_HOME = $sdkLink

if (Test-Path $temp) { Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue }
Push-Location $proj
try {
    & dotnet publish -c Release -f net8.0-android34.0 -o $temp `
        -p:JavaSdkDirectory="$jdk" -p:AndroidSdkDirectory="$sdkLink" `
        "-p:MonoAndroidAssetsDirIntermediate=$assets\"
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
}
finally { Pop-Location }

New-Item -ItemType Directory -Force -Path $out | Out-Null
$apk = Get-ChildItem -LiteralPath $temp -Filter '*-Signed.apk' | Select-Object -First 1
if ($null -eq $apk) { throw 'Signed APK not found' }
$dest = Join-Path $out '三亚国标麻将 v2.7.apk'
Copy-Item -LiteralPath $apk.FullName -Destination $dest -Force
Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue

Get-Item -LiteralPath $dest | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
"APK output: $dest"
