# CodexSwitcher · Windows 多实例管理器

社区实验项目，非 OpenAI 官方软件。采用 MIT 许可证。仅分发管理器，未包含 ChatGPT、Codex 客户端或 Python。

[English](README.md) · [下载 Windows 版](https://github.com/cwccwc3233/CodexSwitcher/releases/latest)

![中文界面](preview-zh.png)

首次运行按系统界面语言选择中文或英文。点击窗口顶部的 English 或中文即可切换，选择会保存在本机。

## 开始使用

1. 使用 Windows 10/11 x64、.NET Framework 4.8、Windows PowerShell 5.1 和安装包标识为 OpenAI.Codex 的桌面客户端。需要 NTFS 目录联接支持。安装 64 位 Python 3.10–3.14，选择默认用户路径或 Program Files 下的 Python3xx 目录。
2. 先退出客户端并备份 %USERPROFILE%\.codex 和已有的 %LOCALAPPDATA%\CodexProfilesCN。请先用测试账号和非敏感项目验证兼容性。
3. 解压后双击 CodexSwitcher.exe。首次启动请阅读共享说明。首行对应本机默认配置。点击“添加账号”只创建备注，点击“打开”后在官方客户端登录。
4. “切换”将窗口置前。“接续”尝试打开最近更新的本地对话。客户端可能需要重启才能刷新列表。关闭管理器窗口后会在托盘继续运行，右键托盘图标可退出。

## 数据与风险

- 仅用于同一人有权共享的账号。各实例拥有不同的客户端数据和登录目录，但能访问共用的本地会话、SQLite 数据、项目名称、路径和分组。**无法提供账号间的数据隔离**。不要混用公司和私人资料。云端访问权限由各账号决定。
- 工具通过 CODEX_HOME、CODEX_SQLITE_HOME 和目录联接使用本机存储。同步程序每 5 秒检查项目配置，直接修改客户端内部格式。客户端更新、缓存或同时写入可能造成异常。不要同时编辑同一对话。发生冲突时保留两侧版本，请手动统一。删除不会自动传播，已删项目可能重新出现。强制关闭可能中断任务。
- 管理器没有遥测或上传接口。官方客户端会按其自身设置联网。登录信息由客户端管理，可能以明文存放在本机。请勿分享运行目录、数据库、聊天文件、备份、截图或登录文件。
- 关闭同步请从系统托盘退出。退出不会撤销联接或已经合并的内容。若需恢复，请关闭全部实例并从备份还原。副账号 Codex 目录内的 sessions、archived_sessions、thread-writer-locks 可能是指向主目录的联接，切勿清空其内容。

## 从源码构建

在 Windows 上双击 build.cmd，生成 dist\CodexSwitcher.exe。使用 .NET Framework 自带的 C# 编译器，sync.py 嵌入 EXE。运行 python -B test_sync.py 可在临时数据库中测试合并、独立修改和冲突保留。测试不会打开真实账号。程序未签名，建议从审核过的源码构建。

发布二进制时请保留 LICENSE。

