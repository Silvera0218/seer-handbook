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

$editor = [BattleEditor]::new($db,5000,$false)
$profile = $db.Default(5000)
$profile.Effort[0] = 255
$profile.MarkIds[0] = 42432
$editor.Apply($profile)
$copy = $editor.Export()
Check ($copy.Effort[0] -eq 255 -and $copy.MarkIds[0] -eq 42432 -and $copy.MoveIds[4] -eq 31143) '实际 WPF 配置控件保留学习力、刻印和第五技能'
Write-Host ("{0} 个精灵 / {1} 个所学技能 / {2} 种面板刻印" -f $db.Pets.Count,$db.Moves.Count,$db.Marks.Count)
