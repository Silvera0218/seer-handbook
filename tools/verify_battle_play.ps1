param(
    [string]$Exe=(Join-Path $PSScriptRoot '..\dist\SeerHandbook.exe'),
    [string]$ScreenshotDirectory,
    [string]$OriginalBodyDirectory,
    [switch]$PanelOnly
)
# Windows PowerShell -STA. PanelOnly is for the isolated development assembly.
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw '请用 Windows PowerShell -STA 运行' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,UIAutomationProvider,UIAutomationTypes,System.IO.Compression,System.IO.Compression.FileSystem
. (Join-Path $PSScriptRoot 'capture_wpf.ps1')
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$instance=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,Public,NonPublic'
function Field($obj,[string]$name) { return ,($obj.GetType().GetField($name,$instance).GetValue($obj)) }
function Field-ByType($obj,$type) {
    $field=$obj.GetType().GetFields($instance) | Where-Object FieldType -eq $type | Select-Object -First 1
    if (-not $field) { throw "找不到 $($type.Name) 控件" }
    return ,($field.GetValue($obj))
}
function Check($ok,[string]$message) { if (-not $ok) { throw $message }; Write-Host "PASS $message" }
function Click($button) {
    if (-not $button.IsEnabled) { throw '试图点击已禁用的按钮' }
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Pump([int]$ms=45) {
    $loop=[Windows.Threading.DispatcherFrame]::new()
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({$timer.Stop();$loop.Continue=$false}.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($loop)
}
function Wait-For([scriptblock]$predicate,[string]$message) {
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while (-not (& $predicate)) { if ($clock.Elapsed.TotalSeconds -gt 60) { throw $message }; Pump 65 }
}
function Read-Text($zip,[string]$path) {
    $reader=[IO.StreamReader]::new($zip.GetEntry($path).Open())
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}
function Log-Hash($lines) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join '|')))).Replace('-','') }
    finally { $sha.Dispose() }
}
function Capture($window,[string]$name) {
    if (-not $ScreenshotDirectory) { return }
    $null=[IO.Directory]::CreateDirectory($ScreenshotDirectory)
    Save-WpfClientImage $window (Join-Path $ScreenshotDirectory $name)
}
function Kit([int]$id,[int[]]$moves) {
    $build=$db.Default($id)
    $build.MoveIds=$moves
    return $build
}
function Cards($panel) { return ,@( (Field $panel 'cards') | ForEach-Object { Field $_ 'Button' } ) }
function Card-Name($button) {
    return [Windows.Automation.AutomationProperties]::GetName($button)
}
function Invoke-VisibleMove($surface,$button) {
    $surface.UpdateLayout()
    foreach($x in @(3.0,($button.ActualWidth-3.0))) {
        $at=$button.TranslatePoint([Windows.Point]::new($x,$button.ActualHeight/2),$surface)
        $hit=$surface.InputHitTest($at)
        while($hit -and $hit -isnot [Windows.Controls.Button]){$hit=[Windows.Media.VisualTreeHelper]::GetParent($hit)}
        if(-not [object]::ReferenceEquals($button,$hit)){throw '技能行左右边缘没有命中同一按钮'}
    }
    $peer=[Windows.Automation.Peers.UIElementAutomationPeer]::CreatePeerForElement($button)
    $pattern=$peer.GetPattern([Windows.Automation.Peers.PatternInterface]::Invoke)
    [Windows.Automation.Provider.IInvokeProvider].GetMethod('Invoke').Invoke($pattern,@())
    Pump 30
}
function Stage-Matches($stage,$frame) {
    $leftHp=Field (Field $stage 'ally') 'hpText'
    $rightHp=Field (Field $stage 'enemy') 'hpText'
    $number=(Field $stage 'number').Text
    return $leftHp.Text -eq "$($frame.Left.Hp) / $($frame.Left.MaxHp)" -and
        $rightHp.Text -eq "$($frame.Right.Hp) / $($frame.Right.MaxHp)" -and
        $number -match ('(?<!\d)0*'+$frame.Round+'(?!\d)')
}
function Bars-Match($stage,$frame) {
    $ally=(Field (Field $stage 'ally') 'fraction').ScaleX
    $enemy=(Field (Field $stage 'enemy') 'fraction').ScaleX
    return [Math]::Abs($ally-$frame.Left.Hp/[double]$frame.Left.MaxHp) -lt 0.002 -and
        [Math]::Abs($enemy-$frame.Right.Hp/[double]$frame.Right.MaxHp) -lt 0.002
}
function Select-TrialMove($window,$strip,[int]$moveId) {
    $move=$strip.Items | Where-Object Id -eq $moveId | Select-Object -First 1
    if (-not $move) {throw "试算中找不到技能 $moveId"}
    $row=Field $window 'moveButton'
    if(-not $row.IsVisible){throw '出招技能入口不可见'}
    $state=@{Chosen=$false;Error=$null}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(80)
    $timer.add_Tick({
        $timer.Stop()
        $dialog=$window.OwnedWindows | Where-Object IsVisible | Select-Object -First 1
        try {
            if(-not $dialog -or -not $strip.IsVisible){throw '未打开出招技能选择器'}
            $strip.ScrollIntoView($move);$strip.UpdateLayout()
            $item=$strip.ItemContainerGenerator.ContainerFromItem($move)
            if(-not $item -or -not $item.IsVisible){throw "试算技能 $moveId 不可见"}
            $button=Find-Button $item $move.Label
            if(-not $button -or -not $button.IsVisible){throw "试算技能 $moveId 缺少可点击的行"}
            Click $button
            $state.Chosen=$true
        } catch { $state.Error=$_;if($dialog -and $dialog.IsVisible){$dialog.Close()} }
    }.GetNewClosure())
    $timer.Start();Click $row
    if($state.Error){throw $state.Error}
    if(-not $state.Chosen -or $strip.SelectedItem.Id -ne $moveId -or (Field $window 'moveSummary').Text -ne $move.Label){throw "试算未切换到技能 $moveId"}
}
function Find-Button($control,[string]$caption) {
    if ($control -is [Windows.Controls.Button] -and ([string]$control.Content -eq $caption -or (Card-Name $control) -eq $caption)) {return $control}
    for ($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($control);$i++) {
        $button=Find-Button ([Windows.Media.VisualTreeHelper]::GetChild($control,$i)) $caption
        if($button){return $button}
    }
}
function Set-PolicyInDialog($window,[int]$choice,[bool]$apply,[string]$expectedApply) {
    $state=@{Complete=$false;Error=$null;Caption=$null}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(75)
    $timer.add_Tick({
        $timer.Stop()
        $dialog=$window.OwnedWindows | Where-Object IsVisible | Select-Object -First 1
        try {
            if(-not $dialog -or $dialog.Title -ne '推演设置'){throw '未打开推演设置'}
            if(-not (Find-Button $dialog '应用')){throw '刚打开设置时，按钮应显示应用'}
            (Field $window 'policy').SelectedIndex=$choice
            $commit=Find-Button $dialog $expectedApply
            if(-not $commit){throw "设置变更后按钮应显示 $expectedApply"}
            $state.Caption=$commit.Content
            $button=if($apply){$commit}else{Find-Button $dialog '取消'}
            if(-not $button){throw '推演设置缺少结束按钮'}
            Click $button
        } catch { $state.Error=$_;if($dialog -and $dialog.IsVisible){$dialog.Close()} } finally { $state.Complete=$true }
    }.GetNewClosure())
    $timer.Start()
    Click (Field $window 'settings')
    if($state.Error){throw $state.Error}
    if(-not $state.Complete){throw '推演设置未收到选择'}
    return $state.Caption
}

$stream=$asm.GetManifestResourceStream('catalog.zip')
$zip=[IO.Compression.ZipArchive]::new($stream)
$icons=@{}
try {
    $db=[BattleCatalog]::Load((Read-Text $zip 'battle.json'))
    $artIndex=Read-Text $zip 'art-index.json'
    foreach ($entry in $zip.Entries | Where-Object FullName -like 'type/*.png') {
        $inputStream=$entry.Open()
        $buffer=[IO.MemoryStream]::new()
        try { $inputStream.CopyTo($buffer);$icons[$entry.FullName]=$buffer.ToArray() }
        finally { $buffer.Dispose();$inputStream.Dispose() }
    }
} finally { $zip.Dispose() }
$iconReader=[Func[string,byte[]]]{param($key) return ,($icons[$key])}
$art=[ArtImages]::new($iconReader,$artIndex)

$a=Kit 1 @(10003,20001,10001,0,0);$b=Kit 7 @(10006,20004,10007,0,0)
# Archived v2.1.0 release FC9D3A10…7DA3, before the round engine was split.
$reference=@(
    @(0,1,$false,0,0,4,134,0,'A21C4593A0C36D32E417C28FB4344F390671CCE6B80EE074B026E16304D283EE'),
    @(1,31,$true,0,0,4,87,0,'6FC539A045E3C3A7E21FD9C8DCD5A743C36DE14B5BEEB9A15FF686C3B259977B'),
    @(1,31,$true,462,447,3,0,230,'68ADE2A9E4103023018C2463F0AA837C0611C1F91CD1376DC72CB805275C981C')
)
foreach ($r in $reference) {
    $policy=[BattlePolicy]$r[0];$seed=[int]$r[1];$room=[bool]$r[2]
    $a.SuitId=$r[3];$b.SuitId=$r[4]
    $old=[BattleEngine]::Simulate($db,$a,$b,0,0,$policy,$seed,$room,[BattleMode]::PvP)
    $session=[BattleSession]::new($db,$a,$b,$seed,$room,[BattleMode]::PvP)
    while (-not $session.Finished) {
        $slot=if ($policy -eq [BattlePolicy]::Rotation) { $session.Current.Round % 3 } else { 0 }
        $null=$session.Step($slot,$slot)
    }
    $logs=@($session.History | Select-Object -Skip 1 | ForEach-Object Log)
    Check ($old.Rounds -eq $r[5] -and $session.Current.Round -eq $r[5] -and
        $session.Current.Outcome -eq $old.Outcome -and $old.LeftHp -eq $r[6] -and $old.RightHp -eq $r[7] -and
        (Log-Hash $old.Log) -eq $r[8] -and (Log-Hash $logs) -eq $r[8]) "固定种子 $seed、套装 $($r[3]) / $($r[4]) 的整场与逐回合完整记录、胜负和体力均吻合旧正式版"
}
Check ($session.History[0].Left.Barrier -eq 0 -and $session.History[1].Left.Barrier -eq 300 -and
    $session.History[1].EndNotes[0].Contains('300点护罩')) '首回合的套装护罩实际写入该回合快照和阶段事件'
$dark=Kit 1 @(10001,0,0,0,0);$dark.SuitId=448
$foe=Kit 7 @(10006,0,0,0,0);$foe.SuitId=448
$guarded=[BattleSession]::new($db,$dark,$foe,3,$true,[BattleMode]::Boss)
$guardedTurn=$guarded.Step(0,0)
Check ($guarded.History[0].Left.Shield -eq 300 -and $guarded.History[0].Right.Shield -eq 0 -and
    $guardedTurn.Left.Shield -lt 300 -and $guardedTurn.Left.Hp -eq $guardedTurn.Left.MaxHp) 'BOSS 模式仅玩家获得开场护盾，回合先扣盾再结算 HP'
$a.SuitId=0;$b.SuitId=0
$s=[BattleSession]::new($db,$a,$b,1,$false,[BattleMode]::PvP)
$initial=$s.Current;$a.MoveIds[0]=0;$b.Level=1
$caught=$false;try { $null=$s.Step(0,4) } catch { $caught=$true }
Check ($caught -and $s.Current.Round -eq 0 -and $s.History.Count -eq 1) '拒绝空槽后回合与历史位置都未变'
$first=$s.Play(0,[BattlePolicy]::Selected,0)
Check ($first.Left.Hp -eq 222 -and $first.Right.Hp -eq 184 -and -not $first.LeftFirst -and
    $first.Actions[0].MoveId -eq 10006 -and $first.Actions[1].MoveId -eq 10003 -and
    $first.Actions[0].RedDamage -eq 29 -and $first.Actions[1].RedDamage -eq 45) '拒绝非法出招、修改源配装之后，首回合仍依原配置与种子先抓后疾风刃'
Check ($initial.Left.Pp[0] -eq 25 -and $first.Left.Pp[0] -eq 24 -and $initial.Right.Pp[0] -eq 35 -and
    $first.Right.Pp[0] -eq 34 -and $initial.Left.Hp -eq 251 -and $initial.Right.Hp -eq 229) '满血开局快照独立，双方各自实际出手后扣 1 PP'
$second=$s.Step(1,1)
Check ($second.Actions[0].MoveId -eq 20004 -and $second.Actions[1].MoveId -eq 20001 -and
    $second.Left.Pp[1] -eq 39 -and $second.Left.Pp[0] -eq 24 -and $first.Left.Pp[1] -eq 40 -and
    $second.Left.Hp -eq $first.Left.Hp) '下一回合可改出属性技能，记录、旧 PP 与体力保持可复盘'
$a=Kit 10 @(10008,0,0,0,0);$b=Kit 7 @(10006,0,0,0,0);$b.Level=1
$s=[BattleSession]::new($db,$a,$b,2,$false,[BattleMode]::PvP)
$ko=$s.Step(0,0)
Check ($s.Finished -and $ko.Outcome -eq '我方获胜' -and $ko.LeftFirst -and $ko.Actions.Count -eq 1 -and
    $ko.Right.Hp -eq 0 -and $ko.Right.Pp[0] -eq $db.Moves[10006].Pp) '先制一击击倒，对手没有行动和 PP 扣费'
$caught=$false;try {$null=$s.Play(0,[BattlePolicy]::Rotation,0)}catch{$caught=$true}
Check ($caught -and $s.History.Count -eq 2) '结束后无法继续扣 PP 或追加回合'
$a=Kit 1 @(10001,0,0,0,0)
$missSeed=0..200 | Where-Object { [Random]::new($_).NextDouble()*100 -ge $db.Moves[10001].Hit } | Select-Object -First 1
$s=[BattleSession]::new($db,$a,$a,$missSeed,$true,[BattleMode]::PvP)
$miss=$s.Step(0,0)
Check ($miss.LeftFirst -and $miss.Actions[0].Missed -and $miss.Right.Hp -eq $miss.Right.MaxHp -and
    $miss.Left.Pp[0] -eq $db.Moves[10001].Pp-1) '同速我方先手时撞击未命中，PP 照扣，对手体力不变'
$a=Kit 5000 @(20607,0,0,0,0);$b=Kit 1 @(20001,0,0,0,0)
$s=[BattleSession]::new($db,$a,$b,2,$false,[BattleMode]::PvP)
$null=$s.Play(0,[BattlePolicy]::Selected,0)
$caught=$false;try{$null=$s.Play(0,[BattlePolicy]::Selected,0)}catch{$caught=$true}
$passed=$s.Play(-1,[BattlePolicy]::Selected,0)
Check ($caught -and $passed.Round -eq 2 -and $passed.Left.Pp[0] -eq 0 -and $passed.Right.Pp[0] -eq 38 -and
    $passed.Actions[0].IsLeft -eq $false -and $passed.Actions[1].Slot -eq -1) '一方用光 PP 后只能让对手行动，耗尽技能不会被重复结算'
$stall=Kit 149 @(20117,20188,20200,20201,0)
$s=[BattleSession]::new($db,$stall,$stall,0,$true,[BattleMode]::PvP)
while (-not $s.Finished) { $null=$s.StepAuto([BattlePolicy]::Rotation,0,0) }
Check ($s.Current.Round -eq 100 -and $s.Current.Outcome -eq '达到回合上限' -and $s.History.Count -eq 101 -and
    $s.Current.Left.Hp -eq $s.Current.Left.MaxHp -and $s.Current.Left.Pp[0] -gt 0) '双侧纯属性轮换正确停在第 100 回合，可回看全部 101 张快照'

$scratch=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('seer-play-'+[Guid]::NewGuid().ToString('N')))).FullName
$hostWindow=$null;$window=$null;$owner=$null;$profileField=$null;$cacheField=$null
try {
    $hostWindow=[Windows.Window]::new()
    $hostWindow.ShowInTaskbar=$false;$hostWindow.WindowStartupLocation='Manual';$hostWindow.Left=-12000
    $hostWindow.Width=930;$hostWindow.Height=470
    $asm.GetType('BattleHud').GetMethod('Apply',$static).Invoke($null,@($hostWindow))
    $panel=[BattlePlayPanel]::new($db,$art);$panel.Margin=[Windows.Thickness]::new(12)
    $hostWindow.Content=$panel;$hostWindow.Show();Pump
    $a=Kit 5000 @(20607,31140,25678,25679,31143);$a.Level=25
    $b=Kit 3 @(20001,0,0,0,0)
    $changes=@{Count=0};$panel.add_Changed({$changes.Count++}.GetNewClosure())
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Selected,41,$true,[BattleMode]::PvP)
    $buttons=Cards $panel;$parts=Field $panel 'cards'
    Check ($panel.Frame.Round -eq 0 -and $buttons.Length -eq 5 -and $changes.Count -eq 1 -and
        @($buttons | Where-Object IsEnabled).Count -eq 5) '交互面板以满血开局，四普通槽和独立第五技能均可选'
    $ok=$true
    for ($i=0;$i -lt 5;$i++) {
        $move=$db.Moves[$a.MoveIds[$i]];$type=if ($move.Category -eq 4) {-1} else {$move.Type}
        if (-not (Card-Name $buttons[$i]).Contains($move.Name) -or (Field $parts[$i] 'pp').Text -ne "PP $($move.Pp)/$($move.Pp)" -or
            (Field $parts[$i] 'power').Text -ne "威力 $($move.Power)" -or
            -not [object]::ReferenceEquals((Field $parts[$i] 'element').Source,$art.TypeIcon($type)) -or -not $art.TypeIcon($type)) {$ok=$false}
    }
    Check $ok '五个技能位各自正确显示实际属性图标、完整名字、威力与当前 / 最大 PP'
    Click $buttons[0]
    Check ($panel.Frame.Round -eq 1 -and -not $buttons[0].IsEnabled -and $buttons[4].IsEnabled -and
        (Field $parts[0] 'pp').Text -eq 'PP 0/1' -and (Field $panel 'events').Children.Count -ge 2) '实际点击一发 PP 技能后置灰，另一招和第五技仍可出手，双方行动均有记录'
    $frameOne=$panel.Frame
    Check ((Field $panel 'delta').Text -eq '双方体力未变') '纯属性回合显示双方体力未变，和仍可继续的下一招一起可见'
    Click $buttons[4]
    $afterFifth=$panel.Frame
    Check ($afterFifth.Round -eq 2 -and $afterFifth.Left.Pp[4] -eq 4 -and $frameOne.Left.Pp[4] -eq 5 -and
        @($afterFifth.Actions | Where-Object MoveId -eq 31143).Count -eq 1) '第二回合改用圣灵谱尼第五技，独立技能槽与 PP 5→4'
    Check ((Field $panel 'delta').Text -eq ('对方体力 −'+($frameOne.Right.Hp-$afterFifth.Right.Hp))) '点击第五技后，选招区立即给出该回合的对方体力净变化'
    Click (Field $panel 'previous')
    Check ([object]::ReferenceEquals($panel.Frame,$frameOne) -and (Field $parts[4] 'pp').Text -eq 'PP 5/5' -and
        @($buttons | Where-Object IsEnabled).Count -eq 0) '上一回合恢复当时双方 HP / PP，回看期间所有出招按钮只读'
    Check ([Windows.Controls.Grid]::GetRow((Field $panel 'history')) -eq 0 -and
        [Windows.Controls.Grid]::GetRow((Field $panel 'commands')) -eq 1) '复盘时优先展示回合事件，再展示该回合的技能与 PP'
    Check ((Field $panel 'latest').Content -eq '继续对战' -and (Field $panel 'restart').Visibility -eq 'Collapsed' -and
        (Field $panel 'command').Text -eq '回看第 1 回合' -and (Field $panel 'delta').Text -eq '双方体力未变') '回看旧回合时，醒目的继续对战取代重新开局，并显示旧回合自己的净变化'
    Click (Field $panel 'previous');Click (Field $panel 'next');Click (Field $panel 'latest')
    Check ([object]::ReferenceEquals($panel.Frame,$afterFifth) -and $panel.Session.History.Count -eq 3 -and
        (Field $parts[4] 'pp').Text -eq 'PP 4/5' -and $buttons[4].IsEnabled) '在开局、下一回合、回到最新之间切换不重复行动或扣 PP'
    $unchanged=$panel.Session;$notifications=$changes.Count
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Selected,41,$true,[BattleMode]::PvP)
    Check ([object]::ReferenceEquals($unchanged,$panel.Session) -and $changes.Count -eq $notifications) '同一配装与策略重复刷新、切页时保留对局和快照'
    $panel.RunAuto()
    $auto=[BattleEngine]::Simulate($db,$a,$b,0,0,[BattlePolicy]::Selected,41,$true,[BattleMode]::PvP)
    Check ($panel.Frame.Outcome -eq $auto.Outcome -and $panel.Frame.Round -eq $auto.Rounds -and
        (Log-Hash $auto.Log) -eq (Log-Hash @($panel.Session.History|Select-Object -Skip 1|ForEach-Object Log))) '顶层自动推演从满血重开，与相同种子及策略的引擎逐字相同'
    $ending=$panel.Frame
    Click (Field $panel 'previous')
    Check ((Field $panel 'latest').Content -eq '回到终局' -and (Field $panel 'latest').MinHeight -ge 44) '已结束的比赛在同一主操作位显示回到终局'
    Click (Field $panel 'latest')
    Check ([object]::ReferenceEquals($ending,$panel.Frame) -and @($buttons|Where-Object IsEnabled).Count -eq 0) '回到终局恢复原结算，不重置对局或重新开放选招'
    Click (Field $panel 'restart');Click $buttons[4]
    $hostWindow.Width=390;$hostWindow.Height=700;Pump;$hostWindow.UpdateLayout()
    $ok=([Windows.Controls.Grid]::GetRow($buttons[4]) -eq 0 -and [Windows.Controls.Grid]::GetColumnSpan($buttons[4]) -eq 2)
    for($i=0;$i -lt 4;$i++){
        $pt=$buttons[$i].TranslatePoint([Windows.Point]::new(0,0),$panel)
        if([Windows.Controls.Grid]::GetRow($buttons[$i]) -ne (1+[Math]::Floor($i/2)) -or
            [Windows.Controls.Grid]::GetColumn($buttons[$i]) -ne ($i%2) -or $buttons[$i].ActualWidth -lt 115 -or
            $buttons[$i].ActualHeight -lt 44 -or $pt.X -lt 0 -or $pt.X+$buttons[$i].ActualWidth -gt $panel.ActualWidth+1){$ok=$false}
    }
    Check $ok '390×700 竖屏第五技能独立占满一行，四个普通技能 2×2，触点完整且至少 44 高'
    $ok=$true
    foreach($button in $buttons) {
        $face=[Windows.Media.VisualTreeHelper]::GetChild($button,0)
        if($face -isnot [Windows.Controls.Border] -or $face.Background.Color.A -ne 0 -or
            $face.CornerRadius -ne [Windows.CornerRadius]::new(0) -or $face.BorderThickness -ne [Windows.Thickness]::new(0)){$ok=$false}
    }
    Check $ok '五个技能位在普通与上回合用过的状态均透明，无实色底、圆角或外框'
    $ok=$true
    for($slot=0;$slot -lt $buttons.Length;$slot++){
        $panel.Restart()
        $move=$db.Moves[$a.MoveIds[$slot]]
        Invoke-VisibleMove $hostWindow $buttons[$slot]
        $action=$panel.Frame.Actions | Where-Object IsLeft | Select-Object -First 1
        $markers=@($parts | Where-Object {(Field $_ 'used').Visibility -eq 'Visible'})
        if($panel.Frame.Round -ne 1 -or $action.Slot -ne $slot -or $action.MoveId -ne $move.Id -or
            $panel.Frame.Left.Pp[$slot] -ne ($move.Pp-1) -or $markers.Count -ne 1 -or
            -not [object]::ReferenceEquals($parts[$slot],$markers[0]) -or (Field $parts[$slot] 'name').FontWeight -ne [Windows.FontWeights]::Bold){$ok=$false}
    }
    Check $ok '390 竖屏逐个实测五行左右触点及辅助操作，均出正确技能、扣对应 PP，只有刚用的技能带点并加粗'
    Capture $hostWindow 'battle-play-panel-390.png'
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Selected,42,$true,[BattleMode]::PvP)
    Check ($panel.Frame.Round -eq 0 -and $panel.Frame.Left.Pp[4] -eq 5) '改变随机种子会重置手动进度'
    Click $buttons[4];$a.Effort[5]=252
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Selected,42,$true,[BattleMode]::PvP)
    Check ($panel.Frame.Round -eq 0 -and $panel.Frame.Left.MaxHp -eq $db.Stats($a)[5]) '重新带入六维配装后从新的满体力开局'
    Click $buttons[4];$panel.Configure($a,$b,1,0,[BattlePolicy]::Rotation,42,$false,[BattleMode]::Boss)
    Check ($panel.Frame.Round -eq 0 -and $panel.Frame.Right.MaxHp -eq $db.Stats($b,[BattleMode]::Boss,$false)[5]) '更换对局场景、出招策略与同速先手方后清除旧回合'
    $a.MoveIds=[int[]]@(0,0,0,0,0)
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Rotation,42,$false,[BattleMode]::Boss)
    Check ($null -eq $panel.Frame -and @($buttons | Where-Object IsEnabled).Count -eq 0 -and
        (Field $panel 'issue').Text.Contains('PP')) '未配任何可用技能时清除旧对局，显示具体原因'
    $sparse=Kit 5000 @(0,20607,0,31140,0);$sparse.Level=25
    $panel.Configure($sparse,$b,1,0,[BattlePolicy]::Selected,41,$true,[BattleMode]::PvP)
    $hostWindow.UpdateLayout()
    Check ($buttons[0].Visibility -eq 'Collapsed' -and $buttons[2].Visibility -eq 'Collapsed' -and
        $buttons[4].Visibility -eq 'Collapsed' -and $buttons[1].Visibility -eq 'Visible' -and
        [Windows.Controls.Grid]::GetRow($buttons[1]) -eq 0 -and [Windows.Controls.Grid]::GetColumn($buttons[1]) -eq 0 -and
        [Windows.Controls.Grid]::GetRow($buttons[3]) -eq 0 -and [Windows.Controls.Grid]::GetColumn($buttons[3]) -eq 1) '竖屏缺第五技和两个普通技能时只占一行，原第 2、4 槽按原顺序排满'
    Click $buttons[3]
    $played=$panel.Frame.Actions|Where-Object IsLeft
    Check ($played.Slot -eq 3 -and $played.MoveId -eq 31140 -and $panel.Frame.Left.Pp[1] -eq 1 -and $panel.Frame.Left.Pp[3] -eq 9) '点击压紧后的第二个技能仍然使用真实第 4 槽，只扣该技能 PP'
    $a=Kit 5000 @(20607,0,0,0,0);$b=Kit 1 @(20001,0,0,0,0)
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Selected,41,$true,[BattleMode]::PvP)
    Click $buttons[0];$passButton=Field $panel 'pass'
    Check ($passButton.Visibility -eq 'Visible' -and @($buttons|Where-Object IsEnabled).Count -eq 0) '当所有已配技能均耗尽，界面提供结算对方行动按钮'
    Click $passButton
    Check ($panel.Frame.Round -eq 2 -and $panel.Frame.Left.Pp[0] -eq 0 -and $panel.Frame.Right.Pp[0] -eq 38) '无 PP 时可通过按钮推进对手的下一招'
    $a=Kit 1 @(10003,20001,10001,0,0);$b=Kit 7 @(10006,20004,10007,0,0);$a.SuitId=462;$b.SuitId=447
    $panel.Configure($a,$b,0,0,[BattlePolicy]::Rotation,31,$true,[BattleMode]::PvP)
    Click $buttons[0]
    Check ((Field $panel 'delta').Text -eq '我方体力 −224、护罩 +300　对方体力 −59') '影翼新增 300 护罩、对手受击后回血的同一回合，体力显示实际净减 224 和 59'
    $hostWindow.Close();$hostWindow=$null
    if (-not $PanelOnly) {
        $profileField=$asm.GetType('Handbook').GetField('buildFolder',$static);$oldFolder=$profileField.GetValue($null)
        $cacheField=$asm.GetType('ArtImages').GetField('cache',$static);$oldArt=$cacheField.GetValue($null)
        $profileField.SetValue($null,(Join-Path $scratch 'profiles'));$cacheField.SetValue($null,(Join-Path $scratch 'art'))
        $book=[Activator]::CreateInstance($asm.GetType('Handbook'))
        $owner=Field $book 'window';$owner.ShowInTaskbar=$false;$owner.WindowStartupLocation='Manual';$owner.Left=-12000;$owner.Show()
        Click ($owner.FindName('Battle'))
        $current=$asm.GetType('BattleWindow').GetField('current',$static)
        Wait-For { $null -ne $current.GetValue($null) } '图鉴入口未打开对战窗口'
        $window=$current.GetValue($null)
        $play=Field-ByType $window ([BattlePlayPanel])
        $stage=Field-ByType $window ($asm.GetType('BattleStage'))
        $left=Field $window 'left';$right=Field $window 'right';$pages=Field $window 'pages'
        $a=Kit 1 @(10003,20001,10001,0,0);$b=Kit 7 @(10006,20004,10007,0,0)
        $left.Apply($a);$right.Apply($b);$pages.SelectedIndex=1;Pump
        $attackSides=Field $window 'attackSides';$leftTrial=Field $window 'leftSkill';$rightTrial=Field $window 'rightSkill'
        Click $attackSides[1];Select-TrialMove $window $rightTrial 10006
        Click $attackSides[0];Select-TrialMove $window $leftTrial 10003
        $pages.SelectedIndex=2;Pump
        $beforeStart=Set-PolicyInDialog $window 1 $false '应用'
        Check ($beforeStart -eq '应用' -and (Field $window 'auto').Content -eq '自动推演' -and $play.Frame.Round -eq 0) '尚未出招时设置按钮显示应用，自动推演没有重开提示'
        $keys=Cards $play;Click $keys[0];$turnOne=$play.Frame;Click $keys[1]
        $saved=$play.Frame
        Wait-For { Bars-Match $stage $saved } '实时双方血条没有收敛到该回合体力比例'
        Check ($saved.Round -eq 2 -and (Stage-Matches $stage $saved)) '从图鉴进入手动出招后，共享战场同步显示回合数和双方实际体力'
        Click (Field $play 'previous')
        Wait-For { Bars-Match $stage $turnOne } '回看后血条没有回到旧回合比例'
        Check ([object]::ReferenceEquals($play.Frame,$turnOne) -and (Stage-Matches $stage $turnOne)) '上一回合的双方血条、共享回合数与详情同步回退'
        $window.Width=390;$window.Height=700;Pump
        $nav=Field $window 'navButtons'
        Check ($nav[1].IsVisible -and $nav[2].IsVisible -and $nav[1].ActualHeight -ge 44 -and $nav[2].ActualHeight -ge 44) '390 竖屏可直接从底栏切换试算和回合'
        Click $nav[1];Pump
        Click $attackSides[1];Select-TrialMove $window $rightTrial 20004
        Click $attackSides[0];Select-TrialMove $window $leftTrial 10001
        Click $nav[2];Pump
        Check ($pages.SelectedIndex -eq 2 -and [object]::ReferenceEquals($play.Frame,$turnOne) -and $play.Session.Current.Round -eq 2) '390 竖屏回放中到试算页给双方换招，底栏返回后仍停留在原回合'
        Click (Field $play 'latest')
        Wait-For { Bars-Match $stage $saved } '返回最新时血条没有回到当前体力比例'
        Check $true '实际两条血条的绘制比例在实时、回看、返回最新三个状态均等于该回合 HP / 最大 HP'
        $window.Width=960;$window.Height=780;Pump;Capture $window 'battle-play.png'
        $window.Width=390;$window.Height=700;Pump;Click $keys[0]
        $realReply=$play.Frame.Actions | Where-Object {-not $_.IsLeft} | Select-Object -First 1
        Check ($play.Frame.Round -eq 3 -and $keys[0].ActualHeight -ge 44 -and $realReply.MoveId -eq 10006) '390×700 可出第三回合，第三回合的对手仍使用开局选的抓'
        Wait-For { Bars-Match $stage $play.Frame } '竖屏扣血后的进度条比例不符'
        Capture $window 'battle-play-390.png'
        Check ((Field $window 'auto').Content -eq '从头自动推演') '已有三个手动回合时，点按前按钮明确显示从头自动推演'
        Click (Field $window 'auto')
        $opening=$play.Session.History[1].Actions
        Check ($play.Session.Finished -and $play.Frame.Round -eq $play.Session.Current.Round -and $play.Frame.Outcome.Length -gt 0 -and
            @($opening|Where-Object MoveId -eq 10001).Count -eq 1 -and @($opening|Where-Object MoveId -eq 20004).Count -eq 1) '点击自动推演后从满血使用试算中当前选招，整场终局可以复盘'
        $before=$play.Session
        $cancelLabel=Set-PolicyInDialog $window 1 $false '应用并重新开局'
        Check ($cancelLabel -eq '应用并重新开局' -and [object]::ReferenceEquals($before,$play.Session) -and
            $play.Frame.Outcome.Length -gt 0) '变更策略即提示应用并重新开局，取消后原有对局与策略保留'
        $applyLabel=Set-PolicyInDialog $window 1 $true '应用并重新开局'
        Check ($applyLabel -eq '应用并重新开局' -and $play.Frame.Round -eq 0 -and
            $play.Frame.Right.Hp -eq $play.Frame.Right.MaxHp) '点应用并重新开局，双方从满血和初始 PP 启用循环策略'
        Click $keys[1];Click $keys[1]
        $rightOpening=$play.Session.History[1].Actions|Where-Object {-not $_.IsLeft}
        $rightSecond=$play.Session.History[2].Actions|Where-Object {-not $_.IsLeft}
        Check ($rightOpening.MoveId -eq 10006 -and $rightSecond.MoveId -eq 20004) '手动选择我方招式时，对手依显式应用的新策略轮换出招'
        if ($OriginalBodyDirectory -and $ScreenshotDirectory) {
            $store=Field $book 'originals'
            $source=$store.GetType().GetMethod('Find',$instance).Invoke($store,@('body',[int]5000))
            $bundled=Field $store 'bundled'
            if(-not $bundled.ContainsKey($source.blob)) {
                $bodyPath=Join-Path $OriginalBodyDirectory ($source.sourceId.ToString()+'.png')
                $bodyBytes=[IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $bodyPath))
                $store.GetType().GetMethod('AddBundled',$instance).Invoke($store,@($source.blob,$bodyBytes))
            }
            $five=Kit 5000 @(20607,31140,25678,25679,31143);$five.Level=40
            $left.Apply($five);Click $keys[4]
            $figure=Field (Field $stage 'ally') 'figure';$otherFigure=Field (Field $stage 'enemy') 'figure'
            Wait-For {$figure.Source -and $otherFigure.Source -and (Bars-Match $stage $play.Frame)} '示例立绘或该回合血条未就绪'
            $window.Width=960;$window.Height=780;Pump;Capture $window 'battle-play-five.png'
            $window.Width=390;$window.Height=700;Pump;Capture $window 'battle-play-five-390.png'
            Check ($play.Frame.Left.Pp[4] -eq 4 -and (Stage-Matches $stage $play.Frame)) '宽屏与 390 竖屏的五技能示例包含真实立绘、实际第五技与同步血条'
        }
    }
} finally {
    if($window){$window.Close()};if($owner){$owner.Close()};if($hostWindow){$hostWindow.Close()}
    if($profileField){$profileField.SetValue($null,$oldFolder)};if($cacheField){$cacheField.SetValue($null,$oldArt)}
    $resolved=[IO.Path]::GetFullPath($scratch)
    $temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $temp -and [IO.Path]::GetFileName($resolved) -match '^seer-play-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
