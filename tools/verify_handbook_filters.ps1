param(
    [string]$Exe = (Join-Path $PSScriptRoot '../dist/SeerHandbook.exe'),
    [string]$ScreenshotDirectory = (Join-Path $PSScriptRoot '../build/qa-handbook-filters'),
    [switch]$LiveOriginals
)
# Run under Windows PowerShell -STA. The real windows render offscreen. No desktop input is sent.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw '请使用 Windows PowerShell -STA。' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Web.Extensions,System.IO.Compression,System.IO.Compression.FileSystem,System.Net.Http
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags = [Reflection.BindingFlags]'Instance,Public,NonPublic'
function Field($object, [string]$name) {
    $field = $object.GetType().GetField($name, $flags)
    if (!$field) { throw "未找到 $($object.GetType().Name).$name" }
    return ,$field.GetValue($object)
}
function Assert($actual, [string]$message) { if (!$actual) { throw $message } }
function Pump([int]$ms) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({ $timer.Stop(); $frame.Continue = $false }.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Await([scriptblock]$predicate, [string]$message, [int]$seconds = 25) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $predicate)) {
        if ($watch.Elapsed.TotalSeconds -gt $seconds) { throw $message }
        Pump 40
    }
}
function Click($button) {
    if ($button -isnot [Windows.Controls.Button] -or !$button.IsEnabled) {
        throw "按钮不存在或被禁用：$($MyInvocation.Line.Trim())"
    }
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Button($node, [string]$name) {
    if ($node -is [Windows.Controls.Button] -and
        ([Windows.Automation.AutomationProperties]::GetName($node) -eq $name -or $node.Content -ceq $name)) { return $node }
    for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $i++) {
        $hit = Button ([Windows.Media.VisualTreeHelper]::GetChild($node, $i)) $name
        if ($hit) { return $hit }
    }
}
function FirstImage($node) {
    if ($node -is [Windows.Controls.Image]) { return $node }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $i++) {
        $image = FirstImage ([Windows.Media.VisualTreeHelper]::GetChild($node,$i))
        if ($image) { return $image }
    }
}
function Dialog($button, [string]$type, [scriptblock]$exercise) {
    $owner = [Windows.Window]::GetWindow($button)
    $state = @{ Ran = $false; Error = $null }
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds(100)
    $timer.add_Tick({
        $timer.Stop()
        $child = $owner.OwnedWindows | Where-Object { $_.IsVisible } | Select-Object -First 1
        try {
            Assert ($child -and $child.GetType().Name -eq $type) "按钮未打开 $type"
            $child.ShowInTaskbar = $false; $child.Left = -12000; $child.Top = -2000
            $child.UpdateLayout()
            & $exercise $child
        } catch { $state.Error = $_ }
        finally { if ($child -and $child.IsVisible) { $child.Close() }; $state.Ran = $true }
    }.GetNewClosure())
    $timer.Start()
    try { Click $button; Await { $state.Ran } "未进入 $type" }
    finally { $timer.Stop() }
    if ($state.Error) { throw $state.Error }
}
function Read-JsonEntry([string]$name) {
    $entry = $bundle.GetEntry($name)
    Assert $entry "EXE 缺少 $name"
    $reader = [IO.StreamReader]::new($entry.Open(), [Text.Encoding]::UTF8)
    try { return ,$serializer.DeserializeObject($reader.ReadToEnd()) } finally { $reader.Dispose() }
}
function PixelHash($bitmap) {
    Assert $bitmap '控件未显示图标。'
    $bgra = [Windows.Media.Imaging.FormatConvertedBitmap]::new($bitmap,[Windows.Media.PixelFormats]::Bgra32,$null,0)
    $stride = 4 * $bgra.PixelWidth
    $pixels = [byte[]]::new($stride * $bgra.PixelHeight)
    $bgra.CopyPixels($pixels, $stride, 0)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return "$($bgra.PixelWidth)x$($bgra.PixelHeight)/" + [Convert]::ToBase64String($sha.ComputeHash($pixels)) }
    finally { $sha.Dispose() }
}
function SourceIcon([string]$name) {
    $entry = $typeZip.GetEntry("$name.png")
    if ($entry) { $stream = $entry.Open() }
    else { $stream = [IO.File]::OpenRead((Join-Path $assets "type-extra/$name.png")) }
    $seekable = [IO.MemoryStream]::new()
    try {
        $stream.CopyTo($seekable); $seekable.Position = 0
        $frame = [Windows.Media.Imaging.BitmapImage]::new()
        $frame.BeginInit(); $frame.CacheOption = 'OnLoad'; $frame.StreamSource = $seekable; $frame.EndInit()
        return PixelHash $frame
    } finally { $seekable.Dispose(); $stream.Dispose() }
}
function Screenshot($visual, [string]$name) {
    $visual.UpdateLayout()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new([int]$visual.ActualWidth, [int]$visual.ActualHeight, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create((Join-Path $ScreenshotDirectory "$name.png"))
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
}
function ElementChoice([int]$id, [int]$tab, [string]$action) {
    Dialog $window.FindName('Elements') 'ElementPicker' {
        param($picker)
        $tabs = Field $picker 'tabs'
        $tabs.SelectedIndex = $tab; $picker.UpdateLayout()
        if ($action -eq 'reset') { Click (Button $picker '重置') }
        else {
            $caption = if ($id -eq 0) { '所有' } else { $typeNames[$id] }
            $tile = Button $tabs $caption
            Click $tile
            Assert ((Field $picker 'pending') -eq $id) "点选 $caption 后，待确认属性不是 $id"
        }
        if ($action -eq 'cancel') {
            $source = [Windows.PresentationSource]::FromVisual($picker)
            $key = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,$source,[Environment]::TickCount,[Windows.Input.Key]::Escape)
            $key.RoutedEvent = [Windows.Input.Keyboard]::PreviewKeyDownEvent
            $picker.RaiseEvent($key)
            Assert (!$picker.IsVisible -and $key.Handled) '属性筛选没有响应 Esc 取消。'
        } else { Click (Button $picker '确认') }
    }
}
function VerifyPets([int]$type, [bool]$inBook, [string]$text) {
    $expected = @(foreach ($r in $petRows) {
        if ((!$inBook -or $r[6] -eq '1') -and (!$type -or [int]$r[7] -eq $type) -and
            (!$text -or $r[0].Contains($text) -or $r[1].Contains($text))) { $r[0] }
    })
    # Text search promotes exact matches; directory order is checked separately without a query.
    $found = @($list.Items | ForEach-Object { $_.Id })
    if ($text) { $found = @($found | Sort-Object); $expected = @($expected | Sort-Object) }
    Assert ($expected.Count -gt 0 -and ($expected -join ',') -ceq ($found -join ',')) "属性 $type / 图鉴 $inBook / 搜索「$text」：预期 $($expected.Count) 条，实际 $($found.Count) 条。"
}
function MarkOptions([string]$ownerCaption, [string]$sortCaption, [bool]$confirm = $true) {
    Dialog $window.FindName('MarkFilters') 'MarkFilterWindow' {
        param($picker)
        Click (Button $picker "刻印类型 $ownerCaption")
        Click (Button $picker "刻印属性 $sortCaption")
        if ($confirm) { Click (Button $picker '确定') } else { Click (Button $picker '取消') }
    }
}
function Texts($node) {
    if ($node -is [Windows.Controls.TextBlock]) { $node.Text }
    for ($i = 0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $i++) {
        Texts ([Windows.Media.VisualTreeHelper]::GetChild($node,$i))
    }
}
function VerifyMarkDetails([string]$id, [string]$caption, [string[]]$expectedRows) {
    $match = $list.Items | Where-Object { $_.Id -eq $id } | Select-Object -First 1
    Assert $match "当前角数没有预期的刻印 #$id。"
    $list.SelectedItem = $match; $list.ScrollIntoView($match); $window.UpdateLayout()
    $body = $window.FindName('Body')
    Assert (((Texts $body) -join ' ').Contains($caption)) "#$id 详情缺少 $caption。"
    $grid = $body.Children | Where-Object { $_ -is [Windows.Controls.Grid] -and $_.RowDefinitions.Count -gt 0 } | Select-Object -First 1
    Assert $grid "#$id 缺少属性明细。"
    $actual = @(for ($row = 0; $row -lt $grid.RowDefinitions.Count; $row++) {
        $cells = [string[]]::new($grid.ColumnDefinitions.Count)
        foreach ($cell in $grid.Children) {
            if ([Windows.Controls.Grid]::GetRow($cell) -eq $row) { $cells[[Windows.Controls.Grid]::GetColumn($cell)] = $cell.Child.Text }
        }
        $cells -join ','
    })
    Assert (($actual -join '/') -ceq ($expectedRows -join '/')) "#$id 的词条、隐藏列或合计不符：$($actual -join '/')"
}
function OverviewStats() {
    $overview = Field $book 'overview'
    if (!$overview) { return }
    $grid = $overview.Children | Where-Object { $_ -is [Windows.Controls.Primitives.UniformGrid] } | Select-Object -First 1
    if (!$grid) { return }
    foreach ($row in $grid.Children) { "$($row.Children[0].Text)=$($row.Children[1].Text)" }
}
function Values([int[]]$stats) {
    $labels = '攻击','防御','特攻','特防','速度','体力'
    return (0..5 | ForEach-Object { "$($labels[$_])=$($stats[$_])" }) -join ','
}
function VerifyArt([hashtable]$sample) {
    $id = [string]$sample.Id
    $skin = $sample.ContainsKey('half')
    $label = if ($skin) { "皮肤 #$id" } else { "本体 #$id" }
    $expected = if ($skin) { 'half','webHead' } else { 'body','alternateBody','webHead','head' }
    $row = $list.Items | Where-Object { $_.Id -eq $id } | Select-Object -First 1
    Assert $row "找不到$label。"
    $list.SelectedItem = $row; $list.ScrollIntoView($row)
    Await { $window.FindName('Zoom').IsEnabled -and $window.FindName('Portrait').Source } "$label 未显示原图。" 120
    Dialog $window.FindName('Zoom') 'OriginalArtWindow' {
        param($viewer)
        $kinds = Field $viewer 'kinds'; $variant = Field $viewer 'variant'; $picture = Field $viewer 'picture'
        Assert ($kinds[$variant.SelectedIndex] -eq $expected[0]) "$label 默认图像应为 $($expected[0])。"
        if (!$skin) { Assert ($kinds.Count -eq 4 -and $kinds -notcontains 'half') "$label 的两套立绘与两套头像选项有误。" }
        foreach ($kind in $expected) {
            $idx = [Array]::IndexOf($kinds,$kind)
            Assert ($idx -ge 0) "$label 缺少 $kind 原图入口。"
            $variant.SelectedIndex = $idx
            Await { (Field $viewer 'current') -and (Field $viewer 'save').IsEnabled } "$label 的 $kind 未完成加载。" 120
            $item = Field $viewer 'current'
            $reference = $sample[$kind]
            Assert ($item.Extension -eq $reference[0] -and $picture.Source.PixelWidth -eq $reference[1] -and $picture.Source.PixelHeight -eq $reference[2]) "$label 的 $kind 原图格式或尺寸与图源不符。"
            if ($kind -eq $expected[0]) {
                $expectedPixels = PixelHash $item.Bitmap
                Await { $window.FindName('Portrait').Source -and (PixelHash $window.FindName('Portrait').Source) -ceq $expectedPixels } "$label 的详情图与默认原图像素不同。" 120
            }
            Click (Field $viewer 'native')
            $scale = [Windows.PresentationSource]::FromVisual($viewer).CompositionTarget.TransformToDevice
            Assert ([Math]::Abs($picture.Width*$scale.M11-$reference[1]) -lt 0.001 -and [Math]::Abs($picture.Height*$scale.M22-$reference[2]) -lt 0.001) "$label 的 $kind 未按 100% 像素显示。"
            Click (Field $viewer 'fit')
            Assert ([double]::IsNaN($picture.Width) -and $picture.Stretch -eq 'Uniform') "$label 的 $kind 无法恢复适应窗口。"
            $path = Join-Path $scratch ("$id-$kind" + $item.Extension)
            $item.SaveCopy($path)
            Assert ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $reference[3]) "$label 的 $kind 保存字节与独立源图片不同。"
        }
        $viewer.Close()
    }
}
function VerifyOfflineAvatar([string]$id,[string]$entry,[string]$fingerprint) {
    Assert ($bundle.GetEntry($entry)) "资料包缺少头像 $entry。"
    $search.Text=$id
    Await { $list.SelectedItem.Id -eq $id -and $list.ItemContainerGenerator.ContainerFromItem($list.SelectedItem) } "断网时未找到精灵形态 #$id。"
    $tile=$list.ItemContainerGenerator.ContainerFromItem($list.SelectedItem)
    Await { $image = FirstImage $tile; $image -and $image.Source -and (PixelHash $image.Source) -ceq "80x80/$fingerprint" } "断网时 #$id 列表头像未与来源缩图逐像素匹配。"
}

Add-Type -ReferencedAssemblies System.Net.Http -WarningAction SilentlyContinue -TypeDefinition @'
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public sealed class OfflineRosterImages : HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) {
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}
'@

$assets = (Resolve-Path (Join-Path $PSScriptRoot '../assets')).Path
$typeZip = [IO.Compression.ZipFile]::OpenRead((Join-Path $assets 'types.zip'))
$bundle = [IO.Compression.ZipArchive]::new($assembly.GetManifestResourceStream('catalog.zip'))
$serializer = [Web.Script.Serialization.JavaScriptSerializer]::new()
$serializer.MaxJsonLength = [int]::MaxValue
$folder = $assembly.GetType('Handbook').GetField('buildFolder',[Reflection.BindingFlags]'Static,Public,NonPublic')
$previous = $folder.GetValue($null)
$cacheField = $assembly.GetType('ArtImages').GetField('cache',[Reflection.BindingFlags]'Static,NonPublic')
$previousCache = $cacheField.GetValue($null)
$httpField = $assembly.GetType('ArtImages').GetField('http',[Reflection.BindingFlags]'Static,NonPublic')
$realClient=$httpField.GetValue($null); $offlineClient=[Net.Http.HttpClient]::new([OfflineRosterImages]::new())
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $tempRoot ('seer-filters-qa-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($ScreenshotDirectory)
$window = $null
try {
    $null = [IO.Directory]::CreateDirectory($scratch)
    $folder.SetValue($null, $scratch)
    $cacheField.SetValue($null,(Join-Path $scratch 'Art'))
    $httpField.SetValue($null,$offlineClient)
    $petRows = Read-JsonEntry 'pets.json'
    $elements = Read-JsonEntry 'elements.json'
    $typeNames = @{}; $typesByName = @{'所有' = 0}; $partsCount = @{}
    foreach ($e in $elements) {
        $typeNames[[int]$e.Id] = $e.Name.Replace(' ','·'); $typesByName[$typeNames[[int]$e.Id]] = [int]$e.Id
        $partsCount[[int]$e.Id] = $e.Parts.Count
    }
    Assert ($typeNames[3] -eq '火' -and $typeNames[133] -eq '远古·水') '资料包的属性编号不符。'
    $book = [Activator]::CreateInstance($assembly.GetType('Handbook'))
    $window = Field $book 'window'
    $window.ShowInTaskbar = $false; $window.ShowActivated = $false
    $window.WindowStartupLocation = 'Manual'; $window.Left = -12000; $window.Top = -2000
    $window.Width = 1210; $window.Height = 840; $window.Show()
    $list = $window.FindName('Results'); $search = $window.FindName('Search'); $filter = $window.FindName('FilterChoice')
    $nav = $window.FindName('Navigation'); $tabs = $window.FindName('PageTabs')
    Await { $list.Items.Count -and (OverviewStats) } '精灵档案或能力面板未载入。'
    # Species use the game's head PNG first. Skin forms use the site's head WebP first.
    # BGRA digests come from independent downloads of those original files.
    # Each original is resized with Lanczos and centered on transparent 80×80 RGBA.
    $filter.SelectedIndex=1
    VerifyOfflineAvatar '1' 'pet-icon/b6792b5ce5f6bbf6b1b78cffb2c5751288f90bea.png' '6i2mOn9MD9Hq70rp/vLMUzVDpPnVQe+6EOvq3LQ3W9Y='
    VerifyOfflineAvatar '4' 'pet-icon/505f9c0839a0f8b0eb7cf5869948b35107c3b3f8.png' 'sNLSCsg6CcPVBvkM6WUjhCRU1jEVCbOiz+8jt+64Bf8='
    VerifyOfflineAvatar '1400001' 'skin-icon/1400001.png' 'Rg8lqMCCaseEIikLMxHHx21QG91XWKWP9BDD0riNg4Y='
    $httpField.SetValue($null,$realClient)
    $search.Clear(); $filter.SelectedIndex=0
    Await { $list.Items.Count -gt 1000 -and $list.SelectedItem.Id -eq '1' } '精灵头像查验后未恢复主目录。'
    Write-Host 'PASS 冷缓存断网时，两只本体与一款皮肤形态均使用与来源像素一致的 80×80 头像。'

    Dialog $window.FindName('Elements') 'ElementPicker' {
        param($picker)
        $pickerTabs = Field $picker 'tabs'
        $seen = @{}
        for ($t = 0; $t -lt $pickerTabs.Items.Count; $t++) {
            $tab = $pickerTabs.Items[$t]
            $grid = $tab.Content.Content
            foreach ($tile in $grid.Children) {
                $name = [Windows.Automation.AutomationProperties]::GetName($tile)
                Assert ($typesByName.ContainsKey($name)) "属性页含未知图标 $name"
                $id = $typesByName[$name]; $seen[$id] = $true
                Assert ($id -eq 0 -or $partsCount[$id] -eq $t+1) "$name 出现在错误的单/双属性页。"
                $expected = SourceIcon $id
                $actual = PixelHash $tile.Content.Children[0].Child.Source
                Assert ($actual -ceq $expected) "属性 $id $name 的控件图像与源文件不符 ($actual / $expected)。"
            }
        }
        Assert ($seen.Count -eq $elements.Count + 1 -and $seen.ContainsKey(132) -and $seen.ContainsKey(133)) '属性选择器未完整呈现单属性和双属性。'
        $picker.Close()
    }
    Assert ((PixelHash ($window.FindName('FilterElementIcon').Source)) -ceq (SourceIcon '0')) '全部属性按钮未使用 0.png。'
    $art = Field $book 'art'
    Assert ((PixelHash $art.TypeIcon(-1)) -ceq (SourceIcon 'prop')) '属性技能未使用独立的 prop.png。'
    VerifyPets 0 $true ''
    ElementChoice 3 0 'accept'; VerifyPets 3 $true ''
    Assert ($list.Items.Id -contains '7') '火属性缺少小火猴。'
    $fireBookCount = $list.Items.Count
    $filter.SelectedIndex = 1; VerifyPets 3 $false ''
    Assert ($list.Items.Count -gt $fireBookCount) '火属性的额外形态未随“全部形态”显示。'
    $filter.SelectedIndex = 0
    ElementChoice 133 1 'cancel'; VerifyPets 3 $true ''
    ElementChoice 133 1 'accept'; VerifyPets 133 $true ''
    Assert ($list.Items.Id -contains '4953') '远古·水缺少神代·伊优。'
    Assert ((PixelHash ($window.FindName('FilterElementIcon').Source)) -ceq (SourceIcon '133')) '选定后主按钮未显示远古·水的原图标。'
    $filter.SelectedIndex = 1; VerifyPets 133 $false ''
    $search.Text = '伊优'; Pump 400; VerifyPets 133 $false '伊优'
    $search.Clear(); Pump 400
    ElementChoice 0 0 'reset'; VerifyPets 0 $false ''
    Assert ($list.Items.Count -gt @($petRows | Where-Object { $_[6] -eq '1' }).Count) '“全部形态”未包含额外形态。'
    Write-Host "PASS $($elements.Count) 种属性及全部图标，单/双精确匹配、确认、取消、重置、搜索与全部形态。"

    $nav.SelectedIndex = 3
    $marks = (Read-JsonEntry 'equipment.json')['Marks']
    $sourceMarks = $serializer.DeserializeObject([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../data/equipment/marks.json')))
    $meta = @{}
    foreach ($m in $sourceMarks) {
        $id = [string]$m['id']; $score = [int[]]::new(6)
        if ($m['type'] -eq 3) { $base = $m['base_attri_value'] } else { $base = $m['arg'] }
        # A missing vector falls back to five. An existing empty vector has zero nonzero terms.
        $horns = if ($null -eq $base) { 5 } else { @($base | Where-Object { $_ -ne 0 }).Count }
        $cap = if ($m['type'] -eq 3) { $m['max_attri_value'] } elseif ($m['type'] -eq 0) { $m['arg'] }
        for ($i = 0; $i -lt 6; $i++) {
            if ($cap.Count -eq 6) { $score[$i] += $cap[$i] }
            if ($m['type'] -eq 3 -and $m['extra_attri_value'].Count -eq 6) { $score[$i] += $m['extra_attri_value'][$i] }
        }
        Assert ($marks.ContainsKey($id) -and $marks[$id]['Horns'] -eq $horns) "刻印 #$id 的角数与源配置不符，应为 $horns。"
        $meta[$id] = @{
            Corner = $horns
            Exclusive = @($m['monster_id'] | Where-Object { $_ -ne 0 }).Count -gt 0
            Score = @($score[0], $score[2], ($score[1]+$score[3]), $score[4], $score[5])
        }
    }
    Assert ($marks.Count -eq $meta.Count) '主刻印图鉴与来源快照条目数不一致。'
    Assert ($meta['10033'].Corner -eq 1 -and $meta['10134'].Corner -eq 6) '普通能力刻印的角数应由 Arg 非零项推断。'
    $previousId = [int]::MaxValue
    foreach ($item in $list.Items) {
        Assert ([int]$item.Id -lt $previousId) "默认排序中 #$($item.Id) 未按编号降序排列。"
        $previousId = [int]$item.Id
    }
    $shapeNames = @('全部','一角','二角','三角','四角','五角','六角')
    foreach ($corners in 1..6) {
        Click (Button $window.FindName('MarkShapes') $shapeNames[$corners])
        $ids = @($list.Items | ForEach-Object { $_.Id })
        $expectedCount = @($meta.Values | Where-Object { $_.Corner -eq $corners }).Count
        Assert ($ids.Count -gt 0 -and $ids.Count -eq $expectedCount) "$corners 角刻印数量不符。"
        foreach ($id in $ids) { Assert ($meta[$id].Corner -eq $corners) "$corners 角混入 #$id" }
        if ($corners -eq 1) { VerifyMarkDetails '10033' '一角（1 条属性词条）' @('属性,加成','攻击,35') }
        if ($corners -eq 2) {
            VerifyMarkDetails '42432' '二角（2 条属性词条）' @('属性,初始,满级,隐藏,合计','速度,3,30,3,33','体力,11,111,5,116')
        }
        if ($corners -eq 3) {
            # The defense rows are granted only by hidden stats and must not turn this into a five-corner mark.
            VerifyMarkDetails '41176' '三角（3 条属性词条）' @('属性,初始,满级,隐藏,合计','攻击,4,40,0,40','防御,0,0,20,20','特防,0,0,20,20','速度,3,30,0,30','体力,7,70,0,70')
        }
        if ($corners -eq 5) { Assert ($ids -notcontains '10033') '普通能力刻印 #10033 被分类为五角。' }
        if ($corners -eq 6) { Assert ($ids -contains '40466' -and $ids -contains '10134') '六角筛选遗漏全能 #40466 或普通能力 #10134。' }
    }
    Click (Button $window.FindName('MarkShapes') '全部')
    foreach ($exclusive in $true,$false) {
        $ownerName = if ($exclusive) { '专属刻印' } else { '非专属刻印' }
        MarkOptions $ownerName '默认'
        $ids = @($list.Items | ForEach-Object { $_.Id })
        $expectedCount = @($meta.Values | Where-Object { $_.Exclusive -eq $exclusive }).Count
        Assert ($ids.Count -gt 0 -and $ids.Count -eq $expectedCount) "$ownerName 数量不符。"
        foreach ($id in $ids) { Assert ($meta[$id].Exclusive -eq $exclusive) "$ownerName 混入 #$id" }
    }
    $before = $list.Items.Id -join ','
    MarkOptions '专属刻印' '体力' $false
    Assert (($list.Items.Id -join ',') -ceq $before) '取消刻印筛选后列表发生变化。'
    $sortNames = '攻击','特攻','双防','速度','体力'
    for ($n = 0; $n -lt $sortNames.Count; $n++) {
        MarkOptions '全部刻印' $sortNames[$n]
        Assert ($list.Items.Count -eq $meta.Count) "$($sortNames[$n]) 排序丢失刻印。"
        $last = [int]::MaxValue; $lastId = [int]::MaxValue
        foreach ($row in $list.Items) {
            $value = $meta[$row.Id].Score[$n]
            Assert ($value -lt $last -or ($value -eq $last -and [int]$row.Id -lt $lastId)) "$($sortNames[$n]) 分值/编号降序有误，#$($row.Id) 的 $value 位于 #$lastId 的 $last 后。"
            $last = $value; $lastId = [int]$row.Id
        }
    }
    Write-Host "PASS $($marks.Count) 枚刻印的角数、专属/非专属与满级含隐藏加成的六维排序。"

    $nav.SelectedIndex = 0
    $filter.SelectedIndex = 0
    $target = $list.Items | Where-Object { $_.Id -eq '1' } | Select-Object -First 1
    Assert $target '图鉴缺少 #1。'
    $list.SelectedItem = $target; $list.ScrollIntoView($target)
    $tabs.SelectedIndex = 0
    Await { (Field $book 'battles') -and (OverviewStats) -and $window.FindName('WornMarks').Children.Count -eq 3 } '精灵档案未显示默认面板和三个孔位。'
    Await { $window.FindName('Portrait').Source } '截图前未载入布布种子的立绘。'
    $db = Field $book 'battles'
    $species = $db.Pets[1].Base
    $baseline = [int[]]@(for ($i = 0; $i -lt 6; $i++) { 2*$species[$i] + 31 + $(if ($i -eq 5) { 110 } else { 5 }) })
    Assert (((OverviewStats) -join ',') -ceq (Values $baseline)) '默认 100 级、个体 31、平衡性格的六维与种族值公式不符。'
    $worn = $window.FindName('WornMarks')
    foreach ($width in 1210,820) {
        $window.Width = $width; Pump 220; $window.UpdateLayout()
        $container = $list.ItemContainerGenerator.ContainerFromItem($list.SelectedItem)
        $panel = [Windows.Media.VisualTreeHelper]::GetParent($container)
        $info = $window.FindName('DetailPane')
        $wide = $width -gt 1000
        Assert ($panel.GetType().Name -eq 'PetRosterPanel' -and $panel.Columns -eq $(if ($wide) { 3 } else { 2 })) "$width 宽头像网格列数错误。"
        Assert ([Windows.Controls.Grid]::GetRow($info) -eq $(if ($wide) { 0 } else { 1 })) "$width 宽精灵档案未切换预期布局。"
        Assert ($worn.Visibility -eq 'Visible' -and $worn.Children.Count -eq 3) "$width 宽档案没有三个可见刻印孔。"
        Assert ($window.FindName('Portrait').ActualWidth -gt 100 -and $info.ActualWidth -gt 250) "$width 宽立绘或能力面板不可见。"
        Screenshot $window.Content "pets-$width"
    }
    Dialog $worn.Children[2] 'BattleInventoryPicker' {
        param($picker)
        $preview = Field $picker 'markPanel'
        Assert ($preview.GetType().GetProperty('Slot',$flags).GetValue($preview,$null) -eq 2) '820 宽点击档案第三孔未直达第三孔。'
        Click (Button $picker '取消')
    }
    $tabs.SelectedIndex = 0
    Await { (OverviewStats) -and $worn.IsVisible } '窄屏第三孔取消后无法回到档案。'
    $window.Width = 1210; Pump 160
    $chosenSlot = 1
    $button = $worn.Children[$chosenSlot]
    Assert ([Windows.Automation.AutomationProperties]::GetName($button).StartsWith('更换刻印 2 ')) '第二个孔位缺少独立的选择入口。'
    Dialog $button 'BattleInventoryPicker' {
        param($picker)
        $preview = Field $picker 'markPanel'
        Assert ($preview.GetType().GetProperty('Slot',$flags).GetValue($preview,$null) -eq $chosenSlot) '从档案第二孔打开后，背包选中了错误孔位。'
        $searchBox = Field $picker 'search'; $grid = Field $picker 'grid'
        $searchBox.Text = '42432'
        Await { $grid.Items.Count -eq 1 -and $grid.ItemContainerGenerator.ContainerFromIndex(0) } '背包无法按编号找到 #42432。'
        $tile = $grid.ItemContainerGenerator.ContainerFromIndex(0).Content.Children[0]
        Click $tile
        Assert ((Field $picker 'candidate').Id -eq 42432) '未选中 #42432。'
        Click (Field $picker 'accept')
    }
    $expectedPath = Join-Path $scratch '1.json'
    Await { [IO.File]::Exists($expectedPath) } '确认后未保存当前精灵的刻印。'
    $loadout = $serializer.DeserializeObject([IO.File]::ReadAllText($expectedPath))
    Assert (($loadout['MarkIds'] -join ',') -eq '0,42432,0') '写入了错误刻印孔，或改动了其他孔。'
    $tabs.SelectedIndex = 0
    $configured = [int[]]$baseline.Clone(); $configured[4] += 33; $configured[5] += 116
    Await { ((OverviewStats) -join ',') -ceq (Values $configured) } '配装后六维应只增加速度 33、体力 116。'
    Assert ([Windows.Automation.AutomationProperties]::GetName($worn.Children[1]).Contains($db.Marks[42432].Name)) '首页第二孔未显示所选刻印名称。'
    Screenshot $window.Content 'pets-equipped'
    Write-Host "PASS 默认与已配六维、档案第二孔直达及隔离保存；截图 $ScreenshotDirectory"
    if ($LiveOriginals) {
        # Reference bytes fetched independently from newseer.61.com/web/monster//{body,head}/{id}.png
        # and img.yuyuqaq.cn/seer-pet/{body,head}/{id}.{png,webp}.
        VerifyArt @{ Id=1
            body=@('.png',220,344,'6d2f6e17d043619667f555f22e23034fb30292f111f23ddda6b309e539691542')
            alternateBody=@('.png',220,344,'4a4fd51f080442768c0f3a7c0abc14a5c40abec919758a4fed243fdd7d38f82e')
            webHead=@('.webp',200,200,'3502a63b564bb73bced535d04f1d21ef988f06fcd1ddadaddde4f2ffe861dcb5')
            head=@('.png',200,200,'eb3a1aab943d3a868a90a1500a411375dfc5acc04992a7b444c9a22395099b73') }
        VerifyArt @{ Id=4
            body=@('.png',192,288,'fa2212508b04809d89de91ac07679bc039ea2624f01497c6368fdb7fb66d27cd')
            alternateBody=@('.png',192,288,'3667ae7886cea24ce2f688651e168c8bfa5c9d3dd462b7579b456476e69d034d')
            webHead=@('.webp',200,200,'f7cdd15484d7917c77c8aab02c062f71b769790b4165c20110e573b45f713938')
            head=@('.png',200,200,'34faf38648350d4c3fb1c2779e7017f2677047c22b32e152a808574dbe0f2ff1') }
        Write-Host 'PASS 本体 #1 和 #4 两套立绘、双头像、100% 及八份保存字节与独立图源一致。'
        $nav.SelectedIndex = 1
        VerifyArt @{ Id=728
            half=@('.png',396,704,'dbb022bb8adac8329be955c7a4471cf6a7197aa45cca239b53d2c5c921ee6616')
            webHead=@('.webp',200,200,'6c3b8506673949852bc0258628830c865aee043d2c645fef6e0fa1a817569ab6') }
        VerifyArt @{ Id=730
            half=@('.png',396,704,'71a546f7b3b8fb170940edbe9988c0ca8583d0aeda5ce9ed39b896722620ec10')
            webHead=@('.webp',200,200,'1ac0b4c89cf0ec054541a8fb74e805dc1c3c907b08affbdaf0586164e325fc06') }
        VerifyArt @{ Id=731
            half=@('.png',396,704,'db04de8e6a5034866bef6369580e5b66eb1d014ca07a4cc3cd374d1ae30dd452')
            webHead=@('.webp',200,200,'bef2d3b74813edf27f936d2293db263c9b363a54be3c36cfa397e30007d4f0ec') }
        Write-Host 'PASS 皮肤 #728、#730、#731 显示各自的 396×704 卡面，切换 WebP 头像并保存的六份原文件与来源一致。'
    }
    Write-Host ("已验证 EXE SHA-256 " + (Get-FileHash -LiteralPath $assembly.Location -Algorithm SHA256).Hash)
} finally {
    if ($window) { $window.Close() }
    $folder.SetValue($null, $previous)
    $cacheField.SetValue($null, $previousCache)
    $httpField.SetValue($null,$realClient); $offlineClient.Dispose()
    $typeZip.Dispose(); $bundle.Dispose()
    if (Test-Path -LiteralPath $scratch) {
        $resolved = (Resolve-Path -LiteralPath $scratch).Path
        if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $tempRoot.TrimEnd('\') -and
            [IO.Path]::GetFileName($resolved) -match '^seer-filters-qa-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
