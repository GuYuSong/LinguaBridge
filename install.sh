#!/bin/sh
# 在 macOS 上安装或更新 LinguaBridge（译桥），安装位置是 ~/.linguabridge。
#
# 用法：sh install.sh [--auto-start-t3] [--skip-model]
#   --auto-start-t3   通过现有的 Codex 命令，让翻译服务随 T3 Code 启动。
#   --skip-model      不下载、不检查本机翻译模型。
set -eu

say() { printf '%s\n' "$1"; }
warn() { printf '警告：%s\n' "$1" >&2; }
fail() { printf '安装未完成：%s\n' "$1" >&2; exit 1; }

auto_start=
skip_model=
for option; do
    case $option in
        --auto-start-t3) auto_start=1 ;;
        --skip-model) skip_model=1 ;;
        *) fail "不支持的参数：$option" ;;
    esac
done

[ "$(uname -s)" = Darwin ] || fail '此脚本用于 macOS。在 Windows 上请使用 install.ps1。'
[ "$(id -u)" -ne 0 ] || fail '请用自己的账号运行，不要使用 sudo。'
system=$(sw_vers -productVersion)
major=${system%%.*} minor=${system#*.} minor=${minor%%.*}
[ "$major" -gt 13 ] || { [ "$major" -eq 13 ] && [ "$minor" -ge 3 ]; } || fail "需要 macOS 13.3 或更新版本，当前为 $system。"
# In Rosetta, uname would name the wrong processor.
if [ "$(sysctl -n hw.optional.arm64 2>/dev/null || :)" = 1 ]; then arch=arm64; else arch=x64; fi

# ---- 本版使用的推理程序和模型

# llama.cpp has stopped building for Intel. b13171 is its last version that still runs there.
case $arch in
    arm64) llama=b13368 llama_sum=615d610946ca893197d29d6fe4fced29db4a65aafc06c6883617902cdf8b066c ;;
    x64) llama=b13171 llama_sum=bae9cd399cb4d676a85c736edbc7c0ef4e186a5be615efd0b8d17bdaaff04b86 ;;
esac
llama_archive=llama-$llama-bin-macos-$arch.tar.gz
llama_url=https://github.com/ggml-org/llama.cpp/releases/download/$llama/$llama_archive

model=Hy-MT3-1.8B-Q8_0.gguf
model_sum=03e246991a57d31fe01ac203331e032eabd327ffd0098e570411b811f6119af8
model_url_1=https://modelscope.cn/models/Tencent-Hunyuan/Hy-MT3-1.8B-GGUF/resolve/master/$model
model_url_2="https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF/resolve/02969629feae5b30a9c084179517a5de188f8862/$model?download=true"

# ---- 位置

here=$(cd "$(dirname "$0")" && pwd)
target=$HOME/.linguabridge
bin=$target/bin runtime=$target/runtime plugin=$target/orca-plugin exe=$target/bin/LinguaBridge
source=$here/bin/osx-$arch/LinguaBridge
export LINGUABRIDGE_HOME="$target"

# ---- 工具

stage=
trap '[ -z "$stage" ] || rm -rf "$stage"' EXIT
trap 'exit 1' HUP INT TERM

assert_no_link() { [ ! -L "$1" ] || fail "此处不应是链接，已停止安装：$1"; }

sha256() { shasum -a 256 "$1" | cut -d ' ' -f 1; }

# Copies a file without the mark that macOS gives to downloads from a browser. It would refuse to run a program that has it.
# A clone takes no space on the disk, but needs the usual file system of macOS.
copy() {
    cp -c "$1" "$2" 2>/dev/null || cp "$1" "$2"
    xattr -d com.apple.quarantine "$2" 2>/dev/null || :
    chmod "$3" "$2"
}

# Replaces a file in one step: install_file FROM TO MODE. A program that is running keeps its old file. macOS would end it if
# that file changed.
install_file() {
    assert_no_link "$2"
    ! cmp -s "$1" "$2" 2>/dev/null || return 0
    copy "$1" "$2.$$.new" "$3"
    mv -f "$2.$$.new" "$2"
}

# Continues an interrupted download, and tries the next address when one fails: download FILE SHA256 URL...
download() {
    file=$1 sum=$2
    shift 2
    if [ -e "$file" ]; then
        [ "$(sha256 "$file")" != "$sum" ] || return 0
        fail "文件与本版不符，请移走后重试：$file"
    fi
    partial=$file.download
    assert_no_link "$partial"
    # The progress of a long download is only useful in a window.
    if [ -t 2 ]; then quiet=; else quiet=1; fi
    for url; do
        server=${url#https://}
        say "正在从 ${server%%/*} 下载 ${file##*/}"
        if curl ${quiet:+--silent} ${quiet:+--show-error} --proto '=https' --proto-redir '=https' --location --fail --retry 2 --connect-timeout 20 \
            --speed-time 60 --speed-limit 2048 --continue-at - --output "$partial" "$url"; then complete=1; else complete=; fi
        if [ -e "$partial" ] && [ "$(sha256 "$partial")" = "$sum" ]; then
            mv "$partial" "$file"
            return 0
        fi
        [ -z "$complete" ] || fail "下载的文件校验未通过，请删除后重试：$partial"
    done
    fail '下载中断。重新运行安装程序会从中断处继续。'
}

install_runtime() {
    list=$here/runtime-files-macos-$arch.sha256
    ! (cd "$runtime" && shasum -a 256 -c "$list") >/dev/null 2>&1 || return 0
    # An archive beside this script saves the download.
    archive=$here/$llama_archive
    if [ ! -e "$archive" ] || [ "$(sha256 "$archive")" != "$llama_sum" ]; then
        archive=$target/$llama_archive
        download "$archive" "$llama_sum" "$llama_url"
    fi
    stage=$(mktemp -d "$target/setup.XXXXXX")
    tar -xzf "$archive" -C "$stage"
    while read -r sum name; do
        found=$(find "$stage" -name "$name")
        [ -f "$found" ] && [ "$(sha256 "$found")" = "$sum" ] || fail "推理程序文件校验未通过：$name"
        install_file "$found" "$runtime/$name" 755
    done <"$list"
    rm -rf "$stage"
    stage=
    [ "$archive" != "$target/$llama_archive" ] || rm -f "$archive"
}

# Puts the state of T3 into the variable of this name.
read_t3() { t3=$("$exe" bridge t3 status) || fail '无法读取 T3 接入状态。'; }

# ---- 安装

say 'LinguaBridge（译桥）'
# The repository only holds the source. A release also contains the program.
if [ ! -f "$source" ]; then
    say '这里只有源码，正在编译。'
    sh "$here/build.sh" "$arch" || fail '编译失败。请安装 .NET 10 SDK 后重试，或从 GitHub 的 Releases 页面下载编译好的版本。'
fi
for part in '' /bin /runtime /models /orca-plugin /t3-frontend /run /settings.json /languages.json /t3-start.json; do assert_no_link "$target$part"; done
mkdir -p "$target"
chmod 700 "$target"

# The new program has to run and accept the existing settings before anything is stopped or replaced.
stage=$(mktemp -d "$target/setup.XXXXXX")
copy "$source" "$stage/LinguaBridge" 755
"$stage/LinguaBridge" bridge status >/dev/null || fail '新版程序无法运行，请检查 settings.json。'
rm -rf "$stage"
stage=

was_running=
if [ -x "$exe" ] && [ -e "$target/t3-frontend/bridge-link.json" ]; then
    read_t3
    case $t3 in *'"running":true'*) was_running=1 ;; esac
fi
[ -z "$was_running" ] || "$exe" bridge t3 stop >/dev/null || fail '无法停止正在运行的翻译服务，请稍后重试。'

mkdir -p "$bin" "$runtime" "$plugin" "$target/models"
for name in LinguaBridge LinguaBridge.T3 LinguaBridge.Claude LinguaBridge.Cage LinguaBridge.Antigravity LinguaBridge.Grok; do
    install_file "$source" "$bin/$name" 755
    # macOS checks every program when it runs for the first time. That takes a moment, which T3 and Orca do not have.
    "$bin/$name" bridge status >/dev/null || fail "程序无法运行：$bin/$name"
done
for name in '管理翻译.command' '启动 T3 翻译.command'; do install_file "$here/$name" "$target/$name" 755; done
install_file "$here/使用说明.md" "$target/使用说明.md" 644
for file in "$here/orca-plugin"/*; do install_file "$file" "$plugin/${file##*/}" 644; done
"$exe" bridge init >/dev/null || fail '无法写入初始设置，请检查 settings.json。'

has_frontend=
read_t3
case $t3 in
    *'"desktopVersion":"未安装"'*) ;;
    *)
        if "$exe" bridge t3 prepare >/dev/null; then
            has_frontend=1
            [ -z "$was_running" ] || "$exe" bridge t3 start >/dev/null || fail '翻译服务未能重新启动。'
        else
            warn '未生成 T3 翻译前端。'
        fi
        ;;
esac

if [ -z "$skip_model" ]; then
    install_runtime
    for file in "$here/licenses"/*; do install_file "$file" "$runtime/${file##*/}" 644; done
    download "$runtime/$model" "$model_sum" "$model_url_1" "$model_url_2"
    say '正在检查本机模型。首次加载可能需要一两分钟。'
    "$exe" bridge doctor-local >/dev/null || fail '本机模型自检未通过，未改动客户端设置。'
    say '本机模型自检已通过。'
fi

# ---- 接入与说明

if [ -n "$has_frontend" ]; then
    [ -z "$auto_start" ] || "$exe" bridge t3 connect >/dev/null || fail '无法接入 T3 的 Codex 启动命令。'
    read_t3
    case $t3 in
        *'"autoStart":true'*) say '翻译服务会随 T3 启动。请点击输入框的「文/A」使用。' ;;
        *) warn '未接入自动启动。需要已启用的原生 Codex 命令，也可运行「启动 T3 翻译」。' ;;
    esac
    case $t3 in
        *'"customFrontendSelected":true'*) ;;
        *)
            say '首次接入请在屏幕顶部的 T3 菜单栏选择 View → Use Custom Frontend…，填入以下目录，核对后选择 Trust and Use。'
            say "$target/t3-frontend"
            ;;
    esac
fi
say "程序：$exe"
say "Orca 插件：$plugin"
say "设置：$target/settings.json"
