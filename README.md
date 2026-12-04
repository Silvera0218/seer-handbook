# 赛尔号 Windows 图鉴

[下载 Windows 便携版](https://github.com/Silvera0218/seer-handbook/releases/latest/download/SeerHandbook.exe)

在 Windows 10 / 11 上双击 `SeerHandbook.exe`。程序使用系统的 .NET Framework 桌面组件。精灵、技能和其他资料随程序打包，首次启动可离线查询。精灵头像按需联网加载，已下载的头像保存在本机。

左栏选择资料分类，按 Ctrl+F 输入名称或编号。选择精灵可查看简介、种族值和技能；技能目录支持单独检索。部分辅助表沿用原始字段名。

## 数据

本次快照来自用户提供的《火火手册》APK，原作者为火火。data 目录保存 APK 中的 27 个 SQLite 数据库及原作者鸣谢，合计 30 张业务表、70,897 条记录。记录数包含源数据中的重复编号。[火火手册原发布页](https://seerinfo.yuyuqaq.cn/firedict) · [头像参考的精灵图鉴](https://seerinfo.yuyuqaq.cn/tool/monster)

## 从源码构建

在 Windows 上安装 Python 3.9 或更高版本，在仓库根目录运行：

```powershell
.\build.ps1 -Python python
```

构建过程逐库运行 SQLite 完整性检查，再生成嵌入程序的查询数据。成品位于 dist 目录。构建使用 64 位 Windows 自带的 .NET Framework 4.x C# 编译器。
