# LinguaBridge（译桥）

用自己的语言和 AI 编程工具对话。你用中文提问，发给 AI 的是英文，收到的回复再译成中文显示。适用于 Windows 和 macOS 上的 [T3 Code](https://t3.codes) 与 [Orca](https://orca.dev)，默认用本机模型翻译。

> **In English:** LinguaBridge translates your chats with AI coding tools in both directions. You write in your own language, the AI receives English (or another language you choose), and its answers appear in your language. It works in T3 Code and Orca on Windows and macOS and uses a local model by default. The interface and the guide are in Chinese only.

![T3 Code 中的翻译面板](docs/panel.png)

## 功能

- **双向翻译**：提问译好后发送，回复边接收边翻译，AI 向你提问时的问题和选项、输入框中建议的下一条消息也会翻译。提供 102 种语言和书写形式，默认中文和英文。
- **代码保持原样**：代码块、命令、路径、文件名、链接和标识符不参与翻译。提问的译文如果改动了数字，或漏掉了「不要」这类禁止要求，就不会发出。
- **随时核对原文**：可以查看和复制你输入的原文、实际发给 AI 的内容，以及未经翻译的 AI 回复。
- **术语表**：每组语言各有一份，用来固定专有名词的译法。
- **可换模型**：除默认的 Hy-MT3 外，也能使用其他 GGUF 模型、兼容 OpenAI 的接口，或直接借用 T3 和 Orca 中已有的模型，沿用它们的登录和额度。

## 支持的客户端

| 客户端 | 版本 | 可翻译的聊天 |
| --- | --- | --- |
| T3 Code 桌面版 | 仅 [0.1.18](https://github.com/pingdotgg/t3code/releases/tag/v0.1.18) | 所有供应商 |
| Orca | 1.4.324 或更新版本 | Codex、Claude、Antigravity、Grok Build |

T3 Code 的翻译功能要改动它的界面文件，而这些文件每个版本都不同，所以 T3 更新后需要[重新适配](#适配新版-t3-code)。Orca 使用正式的插件接口，没有这个限制。

需要 64 位（x64）的 Windows，或者 macOS 13.3 及更新版本（Apple 芯片或 Intel）。默认模型的下载约 1.9 GB，加载后占用 2 至 3 GB 内存或显存，空闲 3 分钟后释放。Intel Mac 只用处理器运行这个模型，翻译会慢一些。

## 安装

### 用 AI 安装

把下面这段话发给能在本机运行命令的 AI 编程工具，例如 Codex 或 Claude Code。它会检查电脑、下载并安装，再带你在 T3 Code 或 Orca 中启用。以后更新也可以用这段话。

```text
请在这台电脑上安装或更新 LinguaBridge：https://github.com/GuYuSong/LinguaBridge

1. 先阅读仓库中的 README.md 和安装脚本（Windows 是 install.ps1，macOS 是 install.sh），
   检查这台电脑是否符合 README 的要求。不符合就告诉我缺什么，先不要安装。
2. 从 Releases 下载最新的压缩包，解压到临时文件夹。
   Windows：LinguaBridge-版本号.zip。它需要 .NET 10 运行时（x64），缺少时用 winget 安装 Microsoft.DotNet.Runtime.10。
   macOS：LinguaBridge-版本号-macos.tar.gz，用 curl 下载、用 tar 解压。它不需要 .NET。
   如果还没有发布版本，就下载源码，并安装 .NET 10 SDK（Windows 用 winget 安装 Microsoft.DotNet.SDK.10）。
3. 在解压后的文件夹中运行下面的命令。不要运行“安装或更新.cmd”，它会停下来等待按键。
   Windows：powershell -NoProfile -ExecutionPolicy RemoteSigned -File install.ps1 -AutoStartT3
   macOS：sh install.sh --auto-start-t3
   首次安装要下载约 1.9 GB 的模型，请在后台运行并等它结束。中断后重新运行，会从中断处继续。
4. 退出代码为 0 才算成功。失败时把错误信息原样告诉我，不要修改脚本，也不要跳过文件校验。
5. 成功后删除下载的文件，再根据 README 一步步带我在 T3 Code 或 Orca 中启用翻译。
   需要信任或批准的步骤由我自己确认，不要替我操作。
```

### 在 Windows 上手动安装

1. 安装 [.NET 10 运行时](https://dotnet.microsoft.com/download/dotnet/10.0)（Windows x64），以及 T3 Code 或 Orca。
2. 从 [Releases](../../releases) 下载 `LinguaBridge-版本号.zip`。解压前右键点它，打开 **属性**，勾选 **解除锁定**，否则 Windows 可能拒绝运行安装脚本。
3. 解压后双击 **安装或更新.cmd**。首次安装会下载模型并校验文件。

如果直接下载源码，需要改装 .NET 10 SDK，安装程序会先编译。

### 在 macOS 上手动安装

先安装 T3 Code 或 Orca，再在「终端」中运行下面的命令。它们会下载最新的发布版本并安装，不需要 .NET。首次安装会下载模型并校验文件。

```sh
cd "$(mktemp -d)"
curl -fL "$(curl -fsSL https://api.github.com/repos/GuYuSong/LinguaBridge/releases/latest | grep -o 'https://[^"]*-macos.tar.gz')" | tar -xz --strip-components 1
sh install.sh --auto-start-t3
```

如果直接下载源码，需要先安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)，然后运行其中的 `install.sh`，它会先编译。

程序没有经过 Apple 公证。用浏览器下载的文件会被 macOS 拦下，处理方法见 [使用说明](使用说明.md#安装与更新)。

### 在 T3 Code 中启用

打开 **View** 菜单（Windows 上先按 Alt，macOS 上在屏幕顶部），选择 **Use Custom Frontend…**，填入安装程序最后显示的目录，核对后选择 **Trust and Use**。窗口刷新后，点输入框右侧的 **文/A** 打开面板。

### 在 Orca 中启用

1. 在 **设置 → Plugins → Add plugin → From a folder** 选择 `%LOCALAPPDATA%\LinguaBridge\orca-plugin`，macOS 上是 `~/.linguabridge/orca-plugin`，核对后批准。这个文件夹在 macOS 上是隐藏的，在选择窗口中按 Command+Shift+G 可以粘贴路径。
2. 点窗口右下角状态栏的 **文/A**，在 **更多 → 接入编程工具** 中复制所用工具的命令。
3. 在 **设置 → Agents** 中把该工具的 Command 换成这条命令，保留原有参数，然后新建 Chat。

全部功能、设置和还原方法见 [使用说明](使用说明.md)。

## 数据和隐私

- 默认模型在本机运行，待翻译的文字不离开电脑。选择外部接口或供应商的模型后，文字才会发往该服务，切换前会先征得同意。
- 你输入的原文长期保存在本机，译文保留 7 天。两者都加密，只有当前的 Windows 或 macOS 账号能读取。
- 程序不收集使用数据。

## 工作原理

- **T3 Code**：安装时根据本机的 T3 生成一份界面副本，并在其中加入翻译。原客户端的文件不会改动，可以随时用 **View → Restore Bundled Frontend** 切回。为了让翻译服务随 T3 启动，安装程序会把 T3 设置中 Codex 的命令换成一个启动器，再由它运行原来的 Codex。这项改动可以在面板中还原。
- **Orca**：LinguaBridge 代替原来的命令启动，再由它运行原版工具，并翻译两者之间的消息。登录、权限和工具调用仍由原版工具处理。
- **翻译**：由 [llama.cpp](https://github.com/ggml-org/llama.cpp) 在本机运行 [Hy-MT3 1.8B](https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF)。多个聊天共用一个已加载的模型。

## 开发

需要 .NET 10 SDK 或更新版本。

在 Windows 上：

```powershell
powershell -ExecutionPolicy RemoteSigned -File build.ps1      # 生成 bin\LinguaBridge.exe
powershell -ExecutionPolicy RemoteSigned -File install.ps1    # 安装到 %LOCALAPPDATA%\LinguaBridge
dotnet test tests                                             # 运行测试，不需要模型、T3 或 Orca
```

在 macOS 上：

```sh
sh build.sh          # 生成 bin/osx-arm64/LinguaBridge，Intel Mac 上是 bin/osx-x64/LinguaBridge
sh install.sh        # 安装到 ~/.linguabridge
dotnet test tests    # 设置 LINGUABRIDGE_TEST_PROGRAM 为编译好的程序时，也会测试这个程序本身
```

| 目录 | 内容 |
| --- | --- |
| `src` | 主程序（C#）：翻译、模型、T3 和 Orca 的接入、命令行 |
| `src/Windows`、`src/Mac` | 两个系统各自的部分。类名相同，编译时选用其中一个，因此修改时要两边一起改 |
| `t3-frontend` | T3 中的面板和消息翻译，编译时嵌入主程序 |
| `orca-plugin` | Orca 插件：面板、状态栏和后台 worker |
| `tests` | 测试（MSTest），用模拟的翻译模型和临时文件夹运行，不会碰到已安装的程序和设置 |
| `licenses` | 第三方许可 |

两个面板向主程序发出相同的请求，由 `src/Panel/PanelRequests.cs` 处理。新功能应同时加到两边。

`src/Translation` 中的规则容易顾此失彼：自己编的例句都能通过，换成真实文本仍会出错。`tests/file-names.txt` 是真实的文件名，大多来自公开项目，测试会把每一个放进几十种句子里检查。遇到处理错的文件名，请加进这份列表。

修改 Orca 插件后，用 `orca plugin validate orca-plugin` 检查清单，用 `orca plugin types orca-plugin` 生成类型定义。`orca` 是 Orca 自带的命令行工具，位于它安装目录的 `resources\bin`，macOS 上是 `/Applications/Orca.app/Contents/Resources/bin`。安装后还要运行 `orca plugin update local.lingua-bridge`，Orca 才会换用新版插件。

### 适配新版 T3 Code

所有改动都在 `src/T3/FrontendPatches.cs`，每一处都是一段原文和替换后的内容。文件的哈希不符，或原文没有恰好出现一次时，程序会停止生成，不会留下改了一半的界面。

1. 安装新版 T3 Code，取出它的界面文件：`npx @electron/asar extract "%LOCALAPPDATA%\Programs\t3code\resources\server.asar" t3`，文件在 `t3\apps\server\dist\client`。macOS 上的归档是 `/Applications/T3 Code (Beta).app/Contents/Resources/app.asar`。0.1.18 的界面文件在两个系统上完全相同，新版也请核对哈希。
2. 更新 `SupportedVersion`，以及各文件的名称和 SHA-256。
3. 逐条核对改动。压缩后的变量名每个版本都会变。
4. 编译后运行 `bin\LinguaBridge.exe bridge t3 prepare`（macOS 上是 `bin/osx-arm64/LinguaBridge`），成功后在 T3 中试用发送、回复、排队消息、重新编辑、回答 AI 的提问、采用建议的下一条消息和查看原文。

### 发布

修改 `src/LinguaBridge.csproj` 中的版本号，再推送同名标签，例如 `v1.5.0`。GitHub Actions 会在 Windows 和 macOS 上分别编译、测试和试装，并把两个压缩包发布到 Releases。

## 许可

LinguaBridge 使用 [MIT 许可](LICENSE)。第三方内容使用各自的许可：

| 内容 | 用途 | 许可 |
| --- | --- | --- |
| [Claude Cage](https://github.com/Lee-xeo/Claude-Cage) 的图标 | 包含在本仓库中，用来在 T3 中标明 Cage 供应商 | [MIT](licenses/Claude-Cage-LICENSE.txt) |
| [T3 Code](https://github.com/pingdotgg/t3code) | 在用户的电脑上生成修改后的界面副本，仓库中只有用于定位的片段 | [MIT](licenses/T3-Code-LICENSE.txt) |
| [llama.cpp](https://github.com/ggml-org/llama.cpp) | 安装时下载 | [MIT](licenses/llama.cpp-LICENSE.txt) |
| [Hy-MT3](https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF) | 安装时下载 | [Apache 2.0](licenses/Hy-MT3-LICENSE.txt) |

本项目与上述项目以及 Orca、OpenAI、Anthropic、Google、xAI 等公司没有关联。各产品名称和标志归其所有者所有。
