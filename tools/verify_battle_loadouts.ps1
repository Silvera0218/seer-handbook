param([string]$Exe=(Join-Path $PSScriptRoot '..\dist\SeerHandbook.exe'),[string]$ScreenshotDirectory,
    [switch]$ColdOffline,[string]$RestartProfile)
# Windows PowerShell -STA. Exercises the same WPF controls a player opens from the handbook.
$ErrorActionPreference='Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw '请使用 Windows PowerShell -STA' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Net.Http
. (Join-Path $PSScriptRoot 'capture_wpf.ps1')
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$flags=[Reflection.BindingFlags]'Instance,Public,NonPublic'
$static=[Reflection.BindingFlags]'Static,Public,NonPublic'
function Field($obj,[string]$name) { return ,$obj.GetType().GetField($name,$flags).GetValue($obj) }
function Prop($obj,[string]$name) { return ,$obj.GetType().GetProperty($name,$flags).GetValue($obj,$null) }
function Check($result,[string]$message) { if (-not $result) { throw $message }; Write-Host "PASS $message" }
function Pump([int]$ms) {
    $frame=[Windows.Threading.DispatcherFrame]::new()
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({ $timer.Stop(); $frame.Continue=$false }.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Wait-Until([scriptblock]$test,[string]$message) {
    $watch=[Diagnostics.Stopwatch]::StartNew()
    while (-not (& $test)) {
        if ($watch.Elapsed.TotalSeconds -gt 35) { throw $message }
        Pump 40
    }
}
function Click($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function PixelHash($bitmap) {
    $converted=[Windows.Media.Imaging.FormatConvertedBitmap]::new($bitmap,[Windows.Media.PixelFormats]::Bgra32,$null,0)
    $stride=$converted.PixelWidth*4
    $bytes=[byte[]]::new($stride*$converted.PixelHeight)
    $converted.CopyPixels($bytes,$stride,0)
    $hash=[Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($hash.ComputeHash($bytes)) } finally { $hash.Dispose() }
}
function Save-View($visual,[string]$name) {
    if (-not $ScreenshotDirectory) {return}
    $null=[IO.Directory]::CreateDirectory($ScreenshotDirectory)
    Save-WpfClientImage $visual (Join-Path $ScreenshotDirectory ($name+'.png'))
}
function Check-Icon($icon,$kind,[int]$id) {
    $expected=[Windows.Controls.Image]::new()
    $task=$art.Show($kind,$id,$expected,$null,[Threading.CancellationToken]::None,$true)
    Wait-Until { $task.IsCompleted -and $icon.Source -and $expected.Source } "缺少 $kind/$id 贴图"
    Check ((Field $icon 'itemId') -eq $id -and (PixelHash $icon.Source) -eq (PixelHash $expected.Source)) "贴图像素匹配 $kind/$id"
}
function Get-Button($node,[string]$caption) {
    if ($node -is [Windows.Controls.Button] -and $node.Content -is [string] -and $node.Content -eq $caption) { return $node }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $i++) {
        $hit=Get-Button ([Windows.Media.VisualTreeHelper]::GetChild($node,$i)) $caption
        if ($hit) { return $hit }
    }
}
function Visible-Labels($element) {
    if ($element.Visibility -ne 'Visible') {return}
    if ($element -is [Windows.Controls.TextBlock]) { $element.Text }
    elseif ($element -is [Windows.Controls.AccessText]) { $element.Text }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($element); $i++) {
        Visible-Labels ([Windows.Media.VisualTreeHelper]::GetChild($element,$i))
    }
}
function Find-Visual($element,[type]$type) {
    if ($type.IsInstanceOfType($element)) {return $element}
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($element); $i++) {
        $hit=Find-Visual ([Windows.Media.VisualTreeHelper]::GetChild($element,$i)) $type
        if ($hit) {return $hit}
    }
}
function Check-TypePicker($button,[int]$id,[int]$element,[bool]$select=$false) {
    $owner=[Windows.Window]::GetWindow($button)
    $state=@{Error=$null;Done=$false}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(100)
    $timer.add_Tick({
        $timer.Stop()
        $picker=$owner.OwnedWindows | Select-Object -First 1
        try {
            $search=Find-Visual $picker ([Windows.Controls.TextBox])
            $list=Find-Visual $picker ([Windows.Controls.ListBox])
            $search.Text=$id.ToString()
            Wait-Until { $list.SelectedItem.Id -eq $id -and $list.ItemContainerGenerator.ContainerFromIndex(0) } '属性候选未显示'
            $tile=$list.ItemContainerGenerator.ContainerFromIndex(0)
            $image=Find-Visual $tile ([Windows.Controls.Image])
            Check ($image.Source -and (PixelHash $image.Source) -eq (PixelHash $art.TypeIcon($element))) "候选 #$id 使用属性 #$element 的真实图标"
            if ($select) {Click (Get-Button $picker '确定')}
        } catch { $state.Error=$_ } finally { if ($picker -and $picker.IsVisible) { $picker.Close() }; $state.Done=$true }
    }.GetNewClosure())
    $timer.Start()
    Click $button
    Wait-Until { $state.Done } '没有打开精灵或技能选择窗口'
    if ($state.Error) {throw $state.Error}
}
function Select-BookPet([int]$id) {
    ($window.FindName('Navigation')).SelectedIndex=0
    ($window.FindName('Search')).Text=$id.ToString()
    Wait-Until { (Prop $book 'Current').Id -eq $id.ToString() -and (Field $book 'ownerId') -eq $id } "精灵图鉴未选中 #$id"
    ($window.FindName('PageTabs')).SelectedIndex=3
    Wait-Until { $loaded=Field $book 'editor'; $loaded -and $loaded.Export().PetId -eq $id } "配装页未载入 #$id"
    return ,(Field $book 'editor')
}
function Set-Effort($ed,[int[]]$values) {
    $boxes=Field $ed 'ev'
    for($i=0;$i -lt 6;$i++) { $boxes[$i].Text=$values[$i].ToString() }
}
function Equip-Mark($ed,[int]$slot,[int]$id) {
    $owner=[Windows.Window]::GetWindow($ed)
    $state=@{Error=$null;Done=$false}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(65)
    $timer.add_Tick({
        $timer.Stop()
        $picker=$owner.OwnedWindows | Where-Object {$_.GetType().Name -eq 'BattleInventoryPicker'} | Select-Object -First 1
        try {
            Click (Field $picker 'cornerButtons')[0]
            (Field $picker 'search').Text=$id.ToString()
            $grid=Field $picker 'grid'
            Wait-Until { $grid.Items.Count -gt 0 -and $grid.ItemContainerGenerator.ContainerFromIndex(0) } "找不到刻印 #$id"
            Click $grid.ItemContainerGenerator.ContainerFromIndex(0).Content.Children[0]
            if ((Field $picker 'candidate').Id -ne $id) {throw "选中错误的刻印，目标 #$id"}
            Click (Field $picker 'accept')
        } catch { $state.Error=$_ } finally { if ($picker -and $picker.IsVisible) {$picker.Close()}; $state.Done=$true }
    }.GetNewClosure())
    $timer.Start()
    (Field $ed 'tabs').SelectedIndex=2
    Click (Field (Field $ed 'markSlots')[$slot] 'Button')
    Wait-Until {$state.Done} '刻印选择窗口没有响应'
    if($state.Error){throw $state.Error}
}
function Training-Key($build) {
    return [string]::Join('|',@($build.PetId,($build.Effort -join ','),($build.MarkIds -join ',')))
}
function Choose-Title($ed,[int]$id,[bool]$inspect=$false) {
    $owner=[Windows.Window]::GetWindow($ed)
    $state=@{Error=$null;Done=$false}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(75)
    $timer.add_Tick({
        $timer.Stop()
        $picker=$owner.OwnedWindows | Where-Object {$_.GetType().Name -eq 'BattleTitlePicker'} | Select-Object -First 1
        try {
            if ($id -eq 0) {
                $remove=Field $picker 'remove'
                Check ($remove.IsEnabled) '已装备的能力称号可卸下'
                Click $remove
            } else {
                $search=Field $picker 'search'; $list=Field $picker 'list'
                $cats=Field $picker 'categories'
                if ($inspect) {
                    Click $cats[0]; $all=$list.Items.Count
                    Click $cats[1]; $memorial=$list.Items.Count
                    $search.Text='494'
                    Check ($list.Items.Count -eq 0) '纪念称号中搜索不到属性称号星光之旅'
                    $search.Clear(); Click $cats[2]; $ability=$list.Items.Count
                    Check ($all -eq $db.Titles.Count -and $memorial + $ability -eq $all -and $ability -gt 0 -and $memorial -gt $ability) '全部、纪念、属性三个称号分类覆盖完整数据'
                }
                $search.Text=$id.ToString()
                $selected=$list.Items | Where-Object {$_.Id -eq $id} | Select-Object -First 1
                if(-not $selected) {throw "未检索到称号 #$id"}
                $list.SelectedItem=$selected
                if($inspect) {
                    $achievement=(Field $picker 'achievement').Text -replace '\s',''
                    $effect=(Field $picker 'effect').Text -replace '\s',''
                    Check ($selected.Name -eq '星光之旅' -and $achievement.Contains('15年前的星光，我又看到了')) '星光之旅详情使用游戏成就原文'
                    $missing=@('攻击+30','防御+30','特攻+30','特防+30','速度+25','体力+40') | Where-Object {-not $effect.Contains($_)}
                    Check (@($missing).Length -eq 0) '选中星光之旅后可读到完整六维加成'
                    Check-Icon (Field $picker 'icon') 'title' 494
                    Save-View $picker 'title-star-journey'
                }
                if($id -eq 152) {Check-Icon (Field $picker 'icon') 'achieve' 511}
                Click (Field $picker 'accept')
            }
        } catch { $state.Error=$_ } finally { if ($picker -and $picker.IsVisible) {$picker.Close()}; $state.Done=$true }
    }.GetNewClosure())
    $timer.Start()
    (Field $ed 'tabs').SelectedIndex=3
    Click (Field $ed 'titleButton')
    Wait-Until {$state.Done} '称号选择窗口没有响应'
    if($state.Error){throw $state.Error}
}
function Set-MarkFilter($picker,[int]$owner,[int]$sort,[string]$action) {
    $state=@{Error=$null;Done=$false}
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(90)
    $timer.add_Tick({
        $timer.Stop()
        $dialog=$picker.OwnedWindows | Select-Object -First 1
        try {
            Click (Field $dialog 'owners')[$owner]
            Click (Field $dialog 'sorts')[$sort]
            if ($action -eq '默认') {
                # The sort row and the footer both read “默认”. Reset the actual footer button.
                $footer=$dialog.Content.Children[$dialog.Content.Children.Count-1]
                Click $footer.Children[0]
            }
            if ($action -eq '确定') { Save-View $dialog 'mark-filter' }
            Click (Get-Button $dialog $(if($action -eq '取消'){'取消'}else{'确定'}))
        } catch { $state.Error=$_; if ($dialog) {$dialog.Close()} } finally { $state.Done=$true }
    }.GetNewClosure())
    $timer.Start()
    Click (Field $picker 'filterButton')
    Wait-Until { $state.Done } '刻印筛选弹层没有响应'
    if ($state.Error) {throw $state.Error}
}
function In-Bag($button,$kind,[int]$id,[string]$name,[bool]$remove=$false) {
    $state=@{Done=$false;Error=$null}
    $owner=[Windows.Window]::GetWindow($button)
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(140)
    $timer.add_Tick({
        $timer.Stop()
        $picker=$owner.OwnedWindows | Select-Object -First 1
        try {
            Check ($picker.GetType().Name -eq 'BattleInventoryPicker') "$kind 打开图文装备背包"
            if ($remove) {
                $unwear=Get-Button $picker '卸下'
                Check ($unwear -and $unwear.IsEnabled) '已装备的孔位可卸下'
                Click $unwear
            } else {
                $grid=Field $picker 'grid'
                $search=Field $picker 'search'
                if($kind -eq 'suit' -or $kind -eq 'cloth') {
                    $types=Field $picker 'gearFilters'
                    Click $types[0]; $allCount=(Field $picker 'matches').Count
                    Click $types[1]; $abilities=Field $picker 'matches'
                    Click $types[2]; $cosmetics=Field $picker 'matches'
                    $plainId=if($kind -eq 'suit'){1}else{100004}
                    Check ($abilities.Id -contains $id -and $cosmetics.Id -contains $plainId -and
                        $abilities.Count+$cosmetics.Count -eq $allCount -and $abilities.Id -notcontains $plainId) "$kind 装备可切全部、能力和外观分类"
                    $search.Text=$id.ToString()
                    Check ((Field $picker 'matches').Count -eq 0) "$kind 搜索与外观分类可叠加"
                    Click $types[1]
                }
                if ($kind -eq 'mark') {
                    $realized=@(for ($n=0;$n -lt $grid.Items.Count;$n++) {
                        if ($grid.ItemContainerGenerator.ContainerFromIndex($n)) {1}
                    }).Length
                    Check ($grid.Items.Count -gt 100 -and $realized -gt 0 -and $realized -lt 24) '数千枚刻印按可见网格行创建控件'
                    $categories=Field $picker 'cornerButtons'
                    Click $categories[1]
                    $five=Field $picker 'matches'
                    Check ($five.Count -gt 100 -and @($five|Where-Object {$_.Mark.Horns -ne 5}).Count -eq 0 -and
                        $db.Marks[10033].Quality -eq 5 -and $db.Marks[10033].Horns -eq 1 -and $db.Marks[10134].Horns -eq 6) '五角按游戏角数筛选，与原表 Quality 分开'
                    $visibleIds=@($five|ForEach-Object {$_.Id})
                    Check (($visibleIds -join ',') -eq (($visibleIds|Sort-Object -Descending) -join ',')) '没有账号绑定和获得时间时，默认按游戏编号降序'
                    $more=Field $picker 'moreCorners'
                    foreach ($horns in @(1,6)) {
                        Click $more
                        $menu=$more.ContextMenu
                        $item=$menu.Items|Where-Object {$_.Tag -eq $horns}|Select-Object -First 1
                        Check ($menu.IsOpen -and $null -ne $item) "更多分类可打开 $horns 角入口"
                        $item.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
                        $menu.IsOpen=$false
                        $filtered=Field $picker 'matches'
                        Check ($item.IsChecked -and $filtered.Count -gt 0 -and @($filtered|Where-Object {$_.Mark.Horns -ne $horns}).Count -eq 0) "背包只显示 $horns 角可装备刻印"
                    }
                    Click $categories[4]
                    Set-MarkFilter $picker 1 5 '取消'
                    $filter=(Field $picker 'markPanel')
                    $stateInfo=Prop $picker 'FilterState'
                    Check ($stateInfo.Owner -eq 0 -and $stateInfo.Sort -eq 0) '取消保留上次确认的筛选'
                    Set-MarkFilter $picker 2 4 '确定'
                    $two=Field $picker 'matches'
                    $scores=@($two|ForEach-Object {$_.Mark.Stats[4]})
                    Check ($two.Count -gt 0 -and @($two|Where-Object {$_.Mark.Horns -ne 2 -or $_.Mark.Owners.Length -ne 0}).Count -eq 0 -and
                        ($scores -join ',') -eq (($scores|Sort-Object -Descending) -join ',')) '二角、非专属与速度排序可叠加'
                    Set-MarkFilter $picker 1 3 '默认'
                    $stateInfo=Prop $picker 'FilterState'
                    Check ($stateInfo.Owner -eq 0 -and $stateInfo.Sort -eq 0 -and $stateInfo.Corners -eq 2) '默认重置专属条件与排序，并保留当前角数分类'
                    $sockets=Field $filter 'slots'
                    Click $sockets[2]
                    Click $sockets[1]
                    Check ((Prop $filter 'Slot') -eq 1) '打开背包时三个孔位持续可见，可切换试装目标'
                    $search.Text='10001'
                    Pump 40
                    $search.Text='no-such-equipment'
                    Pump 40
                    Check ($grid.Items.Count -eq 0 -and -not (Field $picker 'accept').IsEnabled) '搜索无匹配时清空先前候选'
                }
                $search.Text=$id.ToString()
                Wait-Until { $grid.Items.Count -gt 0 -and $grid.ItemContainerGenerator.ContainerFromIndex(0) } '搜索结果未出现'
                $tile=$grid.ItemContainerGenerator.ContainerFromIndex(0).Content.Children[0]
                Check ($tile.Content.Children[1].Text -eq $name) "候选卡显示正确名称「$name」"
                Check-Icon $tile.Content.Children[0] $kind $id
                Click $tile
                Check ((Field $picker 'candidate').Id -eq $id -and (Field $picker 'detail').Text.Contains($name)) '选中态与详情指向同一装备'
                if($kind -eq 'mark') {
                    $panel=Field $picker 'markPanel'
                    $draft=Field $panel 'build'
                    Check ((Field $picker 'detail').Text.Contains('二角') -and (Field $picker 'detail').Text.Contains('2 条属性词条')) '所选刻印同时列出角数和真实属性词条数'
                    $totals=$db.Stats($draft)
                    $display=@((Field $panel 'panelStats')|ForEach-Object {$_.Text})
                    Check (($display -join ',') -eq ($totals -join ',') -and (Field $panel 'markStats')[4].Text.Contains('+33') -and
                        (Field $panel 'markStats')[5].Text.Contains('+116')) '换入流年·尘砂实时计算六维总面板，列出速度 +33、体力 +116'
                    Check ([Windows.Controls.Grid]::GetColumn($grid.Parent) -eq 0 -and [Windows.Controls.Grid]::GetColumn($panel.Parent) -eq 2) '宽窗左侧是刻印背包，右侧保留三孔和试装六维'
                    $wideBag=$picker.Width
                    $picker.Width=390
                    Pump 100
                    Check ([Windows.Controls.Grid]::GetColumnSpan($panel.Parent) -eq 3 -and $grid.ActualHeight -ge 124 -and $grid.ActualWidth -gt 280 -and
                        (Field $picker 'moreCorners').ActualWidth -gt 34) '390 宽度保留三孔、候选行和更多角数入口'
                    Save-View $picker 'bag-marks-390'
                    $picker.Width=$wideBag
                    Pump 80
                }
                if($kind -eq 'mark' -and $ScreenshotDirectory) {
                    $search.Text=''
                    Wait-Until {
                        $loaded=0
                        for ($row=0; $row -lt $grid.Items.Count; $row++) {
                            $container=$grid.ItemContainerGenerator.ContainerFromIndex($row)
                            if ($container) {
                                foreach ($cell in $container.Content.Children) {
                                    if ($cell.Content.Children[0].Source) { $loaded++ }
                                }
                            }
                            if ($loaded -ge 10) {return $true}
                        }
                        return $false
                    } '背包可见图标未完成加载'
                    Save-View $picker 'bag-marks'
                }
                Click (Field $picker 'accept')
            }
        } catch { $state.Error=$_; if ($picker) { $picker.Close() } }
        finally { $state.Done=$true }
    }.GetNewClosure())
    $timer.Start()
    Click $button
    Wait-Until { $state.Done } '没有打开装备背包'
    if ($state.Error) { throw $state.Error }
}

$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch=Join-Path $tempRoot ('seer-loadout-qa-'+[Guid]::NewGuid().ToString('N'))
$folder=$assembly.GetType('Handbook').GetField('buildFolder',$static)
$saved=$folder.GetValue($null)
$window=$null
$battle=$null
$client=$null
try {
    $folder.SetValue($null,$(if($RestartProfile){$RestartProfile}else{$scratch}))
    if ($ColdOffline) {
        Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public sealed class BattleEquipmentOffline : HttpMessageHandler {
    public int Requests;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
        Interlocked.Increment(ref Requests);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}
'@
        $imageType=$assembly.GetType('ArtImages')
        $http=$imageType.GetField('http',$static)
        $cache=$imageType.GetField('cache',$static)
        $savedHttp=$http.GetValue($null)
        $savedCache=$cache.GetValue($null)
        $client=[Net.Http.HttpClient]::new([BattleEquipmentOffline]::new())
        $http.SetValue($null,$client)
        $coldPath=Join-Path $scratch 'empty-art-cache'
        $cache.SetValue($null,$coldPath)
    }
    $book=[Activator]::CreateInstance($assembly.GetType('Handbook'))
    $window=Field $book 'window'
    $window.ShowInTaskbar=$false; $window.WindowStartupLocation='Manual'; $window.Left=-12000
    $window.Show()
    if($RestartProfile) {
        ($window.FindName('Navigation')).SelectedIndex=4
        Click ($window.FindName('Battle'))
        $current=$assembly.GetType('BattleWindow').GetField('current',$static)
        Wait-Until {$current.GetValue($null)} '重启应用后未打开对战'
        $battle=$current.GetValue($null)
        $first=(Field $battle 'left').Export(); $second=(Field $battle 'right').Export()
        Check ((Training-Key $first) -eq '1|210,12,175,10,9,52|42433,42432,42431' -and $first.TitleId -eq 152 -and
            (Training-Key $second) -eq '7|4,36,125,40,110,120|42428,42430,42432' -and $second.TitleId -eq 0) '全新 Windows 进程从磁盘读取两只精灵的六项学习力、三孔与能力称号'
        return
    }
    ($window.FindName('PageTabs')).SelectedIndex=3
    Wait-Until { Field $book 'editor' } '精灵页未打开配装'
    $editor=Field $book 'editor'
    $art=Field $book 'art'
    $db=Field $book 'battles'
    $rainbow=$db.Marks[41176]
    $entriesText=$editor.GetType().GetMethod('MarkEntries',$static)
    $wording=$entriesText.Invoke($null,[object[]]@($rainbow))
    Check ($rainbow.Horns -eq 3 -and $rainbow.StatEntries -eq 3 -and ($rainbow.HiddenEntries -join ',') -eq '1,3' -and
        $wording.Contains('3 条属性词条') -and $wording.Contains('隐藏加成 防御+20、特防+20')) '炫彩·天仅计三条基础词条，另列隐藏双防加成'
    $fallback=[BattleMark]::new(); $fallback.Horns=5
    Check ($entriesText.Invoke($null,[object[]]@($fallback)) -eq '五角') '缺失六维数据时，默认五角不会被显示为五条基础属性'
    $limited=$db.Default(1600)
    $limited.MarkIds=[int[]]@(10147,0,0)
    $db.Validate($limited)
    $limited.MarkIds[1]=10147
    $limitHit=$false
    try { $db.Validate($limited) } catch { $limitHit=$_.Exception.GetBaseException().Message.Contains('数量上限') }
    Check ($db.Marks[10147].Copies -eq 1 -and $limitHit) '专属的斯科瑞攻击刻印最多可装备一枚'
    $skillIds=($editor.Export().MoveIds -join ',')
    $tabs=Field $editor 'tabs'
    $tabs.SelectedIndex=2
    Pump 90
    $nature=Field $editor 'nature'
    Check (@(Visible-Labels $nature) -contains $nature.SelectedItem.Label) '折叠的性格选择框显示中文性格名'
    $slots=Field $editor 'markSlots'
    $markOne=Field $slots[0] 'Button'
    $markTwo=Field $slots[1] 'Button'
    Check ($slots.Length -eq 3 -and $markOne.Parent.Columns -eq 3) '精灵页显示三个独立刻印孔位'
    In-Bag $markTwo 'mark' 42432 $db.Marks[42432].Name
    Check (($editor.Export().MarkIds -join ',') -eq '0,42432,0') '刻印只装入第二孔'
    Check-Icon (Field $slots[1] 'icon') 'mark' 42432
    Save-View $window 'book-marks'
    In-Bag $markTwo 'mark' 0 '' $true
    Check (($editor.Export().MarkIds -join ',') -eq '0,0,0' -and (Field $slots[1] 'icon').Source -eq $null -and
        (Field $slots[1] 'add').Visibility -eq 'Visible' -and (Field $slots[1] 'name').Text -eq '选择') '卸下刻印立即恢复空孔并清除贴图与配置'
    Set-Effort $editor @(18,22,140,26,168,100)
    $firstMarks=@(42430,42432,42431)
    for($slot=0;$slot -lt 3;$slot++){Equip-Mark $editor $slot $firstMarks[$slot]}
    $firstKey=Training-Key $editor.Export()
    Check ($firstKey -eq '1|18,22,140,26,168,100|42430,42432,42431') '图鉴逐项录入六项学习力、逐孔装备三枚不同刻印'
    $untitled=$db.Stats($editor.Export())
    Choose-Title $editor 494 $true
    $star=$db.Stats($editor.Export())
    $gains=@(for($i=0;$i -lt 6;$i++){$star[$i]-$untitled[$i]})
    Check ($editor.Export().TitleId -eq 494 -and (Field $editor 'titleButton').Content -eq '星光之旅' -and
        ($gains -join ',') -eq '30,30,30,30,25,40' -and ((Field $editor 'final').Text -join ',') -eq ($star -join ',')) '实际佩戴星光之旅后六维分别增加 30、30、30、30、25、40'
    Choose-Title $editor 0
    Check ($editor.Export().TitleId -eq 0 -and ($db.Stats($editor.Export()) -join ',') -eq ($untitled -join ',')) '卸下称号立即恢复原面板'
    Choose-Title $editor 152
    $tabs.SelectedIndex=3
    Pump 70
    $suit=Field $editor 'suitSlot'
    $eye=Field $editor 'eyewearSlot'
    In-Bag (Field $suit 'Button') 'suit' 337 $db.Suits[337].Name
    In-Bag (Field $eye 'Button') 'cloth' 1300773 $db.Eyewear[1300773].Name
    Check-Icon (Field $suit 'icon') 'suit' 337
    Check-Icon (Field $eye 'icon') 'cloth' 1300773
    Check ((Field $editor 'titleButton').Content -eq $db.Titles[152].Name -and
        (Field $editor 'equipmentNotes').Text.Contains($db.Suits[337].Name)) '称号与已选装备的效果可见'
    ($window.FindName('PageTabs')).SelectedIndex=0
    ($window.FindName('PageTabs')).SelectedIndex=3
    $editor=Field $book 'editor'
    $restored=$editor.Export()
    Check ($restored.SuitId -eq 337 -and $restored.EyewearId -eq 1300773 -and $restored.TitleId -eq 152 -and
        ($restored.MoveIds -join ',') -eq $skillIds) '离开再打开图鉴配装，装备和原技能均保留'
    $second=Select-BookPet 7
    Set-Effort $second @(4,36,80,40,110,120)
    $secondMarks=@(42431,42430,42432)
    for($slot=0;$slot -lt 3;$slot++){Equip-Mark $second $slot $secondMarks[$slot]}
    $secondKey=Training-Key $second.Export()
    $editor=Select-BookPet 1
    Check ((Training-Key $editor.Export()) -eq $firstKey -and $secondKey -eq '7|4,36,80,40,110,120|42431,42430,42432') '两只精灵各自保存六项学习力与三个孔位'
    Click ($window.FindName('PrimaryAction'))
    $current=$assembly.GetType('BattleWindow').GetField('current',$static)
    Wait-Until { $current.GetValue($null) } '没有打开对战模拟'
    $battle=$current.GetValue($null)
    $left=Field $battle 'left'
    $right=Field $battle 'right'
    Check ($left.Export().SuitId -eq 337 -and $left.Export().EyewearId -eq 1300773 -and
        $left.Export().TitleId -eq 152 -and $right.Export().SuitId -eq 0) '带入对战只更新我方配置'
    Check ((Training-Key $left.Export()) -eq $firstKey -and (Training-Key $right.Export()) -eq $secondKey) '首次从详情带入对战，我方与默认对方都读各自保存的六项学习力和三孔顺序'
    $leftTabs=Field $left 'tabs'
    $pet=$db.Pets[$left.Export().PetId]
    $petIcon=Field (Field $left 'petLine') 'icon'
    Check ($petIcon.Source -and (PixelHash $petIcon.Source) -eq (PixelHash $art.TypeIcon($pet.Type))) '对阵精灵按钮显示对应的属性图标'
    Check-TypePicker (Field $left 'petButton') $pet.Id $pet.Type
    $dual=$db.Pets.Values|Where-Object {$_.Type -eq 21}|Sort-Object Id|Select-Object -First 1
    Check-TypePicker (Field $left 'petButton') $dual.Id 21
    $leftTabs.SelectedIndex=1
    $skill=$db.Moves[$left.Export().MoveIds[0]]
    $skillIcon=Field (Field $left 'skillLines')[0] 'icon'
    $skillType=if ($skill.Category -eq 4) {-1} else {$skill.Type}
    Check ($skillIcon.Source -and (PixelHash $skillIcon.Source) -eq (PixelHash $art.TypeIcon($skillType))) '已选技能显示对应的属性图标'
    Check-TypePicker (Field $left 'skillButtons')[0] $skill.Id $skillType
    $savedKit=$left.Export()
    $statusId=$pet.Regular|Where-Object {$db.Moves[$_].Category -eq 4 -and $savedKit.MoveIds -notcontains $_}|Select-Object -First 1
    if ($statusId) {
        Check-TypePicker (Field $left 'skillButtons')[0] $statusId -1
        $trial=$left.Export()
        $trial.MoveIds[0]=$statusId
        $left.Apply($trial)
        Check ((PixelHash $skillIcon.Source) -eq (PixelHash $art.TypeIcon(-1))) '属性技能使用图鉴的蓝色六芒星'
        $left.Apply($savedKit)
    }
    $leftTabs.SelectedIndex=2
    $rightTabs=Field $right 'tabs'
    $rightTabs.SelectedIndex=2
    Pump 90
    $null=$leftTabs.Items[2].Focus()
    $null=$leftTabs.Items[2].MoveFocus([Windows.Input.TraversalRequest]::new([Windows.Input.FocusNavigationDirection]::Right))
    Check ($leftTabs.SelectedIndex -eq 3) '圆角分段仍支持键盘方向导航'
    Save-View $battle 'battle-gear'
    $wide=$battle.Width
    $battle.Width=390
    Pump 120
    $pair=((Field $battle 'pages').Items[0].Content).Content
    Check ([Windows.Controls.Grid]::GetRow($pair.Children[1]) -eq 1) '390 宽度下对手移至下一行'
    Save-View $battle 'battle-390'
    $battle.Width=$wide
    $switch=$left.GetType().GetMethod('SwitchPet',$flags)
    $null=$switch.Invoke($left,@([int]7))
    $null=$switch.Invoke($left,@([int]$restored.PetId))
    Check ($left.Export().SuitId -eq 337 -and $left.Export().EyewearId -eq 1300773) '对战中切换精灵再切回保留配装'
    $rightKit=$right.Export()
    $rightKit.TitleId=154
    $right.Apply($rightKit)
    (Field $battle 'mode').SelectedIndex=1
    Check (-not (Field $right 'playerControlled') -and (Field $left 'playerControlled')) '野怪模式仅我方启用玩家装备'
    (Field $battle 'mode').SelectedIndex=0
    (Field $battle 'pages').SelectedIndex=1
    $a=[BattleFighter]::new($db,$left.Export(),[BattleMode]::PvP)
    $b=[BattleFighter]::new($db,$right.Export(),[BattleMode]::PvP)
    $move=$db.Moves[(Field $battle 'leftSkill').SelectedItem.Id]
    $other=$db.Moves[(Field $battle 'rightSkill').SelectedItem.Id]
    (Field $battle 'leftSkill').UpdateLayout()
    Check (@(Visible-Labels (Field $battle 'leftSkill')) -contains $move.Name) '折叠的试算技能选择框显示中文技能名'
    $damageIcon=Find-Visual (Field $battle 'leftSkill') ([Windows.Controls.Image])
    $damageType=if ($move.Category -eq 4) {-1} else {$move.Type}
    Check ($damageIcon.Source -and (PixelHash $damageIcon.Source) -eq (PixelHash $art.TypeIcon($damageType))) '试算选招显示对应的属性图标'
    [BattleEngine]::PreparePreview($a,$b,$move,$other,(Field $battle 'room').SelectedIndex -eq 0)
    $hits=[BattleEngine]::HitRange($move)
    $low=[BattleEngine]::Damage($db,$a,$b,$move,217,$false,$hits[0])
    $high=[BattleEngine]::Damage($db,$a,$b,$move,255,$false,$hits[1])
    $range=if($low -eq $high) {"$high"} else {"$low – $high"}
    Check ((Field $battle 'leftResult').Children[1].Text -eq $range -and (Field $battle 'problem').Text -eq '') '界面红伤范围等于含双方装备的引擎结果'
    $null=$battle.GetType().GetMethod('Run',$flags).Invoke($battle,@())
    Check ((Field $battle 'log').Children.Count -gt 0 -and (Field $battle 'outcome').Text.Length -gt 0) '双方配装产生逐回合记录'
    $rightFile=Join-Path $scratch '7.json'
    $leftFile=Join-Path $scratch '1.json'
    $rightSaved=(Get-FileHash $rightFile).Hash
    (Field $right 'ev')[0].Text='34'
    Equip-Mark $right 2 42434
    $rightTrial=Training-Key $right.Export()
    Check ($rightTrial -ne $secondKey -and (Get-FileHash $rightFile).Hash -eq $rightSaved) '对手的临时学习力和刻印只存在于对战'
    Click (Get-Button $battle '模拟一场')
    $previousRange=(Field $battle 'leftResult').Children[1].Text
    Set-Effort $editor @(210,12,175,10,9,52)
    Equip-Mark $editor 0 42433
    $updatedKey=Training-Key $editor.Export()
    Click ($window.FindName('Battle'))
    Wait-Until { (Training-Key $left.Export()) -eq $updatedKey } '图鉴右上入口未传入新的六维配装'
    Check ([object]::ReferenceEquals($current.GetValue($null),$battle) -and $updatedKey -ne $firstKey -and
        $left.Export().TitleId -eq 152 -and $right.Export().TitleId -eq 154 -and
        (Training-Key $right.Export()) -eq $rightTrial) '从右上再次打开现有窗口，只更新我方，双方保留各自的能力称号'
    Check ((Field $battle 'log').Children.Count -eq 0 -and (Field $battle 'leftResult').Children[1].Text -ne $previousRange) '重新带入时立即刷新我方伤害、清除旧回合记录'
    $leftSaved=(Get-FileHash $leftFile).Hash
    (Field $left 'ev')[4].Text='29'
    Equip-Mark $left 2 42435
    $leftTrial=Training-Key $left.Export()
    Check ($leftTrial -ne $updatedKey -and (Get-FileHash $leftFile).Hash -eq $leftSaved) '我方在模拟器的学习力与三孔试装不会覆盖图鉴文件'
    $battle.Close()
    $battle=$null
    ($window.FindName('Navigation')).SelectedIndex=4
    Pump 100
    $category=$window.FindName('FilterChoice')
    Check (@(Visible-Labels $category) -contains $category.SelectedItem.Title) '资料库筛选框显示所选的实际类别名'
    Click ($window.FindName('Battle'))
    Wait-Until { $current.GetValue($null) } '资料库右上入口未重新打开对战'
    $battle=$current.GetValue($null)
    $left=Field $battle 'left'; $right=Field $battle 'right'
    Check ((Training-Key $left.Export()) -eq $leftTrial -and (Training-Key $right.Export()) -eq $rightTrial) '从非精灵页重新打开，保留上一场双侧各自的临时试装'
    $battle.Close(); $battle=$null
    $editor=Select-BookPet 1
    ($window.FindName('PageTabs')).SelectedIndex=0
    Click ($window.FindName('Battle'))
    Wait-Until { $current.GetValue($null) } '从精灵总览右上入口未重新打开对战'
    $battle=$current.GetValue($null)
    $left=Field $battle 'left'; $right=Field $battle 'right'
    Check ((Training-Key $left.Export()) -eq $updatedKey -and (Training-Key $right.Export()) -eq $rightTrial -and
        $left.Export().TitleId -eq 152 -and $right.Export().TitleId -eq 154) '从精灵总览重新打开，使用图鉴保存的六维、三孔和能力称号，同时保留对手试装'
    Check-TypePicker (Field $left 'petButton') 7 $db.Pets[7].Type $true
    Check-TypePicker (Field $right 'petButton') 1 $db.Pets[1].Type $true
    Check ((Training-Key $left.Export()) -eq $secondKey -and (Training-Key $right.Export()) -eq $updatedKey) '双方使用各自的精灵选择器时读入目标精灵的图鉴配置'
    Check-TypePicker (Field $right 'petButton') 7 $db.Pets[7].Type $true
    Check ((Training-Key $right.Export()) -eq $rightTrial) '同一精灵左右可独立试装，切回对手保留原试装'
    $second=Select-BookPet 7
    (Field $second 'ev')[2].Text='125'
    Equip-Mark $second 0 42428
    $newSecond=Training-Key $second.Export()
    $editor=Select-BookPet 1
    Click ($window.FindName('PrimaryAction'))
    Wait-Until { (Training-Key $left.Export()) -eq $updatedKey } '详情按钮未更新当前我方'
    Check ((Training-Key $right.Export()) -eq $rightTrial) '更新对手对应的图鉴后，带入我方仍保留当前对手临时配置'
    Check-TypePicker (Field $right 'petButton') 1 $db.Pets[1].Type $true
    Check-TypePicker (Field $right 'petButton') 7 $db.Pets[7].Type $true
    Check ((Training-Key $right.Export()) -eq $newSecond -and $newSecond -ne $secondKey) '再次主动切入对手时读取新版图鉴，旧缓存不会盖住新的学习力和刻印'
    if ($ColdOffline) {
        Check ((-not [IO.Directory]::Exists($coldPath)) -or
            @(Get-ChildItem -LiteralPath $coldPath -File -Recurse).Length -eq 0) '所有装备贴图检查均在断网、空磁盘缓存下通过'
    }
    $battle.Close(); $battle=$null
    $window.Close(); $window=$null
    $restart=@('-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',$PSCommandPath,'-Exe',(Resolve-Path $Exe).Path,'-RestartProfile',$scratch)
    if($ColdOffline){$restart+='-ColdOffline'}
    & (Join-Path $PSHOME 'powershell.exe') @restart
    if($LASTEXITCODE -ne 0){throw '独立进程的图鉴配置重载检查失败'}
} finally {
    if ($battle) { $battle.Close() }
    if ($window) { $window.Close() }
    $folder.SetValue($null,$saved)
    if ($client) {
        $http.SetValue($null,$savedHttp)
        $cache.SetValue($null,$savedCache)
        $client.Dispose()
    }
    $path=[IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($path).TrimEnd('\') -eq $tempRoot.TrimEnd('\') -and
        [IO.Path]::GetFileName($path) -match '^seer-loadout-qa-[a-f0-9]{32}$' -and [IO.Directory]::Exists($path)) {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}
