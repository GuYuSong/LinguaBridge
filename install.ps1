#Requires -Version 5.1
<#
.SYNOPSIS
    安装或更新 LinguaBridge（译桥），安装位置是 %LOCALAPPDATA%\LinguaBridge。
.PARAMETER AutoStartT3
    通过现有的 Codex 命令，让翻译服务随 T3 Code 启动。
.PARAMETER SkipModel
    不下载、不检查本机翻译模型。
#>
[CmdletBinding()]
param([switch]$AutoStartT3, [switch]$SkipModel)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
trap {
    Write-Host "安装未完成：$($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# AI tools start this script directly, because the .cmd file waits for a key. They read the output as UTF-8. If PowerShell 7 is
# behind them, they also pass on its modules, which do not work in Windows PowerShell.
if ($PSVersionTable.PSEdition -eq 'Desktop') { $env:PSModulePath = "$PSHOME\Modules;$env:PSModulePath" }
if ([Console]::IsOutputRedirected) { try { [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false) } catch { } }

# ---- 本版使用的推理程序和模型

$llama = @{
    Archive = 'llama-b13368.zip'
    Url     = 'https://github.com/ggml-org/llama.cpp/releases/download/b13368/llama-b13368-bin-win-vulkan-x64.zip'
    Sha256  = '77549767d85ad0fa04d8c5823394baad7b24ee032e2f444b065c65d51e125a07'
}
$model = @{
    File   = 'Hy-MT3-1.8B-Q8_0.gguf'
    Urls   = @(
        'https://modelscope.cn/models/Tencent-Hunyuan/Hy-MT3-1.8B-GGUF/resolve/master/Hy-MT3-1.8B-Q8_0.gguf'
        'https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF/resolve/02969629feae5b30a9c084179517a5de188f8862/Hy-MT3-1.8B-Q8_0.gguf?download=true'
    )
    Sha256 = '03e246991a57d31fe01ac203331e032eabd327ffd0098e570411b811f6119af8'
}

# ---- 位置

if ($env:LOCALAPPDATA -notmatch '^[a-z]:[\\/]') { throw '需要位于本机磁盘的 Windows 用户目录。' }
if (-not [Environment]::Is64BitOperatingSystem) { throw '需要 64 位 Windows。' }
$target = Join-Path ([IO.Path]::GetFullPath($env:LOCALAPPDATA).TrimEnd('\')) 'LinguaBridge'
$bin = Join-Path $target 'bin'
$runtime = Join-Path $target 'runtime'
$plugin = Join-Path $target 'orca-plugin'
$previous = Join-Path $target 'previous'
$exe = Join-Path $bin 'LinguaBridge.exe'
$source = Join-Path $PSScriptRoot 'bin\LinguaBridge.exe'
$env:LINGUABRIDGE_HOME = $target

# ---- 工具

function Assert-NoLink([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "此处不应是链接，已停止安装：$Path" }
}

function Test-Sha256([string]$Path, [string]$Expected) {
    (Test-Path -LiteralPath $Path -PathType Leaf) -and (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -eq $Expected
}

function Invoke-Bridge([string[]]$Command, [string]$Failure, [string]$Program = $exe) {
    & $Program bridge @Command
    if ($LASTEXITCODE -ne 0) { throw $Failure }
}

# Windows PowerShell reads the output of other programs in the system code page, which breaks UTF-8 text in JSON.
function Get-T3Status {
    $info = [Diagnostics.ProcessStartInfo]::new($exe, 'bridge t3 status')
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.StandardOutputEncoding = [Text.UTF8Encoding]::new($false)
    $process = [Diagnostics.Process]::Start($info)
    $json = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw '无法读取 T3 接入状态。' }
    $json | ConvertFrom-Json
}

# Replaces a file in one step. A program that is running keeps its old file, which then moves aside.
function Install-File([string]$From, [string]$To) {
    Assert-NoLink $To
    if (Test-Sha256 $To (Get-FileHash -LiteralPath $From -Algorithm SHA256).Hash) { return }
    $draft = "$To.$([Guid]::NewGuid().ToString('N'))"
    $old = "$draft.old"
    try {
        Copy-Item -LiteralPath $From -Destination $draft
        if (-not (Test-Path -LiteralPath $To)) { [IO.File]::Move($draft, $To); return }
        [IO.File]::Replace($draft, $To, $old)
        try { [IO.File]::Delete($old) }
        catch {
            Assert-NoLink $previous
            [void][IO.Directory]::CreateDirectory($previous)
            [IO.File]::Move($old, (Join-Path $previous (Split-Path $old -Leaf)))
        }
    }
    finally { if (Test-Path -LiteralPath $draft) { Remove-Item -LiteralPath $draft } }
}

# Continues an interrupted download, and tries the next address when one fails.
function Receive-File([string[]]$Urls, [string]$Path, [string]$Sha256) {
    if (Test-Path -LiteralPath $Path) {
        if (Test-Sha256 $Path $Sha256) { return }
        throw "文件与本版不符，请移走后重试：$Path"
    }
    $partial = "$Path.download"
    Assert-NoLink $partial
    # The progress of a long download is only useful in a window.
    $quiet = if ([Console]::IsErrorRedirected) { '--silent', '--show-error' }
    foreach ($url in $Urls) {
        Write-Host "正在从 $(([uri]$url).Host) 下载 $(Split-Path $Path -Leaf)"
        & curl.exe @quiet --proto '=https' --proto-redir '=https' --location --fail --retry 2 --connect-timeout 20 `
            --speed-time 60 --speed-limit 2048 --continue-at - --output $partial $url
        $isComplete = $LASTEXITCODE -eq 0
        if (Test-Sha256 $partial $Sha256) { Move-Item -LiteralPath $partial -Destination $Path; return }
        if ($isComplete) { throw "下载的文件校验未通过，请删除后重试：$partial" }
    }
    throw '下载中断。重新运行安装程序会从中断处继续。'
}

function Install-Runtime {
    $files = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'runtime-files.json') -Encoding UTF8 | ConvertFrom-Json
    foreach ($file in $files) {
        if ($file.name -notmatch '^[a-z0-9][a-z0-9._+-]+$' -or $file.sha256 -notmatch '^[a-f0-9]{64}$') { throw 'runtime-files.json 内容无效。' }
    }
    if (-not ($files | Where-Object { -not (Test-Sha256 (Join-Path $runtime $_.name) $_.sha256) })) { return }

    # An archive beside this script saves the download.
    $bundled = Join-Path $PSScriptRoot $llama.Archive
    $archive = if (Test-Sha256 $bundled $llama.Sha256) { $bundled } else { Join-Path $target $llama.Archive }
    if ($archive -ne $bundled) { Receive-File $llama.Url $archive $llama.Sha256 }
    $stage = Join-Path $target "setup-$([Guid]::NewGuid().ToString('N'))"
    try {
        Expand-Archive -LiteralPath $archive -DestinationPath $stage
        foreach ($file in $files) {
            $found = @(Get-ChildItem -LiteralPath $stage -File -Recurse -Filter $file.name)
            if ($found.Count -ne 1 -or -not (Test-Sha256 $found[0].FullName $file.sha256)) { throw "推理程序文件校验未通过：$($file.name)" }
            Install-File $found[0].FullName (Join-Path $runtime $file.name)
        }
    }
    finally { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } }
    if ($archive -ne $bundled) { Remove-Item -LiteralPath $archive }
}

# ---- 安装

Write-Host 'LinguaBridge（译桥）' -ForegroundColor Cyan
# The repository only holds the source. A release also contains the program.
if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
    Write-Host '这里只有源码，正在编译。'
    try { & (Join-Path $PSScriptRoot 'build.ps1') }
    catch { throw '编译失败。请安装 .NET 10 SDK（x64）后重试，或从 GitHub 的 Releases 页面下载编译好的版本。' }
}
foreach ($part in '', 'bin', 'runtime', 'models', 'orca-plugin', 't3-frontend', 'settings.json', 'languages.json', 't3-start.json') {
    Assert-NoLink (Join-Path $target $part)
}

# The new program has to run and accept the existing settings before anything is stopped or replaced.
Invoke-Bridge 'status' '请先安装 .NET 10 运行时（x64），并检查 settings.json。' $source | Out-Null
$wasRunning = (Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath (Join-Path $target 't3-frontend\bridge-link.json')) -and (Get-T3Status).running
if ($wasRunning) { Invoke-Bridge 't3', 'stop' '无法停止正在运行的翻译服务，请稍后重试。' | Out-Null }

foreach ($folder in $bin, $runtime, $plugin, (Join-Path $target 'models')) { [void][IO.Directory]::CreateDirectory($folder) }
Get-ChildItem -LiteralPath $previous -Filter '*.old' -ErrorAction SilentlyContinue | Remove-Item -ErrorAction SilentlyContinue
foreach ($name in 'LinguaBridge.exe', 'LinguaBridge.T3.exe', 'LinguaBridge.Claude.exe', 'LinguaBridge.Cage.exe', 'LinguaBridge.Antigravity.exe', 'LinguaBridge.Grok.exe') {
    Install-File $source (Join-Path $bin $name)
}
# The first builds had these names. Orca settings from that time still start them, so existing ones stay up to date.
foreach ($name in 'codex-bridge.exe', 'claude-bridge.exe', 'cage-bridge.exe', 'antigravity-bridge.exe', 'grok-bridge.exe') {
    if (Test-Path -LiteralPath (Join-Path $bin $name)) { Install-File $source (Join-Path $bin $name) }
}
foreach ($name in '管理翻译.cmd', '启动 T3 翻译.cmd', '使用说明.md') { Install-File (Join-Path $PSScriptRoot $name) (Join-Path $target $name) }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'orca-plugin') -File) { Install-File $file.FullName (Join-Path $plugin $file.Name) }
Invoke-Bridge 'init' '无法写入初始设置，请检查 settings.json。' | Out-Null

$hasFrontend = $false
if ($env:T3CODE_DESKTOP_EXE -or (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs\t3code\resources\server.asar'))) {
    & $exe bridge t3 prepare | Out-Null
    $hasFrontend = $LASTEXITCODE -eq 0
    if (-not $hasFrontend) { Write-Warning '未生成 T3 翻译前端。' }
    elseif ($wasRunning) { Invoke-Bridge 't3', 'start' '翻译服务未能重新启动。' | Out-Null }
}

if (-not $SkipModel) {
    Install-Runtime
    foreach ($license in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'licenses') -File) { Install-File $license.FullName (Join-Path $runtime $license.Name) }
    Receive-File $model.Urls (Join-Path $runtime $model.File) $model.Sha256
    Invoke-Bridge 'doctor-local' '本机模型自检未通过，未改动客户端设置。' | Out-Null
    Write-Host '本机模型自检已通过。'
}

# ---- 接入与说明

if ($hasFrontend) {
    if ($AutoStartT3) { Invoke-Bridge 't3', 'connect' '无法接入 T3 的 Codex 启动命令。' | Out-Null }
    $state = Get-T3Status
    if ($state.autoStart) { Write-Host '翻译服务会随 T3 启动。请点击输入框的「文/A」使用。' }
    else { Write-Warning '未接入自动启动。需要已启用的原生 Codex 命令，也可运行「启动 T3 翻译」。' }
    if (-not $state.customFrontendSelected) {
        Write-Host '首次接入请在 T3 Code 按 Alt，选择 View → Use Custom Frontend…，填入以下目录，核对后选择 Trust and Use。'
        Write-Host "$target\t3-frontend" -ForegroundColor Cyan
    }
}
Write-Host "程序：$exe"
Write-Host "Orca 插件：$plugin"
Write-Host "设置：$target\settings.json"
