# 对战数据与验证

Windows 精灵详情和对战窗口共用一份配装和面板计算。等级、个体值、25 种性格、学习力和刻印都在本机结算。学习力除以 4 后保留小数，到性格修正后再向下取整。体力单独使用等级偏移。刻印按实际装备条件筛选，学习力每项上限 255、总计上限 510。[网站能力配置器](https://seerinfo.yuyuqaq.cn/tool/calc) · [圣瞳缪斯特攻 254/255 学习力实测](https://news.4399.com/gonglue/seer/jingyanxinde/797541.html)

精灵与技能取自仓库中的手册数据库和补充快照。「第五技能」收录通常、进阶及特殊可选第五技能，物理和特殊攻击分别使用对应的攻防。三个刻印槽使用刻印目录同版的数值，装备满级刻印时将满级基础六维与隐藏六维分别加一次。技能刻印、碎片不计入六维配置。[进阶与第五技能字段示例](https://api.seerapi.com/v1/pet/3156) · [刻印六维字段示例](https://api.seerapi.com/v1/mintmark/42432)

type-relations.json 保存 26 种单属性的有向克制系数，来源为网站作者仓库的提交 dfe8187。构建时按该仓库算法展开单属性、双属性与新增的组合属性。双属性攻击双属性先拆防守方，并保留无效与四倍克制的特殊规则。[单属性原表](https://github.com/WhY15w/seer-types-relation/blob/dfe818764ba963c9a0bebd749aafec47d4b0439d/data/typesRelation.json) · [双属性展开算法](https://github.com/WhY15w/seer-types-relation/blob/dfe818764ba963c9a0bebd749aafec47d4b0439d/index.js)

伤害预览默认双方满体力、零强化，可以分别设置回合开始体力与套装档位。平均红伤计入命中与致命概率，浮动枚举 217 至 255 的全部整数。回合模拟扣除 PP、比较先制和速度，并更新双方体力、能力等级与装备状态。技能卡和回合记录会标明尚未模拟的效果。连击次数在配置区间内按均匀分布抽样，同速同先制时由界面指定先手方。[红伤、致命和命中规则](https://jiangshibiao.github.io/Summary-of-Game-Mechanism-in-Seer/index.html) · [低威力连击的取整实测](https://www.bilibili.com/opus/1173979935440633860)

## 套装、目镜与称号

装备目录保留 481 套服装、89 件眼部装扮、597 个成就称号。游戏装备表登记了 79 套能力套装和 17 件能力目镜。13 件目镜能独立提供加成，另外 4 件需配齐所属套装。称号依据游戏成就表的 `ability_title` 标记分为 91 个能力称号、506 个外观称号。战斗与配装共用当前穿戴的一个称号。个人名片可展示成就，展示位不叠加战斗能力。[游戏装备配置](https://github.com/SeerAPI/config-sources/blob/701e7d111cfb890acba261106237b49919617270/html5/xml/equip.json) · [游戏称号与成就配置](https://github.com/SeerAPI/config-sources/blob/701e7d111cfb890acba261106237b49919617270/unity/achievements.json)

例如「星光之旅」的称号编号为 494，成就徽章编号为 1349。穿戴后增加 30 攻击、30 防御、30 特攻、30 特防、25 速度和 40 体力。成就文字和彩色称号图片分别取自游戏成就表和游戏资源。有特定精灵或场景限制的称号会在卡片上注明。[星光之旅](https://api.seerapi.com/v1/title/494)

完整穿戴会激活整套能力。典狱官、典狱长等套装另外计入头盔自带的命中加成。四九圣尊、腐蚀者、杰出新兵和苍星四套能力装占用眼部，银翼骑士则可另配一件目镜。旧装扮中也有仅由两件组成的整套，本版 79 套能力装都至少有三个部件，源表没有为任意两件混搭定义额外属性。火火配置器提供套装、目镜和称号三栏，独立腰带可在装备图鉴查看。[火火配置器](https://seerinfo.yuyuqaq.cn/tool/calc) · [腐蚀者实战与眼部搭配](https://www.bilibili.com/read/cv13920586/) · [按部件配置的额外属性](https://github.com/SeerAPI/config-sources/blob/701e7d111cfb890acba261106237b49919617270/html5/xml/equip.json)

面板先合并基础能力、刻印、称号及目镜等固定值，再乘套装百分比并向下取整。玩家对战同时结算双方的玩家装备。普通野怪与 BOSS 对局只结算我方的玩家装备，特定精灵、玩家对战和 BOSS 条件分别检查。对手仍使用所选精灵面板，实际关卡中另设的 BOSS 体力、抗性、技能和规则需要自行区分。[能力加成原理](https://www.bilibili.com/read/cv11168267/) · [场景分类](https://github.com/SeerAPI/api-data/blob/25f5935fddb6d5c15a708ba00d86485fa873022d/data/v1/sharded_data/equip_effective_occasion/id/shards/0000.json)

银翼骑士使普通攻击伤害提高 30%，先出手时合计提高 60%。乾古套装追加 120 点固定伤害，乾古通兽使用时翻倍。清凉大使在玩家对战追加的 66 点会单独结算。回合中可触发反伤、按体力比例附伤、暴击、护盾、回复与能力等级变化，具体以装备卡片为准。单挑无法还原的换宠、异常抗性及各端概率差异会写入装备说明和回合记录。[银翼骑士实测](https://news.4399.com/gonglue/seer/jingyanxinde/618476.html) · [套装实战整理](https://www.bilibili.com/read/cv11158312/) · [称号暴击、命中及抗性测试汇总](https://jiangshibiao.github.io/Summary-of-Game-Mechanism-in-Seer/index.html)

影翼裁决（套装 462）在玩家对战中基础增伤 40%。登场首回合存活时，每损失 10% 体力获得 50 点护罩，最多 300 点。此时每有 50 点护罩，使本次在场的攻击伤害再提升 10 个百分点，最多额外提升 40 个百分点。试算可以选择 40%、50%、60%、70%、80%，实际模拟按该回合结束的状态计算。护罩耗尽后，在场增伤仍然保留。每回合开始时若没有护罩，受到的固定与百分比伤害减少 5%，每损失 15% 体力再减少 5 个百分点，上限 25%。护盾承受攻击红伤，护罩承受固定与百分比伤害。客户端配置公开了数值与条件，同时触发的所有服务端效果仍可能有特定次序。[套装原文及穿戴条件](https://api.seerapi.com/v1/suit/462) · [伤害类型与护罩实测](https://jiangshibiao.github.io/Summary-of-Game-Mechanism-in-Seer/index.html)

胜天之命战甲的攻击伤害每层提升 4%，固定与百分比伤害每层减免 2%，最高 10 层。单挑会依本回合双方是否使用技能、是否击倒对手累计层数。天尊战铠公布了 15% 至 30% 的攻击增伤范围，试算可看两端，自动模拟会提示抽取分布尚未公开。[胜天之命战甲](https://api.seerapi.com/v1/suit/435) · [天尊战铠](https://api.seerapi.com/v1/suit/400)

装备命中按百分点修正基础命中，再乘命中等级、扣除对手闪避，最后限制在 0% 至 100%。红伤按火火手册计算器的取整节点结算。攻防、威力、本系、致命和属性克制先组成基础值并向下取整，加上攻击方套装等加算增伤后再次向下取整。应用守方套装红伤减免后向上取整，最后乘本击的浮动并向下取整。多段攻击按每击所得值乘次数，固定及百分比附伤单独扣除。尚未模拟的特性和独立乘算效果会影响游戏实战结果。[火火手册](https://seerinfo.yuyuqaq.cn/firedict) · [低威力高连击的实测例子](https://www.bilibili.com/opus/1173979935440633860)

攻防、克制和套装增减伤各自的取整位置，可以对照实际配装和 APK 指令逐步复算。[伤害乘区与取整示例](damage-order.md)

仓库中的 `equipment-source.json` 是固定版本的离线输入。在仓库根目录运行 `python tools/battle_equipment.py --refresh` 可以从同一版本的公开源重建，再运行 `build.ps1` 将它写入程序。

在仓库根目录构建程序后，使用 Windows PowerShell 运行以下回归校验。它直接读取发布程序内嵌的数据，并实例化 WPF 配装控件。

```powershell
powershell.exe -NoProfile -STA -File tools/verify_battle.ps1
```
