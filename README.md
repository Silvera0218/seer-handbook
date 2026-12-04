# 赛尔号手册 · Windows 版

[下载 Windows 便携版](https://github.com/Silvera0218/seer-handbook/releases/latest/download/SeerHandbook.exe)

双击 `SeerHandbook.exe` 打开图鉴。按 **Ctrl+F** 输入精灵名称或编号，例如 `5000`。支持 Windows 10 / 11，文字图鉴、配装和对战计算离线可用。

![圣灵谱尼的六款皮肤](docs/preview.png)

## 精灵图鉴

| 精灵页 | 可以查看或调整 |
| --- | --- |
| 档案 | 立绘、种族值、简介，以及有记录的魂印、故事、进化路线、羁绊、因子、专属刻印和道具 |
| 皮肤与外观 | 切换本体与皮肤，点立绘右下角放大。从皮肤图鉴也可回到所属精灵 |
| 技能 | 按学习途径查看等级、威力、PP 和效果。点击「配置技能」选择四个普通槽及独立的第五技能 |
| 配装 | 调整等级、个体、性格、学习力及最多三枚刻印。每项学习力最多 255，总计最多 510，最终六维实时计算 |

每只精灵的有效配装会保存在本机。点击「带入对战」，模拟器会使用相同的技能、刻印和面板。套装图鉴可以从整套外观、套装加成点到各部件；刻印图鉴支持名称、编号、类型和系列检索。

## 对战模拟

双方各上一只精灵。伤害试算显示普通与致命伤害范围，回合记录按先制、速度、命中、PP 和已支持的技能效果推进。可指定随机种子重放。魂印、套装触发、换宠和部分特殊技能的效果仍在模型范围之外；界面中的「计算规则」列有具体范围。[计算依据与回归用例](data/battle/README.md)

## 数据与美术

当前资料收录 4,941 只图鉴精灵，选择「全部形态」可查看 6,537 条记录。皮肤 895 款，套装 481 套，单件 2,132 件，刻印 3,847 枚。皮肤中 892 款使用立绘，另 3 款使用对应的图鉴卡面。2 件装扮和 4 枚刻印暂缺图片，文字资料可查。

原始的 27 个 SQLite 数据库来自火火制作的《火火手册》。皮肤、装备和关联资料以固定版本的公开游戏配置补充，原始数据库保留在仓库中。[原作者鸣谢](data/关于.txt) · [图鉴参考](https://seerinfo.yuyuqaq.cn/tool/monster) · [皮肤参考](https://seerinfo.yuyuqaq.cn/tool/petskin) · [游戏配置快照](https://github.com/SeerAPI/config-sources/tree/701e7d111cfb890acba261106237b49919617270) · [SeerAPI 数据快照](https://github.com/SeerAPI/api-data/tree/25f5935fddb6d5c15a708ba00d86485fa873022d)

18,001 张适屏 PNG 存在本仓库的 `artwork-v1` 分支，索引按游戏资源编号指向固定提交。同一美术可供多个编号共用。客户端附带少量首屏图片，其余按需从 GitHub 读取并缓存在本机。网络不可用时仍可查看已缓存图片。[图片快照](https://github.com/Silvera0218/seer-handbook/tree/e6c827e9d81e7267b91e1cf10bf155f73847e201) · [覆盖清单](data/art/coverage.json)

## 在 Windows 上构建

从 `main` 分支检出源码，使用 Python 3.9+ 和系统的 .NET Framework 4.x 编译器。常规构建直接读取仓库内的快照。

```powershell
.\build.ps1 -Python python
powershell.exe -NoProfile -STA -File tools\verify_battle.ps1
```

生成的程序位于 `dist\SeerHandbook.exe`。玩家配装与图片缓存保存在 `%LOCALAPPDATA%\SeerHandbook`。
