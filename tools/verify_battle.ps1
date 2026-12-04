param(
    [string]$Binary = (Join-Path $PSScriptRoot '..\dist\SeerHandbook.exe'),
    [string]$CatalogZip
)
# Run using Windows PowerShell (-STA) against the release executable.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework,System.IO.Compression,System.IO.Compression.FileSystem
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path $Binary))
$stream = if ($CatalogZip) { [IO.File]::OpenRead((Resolve-Path $CatalogZip)) }
          else { $app.GetManifestResourceStream('catalog.zip') }
$zip = [IO.Compression.ZipArchive]::new($stream)
try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('battle.json').Open())
    try { $db = [BattleCatalog]::Load($reader.ReadToEnd()) } finally { $reader.Dispose() }
} finally { $zip.Dispose() }

function Check($condition, [string]$message) {
    if (-not $condition) { throw $message }
    Write-Host "OK  $message"
}

$muse = $db.Default(3465)
$muse.NatureId = 8
$muse.Effort[2] = 254
Check ($db.Stats($muse)[2] -eq 399) '圣瞳缪斯，保守 31 个体、254 特攻学习力 → 399'
$muse.Effort[2] = 255
Check ($db.Stats($muse)[2] -eq 400) '255 特攻学习力 → 400，性格修正前保留小数'
$baseStats = $db.Stats($muse)
$muse.MarkIds[0] = 42432
$withMark = $db.Stats($muse)
Check ($withMark[4] - $baseStats[4] -eq 33 -and $withMark[5] - $baseStats[5] -eq 116) '流年·尘砂满级含隐藏：速度 +33、体力 +116'
$muse.Effort[0] = 255
$muse.Effort[5] = 1
$rejected = $false
try { $null = $db.Stats($muse) } catch { $rejected = $true }
Check $rejected '511 学习力触发输入校验'

$pn = $db.Default(5000)
Check ($pn.MoveIds[4] -eq 31143 -and -not $db.Pets[5000].Regular.Contains(31143)) '圣灵谱尼的第五技能使用独立槽位'
$pn.MoveIds[0] = 31143
$rejected = $false
try { $null = $db.Stats($pn) } catch { $rejected = $true }
Check $rejected '第五技能不能装入普通槽'
Check ($db.Factor(1,2) -eq 2 -and $db.Factor(7,4) -eq 0 -and $db.SameType(27,3) -eq 1.5) '单属性克制、地面对飞行无效、双属性的本系修正'
Check ($db.Factor(133,2) -gt 0 -and $db.Pets[4953].Type -eq 133) '新版本远古水系神代·伊优已接入'

$seedPet = $db.Default(1)
$fire = $db.Default(7)
$seedPet.MoveIds = [int[]]@(10003,0,0,0,0)
$fire.MoveIds = [int[]]@(10006,0,0,0,0)
$a = [BattleFighter]::new($db,$seedPet)
$b = [BattleFighter]::new($db,$fire)
$min = [BattleEngine]::Damage($db,$a,$b,$db.Moves[10003],217,$false,1)
$max = [BattleEngine]::Damage($db,$a,$b,$db.Moves[10003],255,$false,1)
Check ($min -eq 42 -and $max -eq 50) '布布种子疾风刃对小火猴，满级零学习力中性普通红伤 42–50'
$b.Hp = 2
Check (([BattleEngine]::Damage($db,$a,$b,$db.Moves[10057],255,$true,1)) -eq 1) '手下留情即使暴击也给 2 HP 目标留下 1 HP'
$sim = [BattleEngine]::Simulate($db,$seedPet,$fire,0,0,[BattlePolicy]::Selected,1,$false)
$again = [BattleEngine]::Simulate($db,$seedPet,$fire,0,0,[BattlePolicy]::Selected,1,$false)
Check (($sim.Log -join '|') -ceq ($again.Log -join '|')) '相同随机种子复现相同逐回合文本'
$left = $db.Default(10)
$left.MoveIds = [int[]]@(10008,0,0,0,0)
$fire.Level = 1
$firstHit = [BattleEngine]::Simulate($db,$left,$fire,0,0,[BattlePolicy]::Selected,2,$false)
Check ($firstHit.Rounds -eq 1 -and $firstHit.LeftHp -eq $db.Stats($left)[5] -and $firstHit.RightHp -eq 0) '一击击倒后，对手不再行动'
$fire.Level = 100
$priority = [BattleEngine]::Simulate($db,$left,$fire,0,0,[BattlePolicy]::Selected,3,$false)
Check ($db.Stats($left)[4] -lt $db.Stats($fire)[4] -and ($priority.Log[0] -split '\r?\n')[1].StartsWith('我方')) '较慢的皮皮使用电光火石，靠先制先行动'
$seedPet.MoveIds = [int[]]@(20001,0,0,0,0)
$fire.MoveIds = [int[]]@(20004,0,0,0,0)
$stall = [BattleEngine]::Simulate($db,$seedPet,$fire,0,0,[BattlePolicy]::Selected,4,$false)
Check ($stall.Outcome -eq '可用 PP 耗尽' -and $stall.Rounds -eq [Math]::Max($db.Moves[20001].Pp,$db.Moves[20004].Pp)) '纯强化/弱化对局耗完 PP 后停止，双方体力保留'

$gear = $db.Default(1)
$plain = $db.Stats($gear)
$gear.TitleId = 154
$gear.EyewearId = 1300773
$gear.SuitId = 337
$outfit = $db.Stats($gear)
Check ($outfit[0] -eq [Math]::Floor(($plain[0]+20)*1.07) -and $outfit[4] -eq [Math]::Floor(($plain[4]+15)*1.07)) '战斗大师、鹰眼目镜的平值先加入，再计算典狱官套装百分比'
Check ($db.Eyewear[1300773].ArtId -eq 1300773 -and $db.Suits[337].ArtId -eq 337) '目镜使用实际服装编号，套装使用整套编号'
Check ($db.CanWearEyewear(365,1300773) -and -not $db.CanWearEyewear(367,1300773) -and $db.CanWearEyewear(367,1300680)) '银翼可另配目镜，四九圣尊限自带眼饰'
$gear.SuitId = 367
$rejected = $false
try { $null = $db.Stats($gear) } catch { $rejected = $true }
Check $rejected '读入互斥的目镜和套装时也会阻止启动'
$gear.EyewearId = 1300680
$gear.TitleId = 0
Check ($db.Stats($gear)[1] -eq $plain[1]+50) '套装自带目镜不重复增加双防'
$gear.SuitId = 473
$gear.EyewearId = 0
Check ($db.Stats($gear,[BattleMode]::PvP)[5] -eq $plain[5] -and $db.Stats($gear,[BattleMode]::PvE)[5] -eq $plain[5] -and $db.Stats($gear,[BattleMode]::Boss)[5] -eq $plain[5]+100) '仅 BOSS 生效的萌萌露露套装区别于普通野怪和玩家对战'
Check ($db.Stats($gear,[BattleMode]::Boss,$false)[5] -eq $plain[5]) '非玩家对手不会获得玩家套装加成'
$gear.SuitId = 303
Check ($db.Stats($gear,[BattleMode]::Boss)[0] -eq $plain[0]) '专属御龙战甲不会给布布种子加属性'
$hyper = $db.Default(1791)
$baseHyper = $db.Stats($hyper)
$hyper.SuitId = 303
Check ($db.Stats($hyper,[BattleMode]::Boss)[0] -eq [Math]::Floor($baseHyper[0]*1.05)) '哈克萨斯在 BOSS 对战获得专属5%加成'

$gear = $db.Default(1)
$gear.SuitId = 365
$gear.MoveIds = [int[]]@(10003,0,0,0,0)
$fire.MoveIds = [int[]]@(10006,0,0,0,0)
$a = [BattleFighter]::new($db,$gear)
$b = [BattleFighter]::new($db,$fire)
$move = $db.Moves[10003]
[BattleEngine]::PreparePreview($a,$b,$move,$null,$false)
Check ([BattleEngine]::Damage($db,$a,$b,$move,255,$false,1) -eq 80) '银翼骑士先手普通红伤 50→80'
[BattleEngine]::PreparePreview($a,$b,$null,$db.Moves[10006],$false)
Check ([BattleEngine]::Damage($db,$a,$b,$move,255,$false,1) -eq 65) '银翼骑士后手普通红伤 50→65'
$gear.SuitId = 377
$gear.TitleId = 152
$a = [BattleFighter]::new($db,$gear)
Check ([BattleEngine]::CriticalChance($a,$b,$move) -eq $move.Crit*6.25+12.5+10) '皇帝战铠、劳动最光荣、技能基础暴击率合算'
$gear.SuitId = 477
$gear.TitleId = 0
$a = [BattleFighter]::new($db,$gear)
$b.Hp = [Math]::Floor($b.Stats[5]/2)-1
Check ([BattleEngine]::CriticalChance($a,$b,$move) -eq 100) '黄金的逆袭对半血以下目标必定暴击'
$b.Hp = $b.Stats[5]
Check ([BattleEngine]::CriticalChance($a,$b,$move) -eq $move.Crit*6.25) '满血目标不触发黄金的逆袭必暴'
$gear.SuitId = 337
$gear.EyewearId = 1300872
$a = [BattleFighter]::new($db,$gear)
Check ($a.Gear.Get('Hit') -eq 7) '典狱官头盔和粒子目镜各计一次独立命中加成'
$gear.SuitId = 425
$gear.EyewearId = 0
$gear.TitleId = 312
$fire.Effort[0] = 255
$fire.Effort[5] = 255
$fire.TitleId = 236
$fire.SuitId = 365
$fixed = [BattleEngine]::Simulate($db,$gear,$fire,0,0,[BattlePolicy]::Selected,0,$true)
Check (($fixed.Log -join '') -match '套装固定伤害 120' -and ($fixed.Log -join '') -match '称号固定伤害 66') '乾古套装与清凉大使分别触发独立固定伤害'
$gear.SuitId = 411
$gear.TitleId = 0
$recovery = [BattleEngine]::Simulate($db,$gear,$fire,0,0,[BattlePolicy]::Selected,1,$true)
Check (($recovery.Log -join '') -match '装备回复 50') '元神守护在受伤的回合末回复50体力'
$gear.SuitId = 375
$incomplete = [BattleEngine]::Simulate($db,$gear,$fire,0,0,[BattlePolicy]::Selected,3,$true)
Check (($incomplete.Log -join '') -match '极暗梦魇套装.*未计入') '未覆盖的异常状态写入回合记录'
Check ($db.Suits.Count -eq 481 -and $db.Eyewear.Count -eq 89 -and $db.Titles.Count -eq 597) '装备与称号快照全量载入'
Check ($db.AbilityTitles.Count -eq 91 -and @($db.Suits.Values | Where-Object IsAbility).Count -eq 79 -and
       @($db.Eyewear.Values | Where-Object IsAbility).Count -eq 17 -and
       @($db.Eyewear.Values | Where-Object { $_.IsAbility -and $_.RequiredSuitId -eq 0 }).Count -eq 13) '79套能力装、13件独立能力目镜加4件配套目镜、91个能力称号均按游戏分类'
$star = $db.AbilityTitles[494]
Check ($star.Name -eq '星光之旅' -and $star.Achievement -eq '15年前的星光，我又看到了。' -and
       $star.AchievementIconId -eq 1349 -and $star.TitleArtId -eq 494 -and ($star.Flat -join ',') -eq '30,30,30,30,25,40') '星光之旅读取称号编号、成就原文、两套原图编号及六维'
$titled = $db.Default(1)
$plainStats = $db.Stats($titled)
$titled.TitleId = 494
foreach ($mode in [BattleMode]::PvP,[BattleMode]::PvE,[BattleMode]::Boss) {
    $player = $db.Stats($titled,$mode,$true)
    $npc = $db.Stats($titled,$mode,$false)
    Check ((@(for ($i=0;$i -lt 6;$i++) {$player[$i]-$plainStats[$i]}) -join ',') -eq '30,30,30,30,25,40' -and
           ($npc -join ',') -eq ($plainStats -join ',')) "星光之旅在 $mode 中完整加到玩家六维，野怪身份面板独立"
}
$titled.TitleId = 1
Check ((-not $db.Titles[1].IsAbility) -and ($db.Stats($titled) -join ',') -eq ($plainStats -join ',') -and
       ($db.AbilityTitles[607].Flat -join ',') -eq '40,20,40,20,0,0') '外观称号保留穿戴，最新节庆礼花计入双攻和双防'

# Exact boundaries from an independent replay of the supplied calculator's
# ARM64 binary64 arithmetic. Inputs set here only affect these test fighters.
$oracleSource = [BattleFighter]::new($db,$db.Default(1))
$oracleTarget = [BattleFighter]::new($db,$db.Default(7))
$probe = [BattleSkill]::new()
$probe.Category = 1; $probe.Type = 8; $probe.Effects = [int[][]]@()
$probe.Power = 90; $oracleSource.Stats[0] = 325; $oracleTarget.Stats[1] = 270
Check ([BattleEngine]::Damage($db,$oracleSource,$oracleTarget,$probe,217,$false,1) -eq 78 -and
       [BattleEngine]::Damage($db,$oracleSource,$oracleTarget,$probe,255,$false,1) -eq 92) 'APK 双精度边界：威力90、攻325、防270的92.99999999999999截为92，红伤78–92'
$probe.Power = 35; $oracleSource.Stats[0] = 600; $oracleTarget.Stats[1] = 180
$ruleField = [BattleGear].GetField('rules',[Reflection.BindingFlags]'Instance,NonPublic')
$oracleRules = $ruleField.GetValue($oracleTarget.Gear)
$oracleRules['Reduce'] = 45
Check ([BattleEngine]::Damage($db,$oracleSource,$oracleTarget,$probe,255,$false,1) -eq 56) 'APK 双精度边界：100×0.55 的结果略高于55，45%减伤向上取整为56'
$oracleRules.Clear()
$oracleSource.Stats[0] = 101; $oracleTarget.Stats[1] = 103
$oracleSource.Stage[0] = 1; $oracleTarget.Stage[1] = -1
Check ([BattleEngine]::Damage($db,$oracleSource,$oracleTarget,$probe,255,$false,1) -eq 66) '攻击+1、防御-1时保留强化的小数，151.5攻对68.666…防得66红伤'
$ice = [BattleFighter]::new($db,$db.Default(851))
$pony = [BattleFighter]::new($db,$db.Default(300))
$ice.Stats[0] = 602; $pony.Stats[1] = 393; $probe.Type = 9; $probe.Power = 1
Check ([BattleEngine]::Damage($db,$ice,$pony,$probe,217,$false,90) -eq 90 -and
       [BattleEngine]::Damage($db,$ice,$pony,$probe,254,$false,90) -eq 90 -and
       [BattleEngine]::Damage($db,$ice,$pony,$probe,255,$false,90) -eq 180) '低威力实测样本：冰系本系打谱尼，90连击按每击取整，浮动217–254打90、255打180'

# Deterministic node tests use the real selected suit / move / catalogue. Setting
# the panel to round numbers makes the exact ten/fifteen-percent HP thresholds observable.
$shadow = $db.Default(1); $shadow.SuitId = 462
$defending = $db.Default(7); $defending.SuitId = 474
$s = [BattleFighter]::new($db,$shadow)
$d = [BattleFighter]::new($db,$defending)
$s.Stats[0] = 100; $d.Stats[1] = 100
$neutral = $db.Moves[10001]
[BattleEngine]::PreparePreview($s,$d,$neutral,$null,$false)
Check (([BattleEngine]::SuitBoostSteps($s) -join ',') -eq '40,50,60,70,80' -and
       [BattleEngine]::DamageModifiers($s,$d,$false).SuitAttackPercent -eq 40) '影翼裁决仅有五档，初次登场自动40%'
foreach ($pair in @(@(40,39,33,69,58),@(80,50,42,89,75))) {
    [BattleEngine]::SetSuitPreview($s,$pair[0])
    Check ([BattleEngine]::Damage($db,$s,$d,$neutral,255,$false,1) -eq $pair[1] -and
           [BattleEngine]::Damage($db,$s,$d,$neutral,217,$false,1) -eq $pair[2] -and
           [BattleEngine]::Damage($db,$s,$d,$neutral,255,$true,1) -eq $pair[3] -and
           [BattleEngine]::Damage($db,$s,$d,$neutral,217,$true,1) -eq $pair[4]) "影翼 $($pair[0])% 对天人套：31.4裸伤分区取整，守方普通10%／致命20%向上取整后才浮动"
}
$badStep = $false
try {[BattleEngine]::SetSuitPreview($s,45)} catch {$badStep = $true}
[BattleEngine]::SetSuitPreview($s,$null)
$pveShadow = [BattleFighter]::new($db,$shadow,[BattleMode]::PvE)
Check ($badStep -and [BattleEngine]::DamageModifiers($s,$d,$false).SuitAttackPercent -eq 40 -and
       [BattleEngine]::SuitBoostSteps($pveShadow).Length -eq 0 -and [BattleEngine]::DamageModifiers($pveShadow,$d,$false).SuitAttackPercent -eq 0) '试算拒绝45%，恢复自动与切换野怪场景均回到各自的实际状态'
$lunar = $db.Default(3681); $lunar.SuitId=462; $lunar.TitleId=311
$lunarFighter = [BattleFighter]::new($db,$lunar)
[BattleEngine]::SetSuitPreview($lunarFighter,70)
$combined = [BattleEngine]::DamageModifiers($lunarFighter,$d,$false)
Check ($combined.SuitAttackPercent -eq 70 -and $combined.OtherAttackPercent -eq 50) '月玲珑专属称号的50%与影翼70%各列一项，无重复加算'
$privateStatic = [Reflection.BindingFlags]'NonPublic,Static'
$endTurn = [BattleEngine].GetMethod('RoundEnd',$privateStatic)
$extra = [BattleEngine].GetMethod('ExtraDamage',$privateStatic)
$startTurn = [BattleGear].GetMethod('BeginRound',[Reflection.BindingFlags]'NonPublic,Instance')
$notes = [Collections.Generic.List[string]]::new()
foreach ($pair in @(@(99,0,40),@(100,50,50),@(299,100,60),@(300,150,70),@(400,200,80),@(599,250,80),@(600,300,80),@(990,300,80))) {
    $s = [BattleFighter]::new($db,$shadow)
    $s.Stats[5] = 1000; $s.Hp = 1000 - $pair[0]
    $null = $endTurn.Invoke($null,[object[]]@($s,$d,$notes))
    Check ($s.Gear.Barrier -eq $pair[1] -and $s.Gear.Shield -eq 0 -and
           [BattleEngine]::DamageModifiers($s,$d,$false).SuitAttackPercent -eq $pair[2]) "首回合存活失去 $($pair[0])/1000 HP → 护罩 $($pair[1])、在场攻击增伤 $($pair[2])%"
}
$s = [BattleFighter]::new($db,$shadow); $s.Stats[5]=1000; $s.Hp=600
$null = $endTurn.Invoke($null,[object[]]@($s,$d,$notes))
$null = $startTurn.Invoke($s.Gear,[object[]]@(2,$s.Hp,1000))
Check ([BattleEngine]::DamageModifiers($d,$s,$false).FixedReductionPercent -eq 0 -and
       $extra.Invoke($null,[object[]]@($s,250,'固定伤害',$notes)) -eq 50 -and $s.Gear.Barrier -eq 0 -and $s.Hp -eq 550 -and
       [BattleEngine]::DamageModifiers($s,$d,$false).SuitAttackPercent -eq 80 -and
       [BattleEngine]::DamageModifiers($d,$s,$false).FixedReductionPercent -eq 0) '200护罩先吸收250固伤，破罩后本回合无新减免，在场80%增伤保留'
$null = $startTurn.Invoke($s.Gear,[object[]]@(3,$s.Hp,1000))
Check ([BattleEngine]::DamageModifiers($d,$s,$false).FixedReductionPercent -eq 20 -and
       $extra.Invoke($null,[object[]]@($s,100,'百分比伤害',$notes)) -eq 80) '下回合开始才判无罩，已掉45%体力，100点额外伤害只扣80HP'
foreach ($pair in @(@(100,5),@(86,5),@(85,10),@(70,15),@(55,20),@(40,25),@(1,25))) {
    [BattleEngine]::SetPreviewVitality($s,$pair[0])
    $info = [BattleEngine]::DamageModifiers($d,$s,$false)
    Check ($info.FixedReductionPercent -eq $pair[1] -and $info.SuitDefensePercent -eq 0) "无护罩、$($pair[0])%体力 → 固伤及百分比减免$($pair[1])%，红伤减免0%"
}
$victoryBuild = $db.Default(1); $victoryBuild.SuitId = 435
$victor = [BattleFighter]::new($db,$victoryBuild)
[BattleEngine]::SetSuitPreview($victor,20)
Check ([BattleEngine]::SuitBoostSteps($victor).Count -eq 11 -and
       [BattleEngine]::DamageModifiers($d,$victor,$false).FixedReductionPercent -eq 10 -and
       [BattleEngine]::DamageModifiers($victor,$d,$false).SuitAttackPercent -eq 20) '胜天之力5层对应红伤+20%、固定与百分比减免10%'
$victoryBuild.MoveIds = [int[]]@(10003,0,0,0,0)
$training = $db.Default(7); $training.MoveIds = [int[]]@(20004,0,0,0,0)
$victoryDuel = [BattleEngine]::Simulate($db,$victoryBuild,$training,0,0,[BattlePolicy]::Selected,0,$true)
Check ($victoryDuel.Log[0] -like '*胜天之力 1 层*' -and $victoryDuel.Log[1] -like '*胜天之力吸取*' -and
       $victoryDuel.Log[1] -like '*胜天之力 2 层*') '完整对局从未叠层出战，第二回合才按首层吸取体力，回合末累加到两层'
$shadow.MoveIds = [int[]]@(10003,0,0,0,0)
$counter = $db.Default(7); $counter.MoveIds = [int[]]@(10006,0,0,0,0)
$shadowDuel = [BattleEngine]::Simulate($db,$shadow,$counter,0,0,[BattlePolicy]::Selected,5,$true)
Check ($shadowDuel.Log[0] -match '首回合存活，获得[1-9]\d*点护罩，本次在场攻击增伤(50|60|70|80)%' -and
       ($shadowDuel.Log -join '' | Select-String -Pattern '首回合存活' -AllMatches).Matches.Count -eq 1) '从真实技能入口自动发护罩，每次在场只在首回合结算一次'
$venom = $db.Default(1); $venom.SuitId = 404; $venom.MoveIds = [int[]]@(10003,0,0,0,0)
$venomFighter = [BattleFighter]::new($db,$venom)
Check (([BattleEngine]::SuitBoostSteps($venomFighter) -join ',') -eq '0,30') '毒液战甲支持百分比附伤成功／未造成两种红伤预览'
$venomOutcomes = foreach ($seed in 1..6) {
    [BattleEngine]::Simulate($db,$venom,$training,0,0,[BattlePolicy]::Selected,$seed,$true).Log[0]
}
Check (@($venomOutcomes -match '毒液百分比伤害 [1-9]').Count -gt 0 -and
       @($venomOutcomes -match '毒液未造成百分比伤害，本回合攻击增伤30%').Count -gt 0) '实际回合分别复现毒液战甲15%最大体力附伤、未附伤时30%攻击增伤'

$gear.SuitId = 448
$dark = [BattleFighter]::new($db,$gear,[BattleMode]::Boss)
Check ($dark.Gear.Shield -eq 300 -and [BattleEngine]::CriticalChance($dark,$b,$move) -eq 100) '漆黑天使在 BOSS 战首发时获得300点护盾、首次攻击必暴'
$shieldLog = [BattleEngine]::Simulate($db,$gear,$fire,0,0,[BattlePolicy]::Selected,2,$false,[BattleMode]::Boss)
Check (($shieldLog.Log -join '') -match '护盾抵挡') 'BOSS 对局中的红伤先扣减护盾'
$gear.SuitId = 427
$wind = [BattleFighter]::new($db,$gear)
$aimed = [BattleSkill]::new()
$aimed.Hit = 95
Check ([BattleEngine]::Accuracy($b,$wind,$aimed) -eq 0) '御风首回合可躲避普通技能'
$aimed.MustHit = $true
Check ([BattleEngine]::Accuracy($b,$wind,$aimed) -eq 100) '必中技能无视御风的闪避'

$editor = [BattleEditor]::new($db,5000,$false)
$profile = $db.Default(5000)
$profile.Effort[0] = 255
$profile.MarkIds[0] = 42432
$editor.Apply($profile)
$copy = $editor.Export()
Check ($copy.Effort[0] -eq 255 -and $copy.MarkIds[0] -eq 42432 -and $copy.MoveIds[4] -eq 31143) '实际 WPF 配置控件保留学习力、刻印和第五技能'
Write-Host ("{0} 个精灵 / {1} 个所学技能 / {2} 种面板刻印" -f $db.Pets.Count,$db.Moves.Count,$db.Marks.Count)
