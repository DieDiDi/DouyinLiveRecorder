# 轻录直播助手

桌面端基于原仓库的 DouyinLiveRecorder v4.0.7。Windows 使用 WPF，macOS 使用 Python 和 Tk。

| 平台 | 下载 | 功能 |
| --- | --- | --- |
| Windows x64 | QingLu-Windows-x64.zip | 监控、批量导入、录制设置、文件、登录、推送、托盘 |
| macOS Apple Silicon | QingLu-macOS-arm64.zip | 监控、批量导入、录制设置、文件、抖音 Cookie |
| macOS Intel | QingLu-macOS-x86_64.zip | 同 Apple Silicon 版 |

运行时需要 FFmpeg 和 Node.js。macOS 可以用 Homebrew 安装。Windows 安装后需重新打开应用，让它读取新的 PATH。macOS 的代理和推送高级设置沿用本地 INI。

## 从源码构建

在目标平台安装 Python 3.11。macOS 源码模式还需要 Tk。

~~~sh
python -m pip install -r desktop/requirements-build.txt
python desktop/build.py
~~~

输出在 dist/desktop。macOS 源码启动前生成一次默认模板。

~~~sh
python desktop/prepare.py desktop/defaults
python desktop/macos/app.py
~~~

GitHub Actions 的 QingLu Desktop Release 工作流会分别构建三个架构。全部通过后可发布一个包含三个 ZIP 和 SHA256SUMS.txt 的 Release。打包过程只使用上游配置作为字段定义，凭据和直播间列表以空值初始化。

上游录制引擎版权归 Hmily，采用仓库根目录的 MIT 许可证。
