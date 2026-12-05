param([string]$Exe=(Join-Path $PSScriptRoot '..\dist\SeerHandbook.exe'),[string]$ScreenshotDirectory)
# Run with Windows PowerShell -STA. The reference uses two one-hit, non-elemental moves.
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw '请使用 Windows PowerShell -STA'}
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
. (Join-Path $PSScriptRoot 'capture_wpf.ps1')
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$instance=[Reflection.BindingFlags]'Instance,Public,NonPublic'; $static=[Reflection.BindingFlags]'Static,Public,NonPublic'
function Field($obj,$name){return ,$obj.GetType().GetField($name,$instance).GetValue($obj)}
function Check($ok,$text){if(-not $ok){throw $text};Write-Host "PASS $text"}
function Pump([int]$milliseconds){
    $frame=New-Object Windows.Threading.DispatcherFrame
    $timer=New-Object Windows.Threading.DispatcherTimer
    $timer.Interval=[TimeSpan]::FromMilliseconds($milliseconds)
    $timer.add_Tick({$timer.Stop();$frame.Continue=$false}.GetNewClosure());$timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Click($button){$button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))}
function Action-Button($node,$label){
    if($node -is [Windows.Controls.Button] -and $node.Content -eq $label){return $node}
    for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node);$i++){
        $match=Action-Button ([Windows.Media.VisualTreeHelper]::GetChild($node,$i)) $label
        if($match){return $match}
    }
}
function Edit-Conditions($window,$hp,$boost,[string]$percent,[int]$step,[bool]$accept){
    $state=@{Done=$false;Error=$null}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(120)
    $timer.add_Tick({
        $timer.Stop()
        $sheet=$window.OwnedWindows | Where-Object IsVisible | Select-Object -First 1
        try{
            if(-not $sheet -or $sheet.Title -ne '试算条件'){throw '条件入口未打开实际弹层'}
            $hp.Text='0'
            if((Action-Button $sheet '完成').IsEnabled){throw '体力为0仍能提交'}
            $hp.Text=$percent;$boost.SelectedIndex=$step
            if ($ScreenshotDirectory -and $accept -and $percent -eq '80') {
                Save-WpfClientImage $window (Join-Path $ScreenshotDirectory 'battle-conditions-390.png') $sheet
            }
            $action=Action-Button $sheet $(if($accept){'完成'}else{'取消'})
            if(-not $action -or -not $action.IsEnabled){throw '不能提交或取消有效草稿'}
            Click $action;$state.Done=$true
        }catch{$state.Error=$_;if($sheet -and $sheet.IsVisible){$sheet.Close()}}
    }.GetNewClosure())
    $timer.Start()
    try{Click (Field $window 'conditionButton')}finally{$timer.Stop()}
    if($state.Error){throw $state.Error}
    if(-not $state.Done){throw '条件弹层未完成操作'}
}
function Labels($view){
    if($view -is [Windows.Controls.TextBlock]){$view.Text}
    for($i=0;$i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($view);$i++){
        Labels ([Windows.Media.VisualTreeHelper]::GetChild($view,$i))
    }
}
function Damage-Range($pane){return [Windows.LogicalTreeHelper]::FindLogicalNode($pane,'DamageRange').Text}
function Metric($pane,[string]$name){
    $pane=if([object]::ReferenceEquals($pane,$lPane)){$ld}else{$rd}
    $groups=@($pane)+@($pane.Children | Where-Object {$_ -is [Windows.Controls.Expander]} | ForEach-Object {$_.Content})
    foreach($group in $groups){
        foreach($row in $group.Children){
            if($row -is [Windows.Controls.Grid] -and $row.Children[0].Text -eq $name){return $row.Children[1].Text}
        }
    }
    throw "试算结果缺少 $name"
}
function Check-Red($pane,$source,$target,$move,[int]$attackBonus,[int]$usualReduction,[int]$critReduction){
    $sourceStats=$db.Stats($source);$targetStats=$db.Stats($target)
    $levelCoefficient=([double]0.4*$source.Level+2)/50.0
    $base=$levelCoefficient*$move.Power*$sourceStats[0]/$targetStats[1]+2
    $ordinaryAttack=[Math]::Floor([Math]::Floor($base)*(100+$attackBonus)/100.0)
    $criticalAttack=[Math]::Floor([Math]::Floor($base*2)*(100+$attackBonus)/100.0)
    $ordinaryMax=[Math]::Ceiling($ordinaryAttack*((100-$usualReduction)/100.0))
    $criticalMax=[Math]::Ceiling($criticalAttack*((100-$critReduction)/100.0))
    $ordinary=@();$critical=@()
    foreach($roll in 217..255){
        $ordinary+=[Math]::Floor($ordinaryMax*$roll/255)
        $critical+=[Math]::Floor($criticalMax*$roll/255)
    }
    $usualText=if($ordinary[0] -eq $ordinary[-1]){"$($ordinary[0])"}else{"$($ordinary[0]) – $($ordinary[-1])"}
    $critText="$($critical[0]) – $($critical[-1])"
    $hit=if($move.MustHit){1}else{$move.Hit/100}
    $crit=$move.Crit/16
    $mean=$hit*(($ordinary|Measure-Object -Average).Average*(1-$crit)+($critical|Measure-Object -Average).Average*$crit)
    Check ((Damage-Range $pane) -eq $usualText -and (Metric $pane '致命红伤') -eq $critText -and
        [Math]::Abs([double](Metric $pane '平均红伤')-$mean) -le 0.051) "#$($source.PetId) 真实界面与独立 39 档例算一致，增伤 $attackBonus%，普通 / 致命减伤 $usualReduction / $critReduction%"
}
function Capture($window,[string]$fileName='battle-damage-modifiers.png'){
    if(-not $ScreenshotDirectory){return}
    Pump 220
    $null=[IO.Directory]::CreateDirectory($ScreenshotDirectory)
    Save-WpfClientImage $window (Join-Path $ScreenshotDirectory $fileName)
}
$scratch=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('seer-forecast-'+[Guid]::NewGuid().ToString('N')))).FullName
$folder=$asm.GetType('Handbook').GetField('buildFolder',$static);$saved=$folder.GetValue($null)
$cache=$asm.GetType('ArtImages').GetField('cache',$static);$oldCache=$cache.GetValue($null)
$owner=$null;$battle=$null
try{
    $folder.SetValue($null,(Join-Path $scratch 'profiles'));$cache.SetValue($null,(Join-Path $scratch 'art'))
    $book=[Activator]::CreateInstance($asm.GetType('Handbook'));$owner=Field $book 'window'
    $owner.ShowInTaskbar=$false;$owner.WindowStartupLocation='Manual';$owner.Left=-12000;$owner.Show()
    Click ($owner.FindName('Battle'))
    $current=$asm.GetType('BattleWindow').GetField('current',$static);$clock=[Diagnostics.Stopwatch]::StartNew()
    while(-not $current.GetValue($null)){if($clock.Elapsed.TotalSeconds -gt 45){throw '对战窗口未打开'};Pump 60}
    $battle=$current.GetValue($null);$db=Field $book 'battles'
    $left=Field $battle 'left';$right=Field $battle 'right';$pages=Field $battle 'pages'
    $leftForecast=Field $battle 'leftForecast';$rightForecast=Field $battle 'rightForecast'
    $la=Field $leftForecast 'boost';$ra=Field $rightForecast 'boost'
    $lh=Field $leftForecast 'vitality';$rh=Field $rightForecast 'vitality'
    $lPane=Field $battle 'leftResult';$rPane=Field $battle 'rightResult';$ld=Field $battle 'leftDetails';$rd=Field $battle 'rightDetails'
    $a=$db.Default(1);$b=$db.Default(7)
    $a.MoveIds=[int[]]@(10001,0,0,0,0);$b.MoveIds=[int[]]@(10006,0,0,0,0)
    $a.SuitId=$b.SuitId=462;$left.Apply($a);$right.Apply($b);$pages.SelectedIndex=1;Pump 75
    $aMove=$db.Moves[10001];$bMove=$db.Moves[10006]
    Check (($la.Items -join ',') -eq '按实际状态,40%,50%,60%,70%,80%' -and ($ra.Items -join ',') -eq ($la.Items -join ',')) '双侧影翼裁决各有自动与五个真实护罩增伤档位'
    Check-Red $lPane $a $b $aMove 40 0 0
    $source=[BattleFighter]::new($db,$a,[BattleMode]::PvP);$target=[BattleFighter]::new($db,$b,[BattleMode]::PvP)
    [BattleEngine]::PreparePreview($source,$target,$aMove,$bMove,$false)
    Check ($source.Stats[0] -eq 234 -and $target.Stats[1] -eq 124 -and
        [BattleEngine]::Damage($db,$source,$target,$aMove,223,$false,1) -eq 69) '撞击基础 57.4806、增伤 40% 得到 79，最后乘 223/255 为 69'
    for($i=1;$i -le 5;$i++){$la.SelectedIndex=$i;Check-Red $lPane $a $b $aMove (30+10*$i) 0 0}
    $ra.SelectedIndex=4;Check-Red $rPane $b $a $bMove 70 0 0
    Check-Red $lPane $a $b $aMove 80 0 0
    $run=$battle.GetType().GetMethod('Run',$instance)
    $la.SelectedIndex=$ra.SelectedIndex=0;$null=$run.Invoke($battle,@())
    $play=Field $battle 'play'
    $baseline=($play.Session.History | ForEach-Object {$_.Log}) -join "`n"
    Check ($baseline -match '首回合存活，获得[1-9][0-9]*点护罩，本次在场攻击增伤(50|60|70|80)%') '回合回放中影翼裁决按实际首回合损血生成护罩并提高后续增伤'
    $pages.SelectedIndex=1;$la.SelectedIndex=5;$ra.SelectedIndex=4;$lh.Text='25';$rh.Text='35'
    $null=$run.Invoke($battle,@())
    $trial=($play.Session.History | ForEach-Object {$_.Log}) -join "`n"
    Check ($baseline.Length -gt 0 -and $baseline -eq $trial) '相同种子的完整对局始终按开局满体力和实际护罩结算，手动试算档位不会写入对局'
    $pages.SelectedIndex=1;$lh.Text=$rh.Text='100'
    $b.SuitId=447;$right.Apply($b);$rh.Text='35';$battle.UpdateLayout()
    Check-Red $lPane $a $b $aMove 80 20 20
    Check-Red $rPane $b $a $bMove 10 0 0
    Check (((Labels $ld) -join ' ')-match '晨曦之星战甲\s+减伤 20%' -and
        ((Labels $ld) -join ' ')-match '影翼裁决\s+增伤 80%') '攻击方增伤与防守方减伤分别显示当前套装和实际百分比'
    $stage=Field $battle 'stage';$portraits=Field (Field $battle 'matchup') 'portraits'
    $figures=@((Field (Field $stage 'ally') 'figure'),(Field (Field $stage 'enemy') 'figure'))
    $clock.Restart()
    while(((-not $figures[0].Source) -or (-not $figures[1].Source)) -and $clock.Elapsed.TotalSeconds -lt 8){Pump 50}
    Check ($figures[0].Source -and $figures[1].Source -and
        [object]::ReferenceEquals($portraits[0].Source,$figures[0].Source) -and
        [object]::ReferenceEquals($portraits[1].Source,$figures[1].Source)) '双方试算立绘直接复用对阵原图'
    $originalBody=$figures[0].Source
    try {
        $figures[0].Source=$null;Pump 40
        Check ($portraits[0].Tag -and [object]::ReferenceEquals($portraits[0].Source,$portraits[0].Tag)) '原画未就绪时试算仍显示对应游戏头像'
    } finally {$figures[0].Source=$originalBody;Pump 40}
    Capture $battle
    $wide=$battle.Width;$height=$battle.Height;$battle.Width=390;$battle.Height=700;Pump 150
    $value=[Windows.LogicalTreeHelper]::FindLogicalNode($lPane,'DamageRange')
    $head=$value.TranslatePoint([Windows.Point]::new(0,0),$battle.Content).Y
    Check ($lPane.Visibility -eq 'Visible' -and $rPane.Visibility -eq 'Collapsed' -and $head -lt 225 -and
        (Field $battle 'conditionSummary').Text.Contains('80%')) '390×700 首屏上部直接出现红伤大数；条件入口显示当前80%档'
    $sideButtons=Field $battle 'attackSides';Click $sideButtons[1];Pump 50
    Check ($rPane.Visibility -eq 'Visible' -and $lPane.Visibility -eq 'Collapsed' -and $rh.Text -eq '35') '点对方头像反转出招，保留该侧独立体力与伤害结果'
    Click $sideButtons[0];Pump 50
    $more=$ld.Children | Where-Object {$_ -is [Windows.Controls.Expander]}
    Check ((-not $more.IsExpanded) -and (((Labels $lPane) -join ' ') -match '19\s*[–−-]\s*32')) '优先显示目标从101体力承受69至82点普通伤害后的剩余范围'
    $more.IsExpanded=$true;$la.SelectedIndex=4;$la.SelectedIndex=5;Pump 60
    Check (($ld.Children | Where-Object {$_ -is [Windows.Controls.Expander]}).IsExpanded -and (Metric $lPane '平均红伤')) '展开伤害明细后更换档位仍显示当前均值'
    ($ld.Children | Where-Object {$_ -is [Windows.Controls.Expander]}).IsExpanded=$false
    Edit-Conditions $battle $lh $la '80' 4 $false
    Check ($lh.Text -eq '100' -and $la.SelectedIndex -eq 5) '竖屏条件弹层拒绝无效体力，取消后原体力和套装档位完整恢复'
    Edit-Conditions $battle $lh $la '80' 4 $true
    Check ($lh.Text -eq '80' -and (Field $battle 'conditionSummary').Text.Contains('70%')) '确认试算条件更新首页摘要'
    Edit-Conditions $battle $lh $la '100' 5 $true
    Capture $battle 'battle-damage-390.png'
    $battle.Width=$wide;$battle.Height=$height;Pump 60
    $rh.Text='100';Check-Red $lPane $a $b $aMove 80 10 10;Check-Red $rPane $b $a $bMove 20 0 0
    $b.SuitId=474;$right.Apply($b);Check-Red $lPane $a $b $aMove 80 10 20
    $b.SuitId=0;$right.Apply($b);$a.SuitId=365;$left.Apply($a)
    Check-Red $lPane $a $b $aMove 30 0 0
    $a.Effort[4]=255;$a.MarkIds=[int[]]@(42431,42431,42431);$left.Apply($a)
    Check-Red $lPane $a $b $aMove 60 0 0
    Check ((Field $leftForecast 'state').Text.StartsWith('先出手') -and (Field $rightForecast 'state').Text.StartsWith('后出手')) '改变实际速度会切换银翼骑士先手增伤及双方出手标签'
    $a.SuitId=462;$left.Apply($a);(Field $battle 'mode').SelectedIndex=1
    Check ((Field $leftForecast 'boostField').Visibility -eq 'Collapsed') '非玩家对战不显示仅限 PvP 的影翼裁决增伤档位'
    (Field $battle 'mode').SelectedIndex=0
    $attacker=$db.Default(149);$defender=$db.Default(3)
    $attacker.Effort[0]=252;$defender.Effort[1]=96;$attacker.MoveIds=[int[]]@(10464,0,0,0,0)
    $left.Apply($attacker);$right.Apply($defender)
    Check ($db.Stats($attacker)[0] -eq 325 -and $db.Stats($defender)[1] -eq 270 -and (Damage-Range $lPane) -eq '78 – 92') '攻击 325 的贝特卡恩用撕裂打防御 270 的布布花，普通红伤 78 至 92'
    Check-Red $lPane $attacker $defender $db.Moves[10464] 0 0 0
    $suitSteps=@{382=@(0,10,20,30);400=@(0,15,30);402=@(15,20,25,30);404=@(0,30);
        429=@(0,40);435=@(0,4,8,12,16,20,24,28,32,36,40);462=@(40,50,60,70,80)}
    foreach($id in $suitSteps.Keys){
        $attacker.SuitId=$id;$left.Apply($attacker)
        $expected=@('按实际状态')+@($suitSteps[$id]|ForEach-Object {"$_%"})
        if(($la.Items -join ',') -ne ($expected -join ',')){throw "套装 #$id 的试算档位与游戏规则不符"}
        $la.SelectedIndex=$la.Items.Count-1;$battle.UpdateLayout()
        if(-not ((Labels $ld) -join ' ').Contains('增伤 '+$expected[-1])) {throw "套装 #$id 未使用选中的增伤档位"}
    }
    Check $true '七种可选套装均显示各自的合法档位，包含毒液战甲的 0% 和 30%'
}finally{
    if($battle){$battle.Close()};if($owner){$owner.Close()};$folder.SetValue($null,$saved);$cache.SetValue($null,$oldCache)
    $resolved=[IO.Path]::GetFullPath($scratch);$temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $temp -and [IO.Path]::GetFileName($resolved) -match '^seer-forecast-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
