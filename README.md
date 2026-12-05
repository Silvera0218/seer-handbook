# 赛尔号手册 · Windows 版

[下载 Windows 便携版](https://github.com/Silvera0218/seer-handbook/releases/latest/download/SeerHandbook.exe)

双击 `SeerHandbook.exe` 打开图鉴。按 **Ctrl+F** 输入精灵名称或编号，例如 `5000`。支持 Windows 10 / 11，文字图鉴、配装和对战计算离线可用。

![精灵图鉴的头像阵列、立绘和信息分栏](docs/preview.png)

## 精灵图鉴

| 精灵页 | 可以查看或调整 |
| --- | --- |
| 档案 | 宽屏左侧按头像切换精灵，中间展示本体原画、名字与刻印，右侧显示当前配装的六维和已配技能。竖屏直接点精灵进入原画和档案，可继续查看种族值、简介、魂印、故事及关联资料 |
| 皮肤与外观 | 选中皮肤，点立绘或「查看原图」。在原图页点画面可收起工具，也可切换图源、以 100% 查看或保存原文件 |
| 技能 | 按学习途径查看等级、威力、PP 和效果。点击「配置技能」选择四个普通槽及独立的第五技能 |
| 配装 | 调整等级、个体、性格和学习力。三个刻印孔位分别打开图标背包。套装、目镜和称号在「装备」页选择，最终六维实时计算 |

每项学习力最多 255，总计最多 510。配装按精灵保存在本机。在精灵图鉴点右上角「对战模拟」或「带入对战」，我方都会载入这只精灵最新的学习力、三个刻印孔、配招和装备。套装图鉴可以点进各部件，刻印图鉴支持按名称、编号、类型和系列查找。

点击精灵目录的「全部属性」，在单属性或双属性页点游戏图标，再点「确认」。属性和名称搜索可以叠加。竖屏先显示可搜索的精灵目录，点头像进入精灵，返回目录后仍停在原来的查询和选中项。宽屏可以并排浏览目录、立绘和资料。

## 对战模拟

在「对阵配置」点「我方」或「对方」切换正在编辑的精灵。先看配招，点「培养设置」调整等级、个体值和性格。点刻印孔位、套装或目镜，通过图标和名称选择或卸下。套装和目镜可筛「全部／能力／外观」。79 套能力套装、17 件能力目镜带有游戏效果，其中 4 件目镜需要配齐所属套装。占用眼部的套装有佩戴限制。

称号可筛「全部称号／纪念称号／属性称号」。选中后可见游戏徽章、对应成就和属性效果。597 个称号中有 91 个属性称号。例如「星光之旅」令攻击、特攻、防御、特防各 +30，速度 +25，体力 +40。

刻印背包支持按角数、专属与非专属筛选，也可按攻击、特攻、双防、速度或体力排序。属性刻印有几条基础属性词条就是几角。例如「流年·尘砂」有速度和体力两条，满级连隐藏加成分别是 +33 和 +116。游戏客户端按全能刻印的 `BaseAttriValue` 或其他类型的 `Arg` 统计非零项，额外的隐藏加成单列。技能刻印可在详情查看对应技能和效果。[刻印配置快照](data/equipment/marks.json)

![刻印背包中的图标、三个装备孔位和试装面板](docs/marks.png)

底栏可随时切换「对阵配置」「伤害试算」「回合对战」。试算时点精灵切换出招方，点「出招技能」换招。伤害数字下方显示占当前体力的比例，以及无护盾目标命中后的剩余体力。点「试算条件」调整当前一方的起始体力和套装增伤，展开「伤害明细」可看克制、命中和平均伤害。影翼裁决可试算 40%、50%、60%、70%、80% 五档。

![影翼裁决与晨曦之星战甲的双向伤害试算](docs/damage.png)

[390 × 700 竖屏试算](docs/damage-phone.png) · [调整体力与套装增伤](docs/trial-conditions.png)

点「开始对战」，再点我方的一招推进一个回合。第五技能单独显示，当前 PP 和双方体力随出招更新。回看历史时，血量、PP 和行动记录一起回到当时的状态。去试算比较另一招，再回来可以接着原局打。「自动推演」从满体力开新局，按选定策略打到结束。

![逐回合对战与技能剩余 PP](docs/battle.png)

支持玩家对战、普通野怪和 BOSS 三种场景。影翼裁决在实战中按首回合实际损血发放护罩。当前模拟单精灵对单精灵，魂印、换宠与部分特殊技能尚未覆盖。[伤害乘区与取整示例](data/battle/damage-order.md) · [装备效果与回归用例](data/battle/README.md) · [界面取舍与参考](docs/interaction.md)

## 数据与美术

当前资料收录 4,941 只图鉴精灵，选择「全部形态」可查看 6,537 条记录。另有 895 款皮肤、481 套套装、2,132 件装扮和 3,847 枚刻印。对战配装收录 89 件目镜和 597 个称号。2 件装扮和 4 枚刻印暂缺图片，文字资料可查。

原始的 27 个 SQLite 数据库来自火火制作的《火火手册》。皮肤、装备和关联资料以固定版本的公开游戏配置补充，原始数据库保留在仓库中。[原作者鸣谢](data/关于.txt) · [图鉴参考](https://seerinfo.yuyuqaq.cn/tool/monster) · [皮肤参考](https://seerinfo.yuyuqaq.cn/tool/petskin) · [游戏配置快照](https://github.com/SeerAPI/config-sources/tree/701e7d111cfb890acba261106237b49919617270) · [SeerAPI 数据快照](https://github.com/SeerAPI/api-data/tree/25f5935fddb6d5c15a708ba00d86485fa873022d)

4,941 只图鉴精灵都有淘米的原尺寸立绘、游戏 PNG 头像和另一版原尺寸立绘。第二幅立绘中，421 只已逐字节核对网站「图源 1」，其余 4,520 只使用游戏美术包原图，标为「游戏立绘」。2,995 只另有 H5 图鉴卡面，4,899 只有网站备用 WebP 头像。左侧列表优先使用游戏头像。点击「查看原图」可切换并保存当前精灵已有的图源。[精灵原图快照](https://github.com/Silvera0218/seer-handbook/tree/244e8fa6d5914252d101a566bd96bb032f9161e8) · [精灵原图索引](data/art/pet-originals.json)

皮肤原图存在本仓库的 `skin-originals` 分支。895 款均有原始图鉴卡面，其中 892 款另有立绘。按游戏配置与其他形态共用的图片标为「共用立绘」。经典雷伊、提坦和盖亚（皮肤编号 728、730、731）直接打开各自的原始卡面。客户端校验每个原文件的 Git 哈希，保留尺寸、透明画布和编码。「保存原图」可导出 PNG 立绘、PNG 卡面、游戏原始 PNG 头像或网页原始 WebP 头像。已缓存的文件可以离线打开。[原图文件](https://github.com/Silvera0218/seer-handbook/tree/5db73eeea37732e7833c01437b3cce421cd6e1ec) · [原图索引](data/art/skin-originals.json)

18,001 张图鉴预览 PNG 存在 `artwork-v1` 分支。精灵与皮肤的列表头像使用同一套 80 × 80 透明缩略图规格，随程序提供。刻印、套装和目镜的背包缩略图也可离线使用。「图片缓存」显示已下载原图与预览的占用，可以分别清理。桌面入口在左下角，竖屏从目录右上角的「…」进入。配装和另存的原图独立保存。[预览图快照](https://github.com/Silvera0218/seer-handbook/tree/e6c827e9d81e7267b91e1cf10bf155f73847e201) · [覆盖清单](data/art/coverage.json)

## 在 Windows 上构建

从 `main` 分支检出源码，使用 Python 3.9+ 和系统的 .NET Framework 4.x 编译器。常规构建直接读取仓库内的快照。

```powershell
.\build.ps1 -Python python
powershell.exe -NoProfile -STA -File tools\verify_battle.ps1
powershell.exe -NoProfile -STA -File tools\verify_battle_loadouts.ps1
powershell.exe -NoProfile -STA -File tools\verify_battle_forecast.ps1
powershell.exe -NoProfile -STA -File tools\verify_battle_play.ps1
powershell.exe -NoProfile -STA -File tools\verify_handbook_navigation.ps1
powershell.exe -NoProfile -STA -File tools\verify_skin_originals.ps1
powershell.exe -NoProfile -STA -File tools\verify_handbook_filters.ps1 -LiveOriginals
powershell.exe -NoProfile -STA -File tools\verify_art_cache.ps1
```

生成的程序位于 `dist\SeerHandbook.exe`。玩家配装与图片缓存保存在 `%LOCALAPPDATA%\SeerHandbook`。
