# 对战数据与验证

Windows 精灵详情和对战窗口共用一份配装和面板计算。等级、个体值、25 种性格、学习力和刻印都在本机结算。学习力除以 4 后保留小数，到性格修正后再向下取整。体力单独使用等级偏移。刻印按实际装备条件筛选，学习力每项上限 255、总计上限 510。[网站能力配置器](https://seerinfo.yuyuqaq.cn/tool/calc) · [圣瞳缪斯特攻 254/255 学习力实测](https://news.4399.com/gonglue/seer/jingyanxinde/797541.html)

精灵与技能取自仓库中的手册数据库和补充快照。「第五技能」收录通常、进阶及特殊可选第五技能，物理和特殊攻击分别使用对应的攻防。三个刻印槽使用刻印目录同版的数值，装备满级刻印时将满级基础六维与隐藏六维分别加一次。技能刻印、碎片不计入六维配置。[进阶与第五技能字段示例](https://api.seerapi.com/v1/pet/3156) · [刻印六维字段示例](https://api.seerapi.com/v1/mintmark/42432)

type-relations.json 保存 26 种单属性的有向克制系数，来源为网站作者仓库的提交 dfe8187。构建时按该仓库算法展开单属性、双属性与新增的组合属性。双属性攻击双属性先拆防守方，并保留无效与四倍克制的特殊规则。[单属性原表](https://github.com/WhY15w/seer-types-relation/blob/dfe818764ba963c9a0bebd749aafec47d4b0439d/data/typesRelation.json) · [双属性展开算法](https://github.com/WhY15w/seer-types-relation/blob/dfe818764ba963c9a0bebd749aafec47d4b0439d/index.js)

伤害预览列出满血零强化时的普通与致命红伤。平均红伤计入命中与致命概率，随机浮动枚举 217 至 255 的全部整数。回合模拟继续扣除 PP、比较先制和速度，并更新双方体力、能力等级。已实现的技能效果按编号和参数匹配；未实现的效果会在试算或回合中提示。连击次数在指定区间按均匀分布抽样，同速同先制由界面指定先手方。这两项是本工具的模拟条件。[红伤、致命和命中规则](https://jiangshibiao.github.io/Summary-of-Game-Mechanism-in-Seer/index.html) · [低威力连击的取整实测](https://www.bilibili.com/opus/1173979935440633860)

在仓库根目录构建程序后，使用 Windows PowerShell 运行以下回归校验。它直接读取发布程序内嵌的数据，并实例化 WPF 配装控件。

```powershell
powershell.exe -NoProfile -STA -File tools/verify_battle.ps1
```
