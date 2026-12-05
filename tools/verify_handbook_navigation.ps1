param(
    [string]$Exe = (Join-Path $PSScriptRoot '../dist/SeerHandbook.exe'),
    [string]$ScreenshotDirectory = (Join-Path $PSScriptRoot '../build/qa-handbook-navigation')
)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test under Windows PowerShell -STA.' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Web.Extensions,System.IO.Compression,System.Net.Http
. (Join-Path $PSScriptRoot 'capture_wpf.ps1')
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$flags = [Reflection.BindingFlags]'Instance,Public,NonPublic'
function Field($object, [string]$name) { return ,$object.GetType().GetField($name,$flags).GetValue($object) }
function Check($value, [string]$message) { if (!$value) { throw $message } }
function Pump([int]$ms = 50) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({$timer.Stop(); $frame.Continue = $false}.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Await([scriptblock]$condition, [string]$message) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $condition)) {
        if ($watch.Elapsed.TotalSeconds -gt 30) { throw $message }
        Pump
    }
}
function Press($button) {
    Check ($button -and $button.IsVisible -and $button.IsEnabled) 'A route has no enabled, visible action.'
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Tap($row,[bool]$withScroll=$false) {
    $tile = $list.ItemContainerGenerator.ContainerFromItem($row)
    Check $tile 'Selected search result has no visible tile.'
    $down=[Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,[Environment]::TickCount,'Left')
    $down.RoutedEvent=[Windows.Input.Mouse]::PreviewMouseDownEvent; $tile.RaiseEvent($down)
    if($withScroll){$wheel=[Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,[Environment]::TickCount,-120);$wheel.RoutedEvent=[Windows.Input.Mouse]::MouseWheelEvent; $tile.RaiseEvent($wheel)}
    $evt = [Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,[Environment]::TickCount,'Left')
    $evt.RoutedEvent = [Windows.Input.Mouse]::MouseUpEvent
    $tile.RaiseEvent($evt)
}
function Key($target, $key, $routedEvent) {
    $evt = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,[Windows.PresentationSource]::FromVisual($window),[Environment]::TickCount,$key)
    $evt.RoutedEvent = $routedEvent; $target.RaiseEvent($evt)
    Check $evt.Handled "Keyboard route $key is unhandled."
}
function Screenshot([string]$name) { Save-WpfClientImage $window (Join-Path $ScreenshotDirectory "$name.png") }
function Fits($element, [string]$message) {
    $point = $element.TranslatePoint([Windows.Point]::new(0,0),$window.Content)
    Check ($point.X -ge -1 -and $point.X+$element.ActualWidth -le $window.Content.ActualWidth+1) $message
}
function Has-Image($node) {
    if ($node -is [Windows.Controls.Image] -and $node.Source) { return $true }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($node); $i++) {
        if (Has-Image ([Windows.Media.VisualTreeHelper]::GetChild($node,$i))) { return $true }
    }
    return $false
}
function With-Viewer([scriptblock]$exercise,[bool]$tapPortrait=$false) {
    $state=@{Ran=$false;Failure=$null}
    $timer=[Windows.Threading.DispatcherTimer]::new(); $timer.Interval=[TimeSpan]::FromMilliseconds(150)
    $timer.add_Tick({
        $timer.Stop(); $child=$window.OwnedWindows | Where-Object {$_.IsVisible} | Select-Object -First 1
        try {
            Check ($child -and $child.GetType().Name -eq 'OriginalArtWindow') 'Original action did not open the photo viewer.'
            $child.ShowInTaskbar=$false; $child.Left=-12000; $child.Top=-2000; $child.UpdateLayout()
            Await { Field $child 'current' } 'Original viewer did not finish loading.'
            & $exercise $child
            Press (Field $child 'back')
        } catch {$state.Failure=$_}
        finally {if($child -and $child.IsVisible){$child.Close()}; $state.Ran=$true}
    }.GetNewClosure())
    $timer.Start()
    try {
        if($tapPortrait){$hero=$window.FindName('Portrait'); PhotoInput $hero $true; PhotoInput $hero $false}else{Press $window.FindName('Zoom')}
        Await {$state.Ran} 'Photo viewer did not return.'
    } finally {$timer.Stop()}
    if($state.Failure){throw $state.Failure}
}
function PhotoInput($picture,[bool]$down) {
    $evt=[Windows.Input.MouseButtonEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,[Environment]::TickCount,'Left')
    $evt.RoutedEvent=if($down){[Windows.Input.Mouse]::PreviewMouseDownEvent}else{[Windows.Input.Mouse]::PreviewMouseUpEvent}
    $picture.RaiseEvent($evt)
}
function SavedHash($item,[string]$expected) {
    $where=Join-Path $scratch 'saved-original.png'; $item.SaveCopy($where)
    Check ((Get-FileHash -Algorithm SHA256 -LiteralPath $where).Hash -ceq $expected) 'Saved original differs from the upstream bytes.'
}
$null = [IO.Directory]::CreateDirectory($ScreenshotDirectory)
$parent=(Get-Item -LiteralPath $ScreenshotDirectory).FullName
$scratch=Join-Path $parent ('navigation-run-'+[Guid]::NewGuid().ToString('N'))
$null=[IO.Directory]::CreateDirectory($scratch)
$static=[Reflection.BindingFlags]'NonPublic,Static'; $cacheField=$assembly.GetType('ArtImages').GetField('cache',$static)
$folderField=$assembly.GetType('Handbook').GetField('buildFolder',$static); $httpField=$assembly.GetType('ArtImages').GetField('http',$static)
$priorCache=$cacheField.GetValue($null); $priorFolder=$folderField.GetValue($null); $priorHttp=$httpField.GetValue($null)
Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public class NavigationOfflineHandler : HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) {
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
'@
$offline=[Net.Http.HttpClient]::new([NavigationOfflineHandler]::new())
$cacheField.SetValue($null,(Join-Path $scratch 'Art')); $folderField.SetValue($null,(Join-Path $scratch 'Loadouts')); $httpField.SetValue($null,$offline)
$book = [Activator]::CreateInstance($assembly.GetType('Handbook'))
$window = Field $book 'window'
$window.ShowActivated = $false; $window.ShowInTaskbar = $false
$window.WindowStartupLocation = 'Manual'; $window.Left = -12000; $window.Top = -2000
$window.Width = 390; $window.Height = 700
try {
    $window.Show(); $window.UpdateLayout(); Pump
    $list=$window.FindName('Results'); $search=$window.FindName('Search'); $tabs=$window.FindName('PageTabs')
    $directory=$window.FindName('DirectoryPane'); $detail=$window.FindName('Scroll'); $phone=$window.FindName('PhoneSections')
    Check ($window.ActualWidth -eq 390 -and $window.ActualHeight -eq 700 -and $phone.IsVisible -and $phone.Items.Count -eq 5) '390x700 mobile directory did not open.'
    Check ($directory.IsVisible -and !$detail.IsVisible -and !$window.FindName('DesktopNavigation').IsVisible -and $list.Items.Count -eq 4941) 'The mobile entry does not show the complete catalog.'
    Await { Has-Image $list.ItemContainerGenerator.ContainerFromIndex(0) } 'First original avatar did not appear.'
    Fits $phone 'Bottom navigation clipped.'; Fits $search 'Search clipped.'
    Screenshot 'directory-390'
    $search.Text='3311'; Await { $list.SelectedItem -and $list.SelectedItem.Id -eq '3311' } 'Search did not select #3311.'
    Check (!$detail.IsVisible) 'Typing opened the first result without a tap.'
    $selected = $list.SelectedItem; $window.UpdateLayout()
    $row=$list.ItemContainerGenerator.ContainerFromItem($selected)
    Check ($row.ActualWidth -gt 290 -and (Has-Image $row) -and $selected.Caption.Contains('3311')) 'Search result lost its full-sized row, avatar or identification.'
    Screenshot 'search-3311-390'; Tap $selected $true; Check (!$detail.IsVisible) 'Scrolling over a search row opened it.'; Tap $selected
    Await { $detail.IsVisible -and $window.FindName('Portrait').Source } 'Tapping the already selected result did not open its original art.'
    Check (!$directory.IsVisible -and !$phone.IsVisible -and $window.FindName('TitleText').Text -ceq $selected.Title) 'Wrong detail opened.'
    Check ($window.FindName('Portrait').Source.PixelWidth -eq 1564 -and $window.FindName('Portrait').Source.PixelHeight -eq 1184) 'The #3311 feature did not use the full-resolution original.'
    Check ($tabs.Items.Count -eq 4 -and $tabs.SelectedIndex -eq 0) 'Pet detail routes are missing.'
    Fits $window.FindName('PrimaryAction') 'Battle action clipped.'; Fits $tabs 'Detail navigation clipped.'
    $window.UpdateLayout(); Screenshot 'pet-3311-390'
    $detail.ScrollToVerticalOffset(38); Pump; $openedAt=$detail.VerticalOffset
    With-Viewer {
        param($child)
        Check ($child.ActualWidth -eq 390 -and $child.ActualHeight -eq 700) 'Viewer did not follow the phone window.'
        $picture=Field $child 'picture'; $canvas=Field $child 'canvas'; $bar=Field $child 'topBar'; $foot=Field $child 'bottomBar'
        Save-WpfClientImage $child (Join-Path $ScreenshotDirectory 'original-3311-390.png')
        SavedHash (Field $child 'current') 'BE5D24632AEF6BB9203C3816E10D24CF02385E6D14AF69BB4772AB8584F7996B'
        $height=$canvas.ActualHeight; PhotoInput $picture $true; PhotoInput $picture $false; $child.UpdateLayout()
        Check (!$bar.IsVisible -and !$foot.IsVisible -and $canvas.ActualHeight -gt $height+50) 'A tap did not hide both bars and expand the picture.'
        PhotoInput $picture $true; PhotoInput $picture $false; $child.UpdateLayout()
        Check ($bar.IsVisible -and $foot.IsVisible) 'Second tap did not restore the controls.'
        Press (Field $child 'native'); $child.UpdateLayout(); Pump
        Check ((Field $child 'nativeSize') -and $canvas.ScrollableWidth -gt 500) '100% did not expose the original pixel area.'
        # Use local WPF coordinates to pan the real ScrollViewer without moving the user's pointer.
        $t=$child.GetType(); $start=[Windows.Point]::new(190,230); $end=[Windows.Point]::new(110,155)
        $t.GetMethod('BeginPointer',$flags).Invoke($child,@($start));$t.GetMethod('MovePointer',$flags).Invoke($child,@($end));$t.GetMethod('EndPointer',$flags).Invoke($child,@($end)); Pump
        Check ($canvas.HorizontalOffset -ge 75 -and $canvas.VerticalOffset -ge 70 -and $bar.IsVisible) 'A drag toggled controls or failed to pan the 100% image.'
        PhotoInput $picture $true
        $wheel=[Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,[Environment]::TickCount,-120)
        $wheel.RoutedEvent=[Windows.Input.Mouse]::PreviewMouseWheelEvent; $picture.RaiseEvent($wheel); PhotoInput $picture $false
        Check $bar.IsVisible 'Scrolling toggled the controls.'
        Press (Field $child 'fit'); Check (!(Field $child 'nativeSize')) 'Fit did not restore the original aspect ratio.'
    } $true
    Pump; Check ($tabs.SelectedIndex -eq 0 -and $list.SelectedItem.Id -eq '3311' -and [Math]::Abs($detail.VerticalOffset-$openedAt) -le 1) 'Returning from the original lost the detail tab or scroll position.'
    $tabs.SelectedIndex=1; $window.UpdateLayout()
    $appearances=$window.FindName('Body').Children[0].Children
    Check ($appearances.Count -gt 1 -and $appearances[1].IsVisible) 'Owned skin choices are missing.'
    $skin = $appearances[1]; Fits $skin 'Owned skin tile clipped.'
    $caption=[Windows.Automation.AutomationProperties]::GetName($skin); Press $skin
    Check ((Field $book 'selectedSkin').name -ceq $caption) 'Selected appearance was not applied to this pet.'
    Await {$window.FindName('ArtFallback').IsVisible -and $window.FindName('ArtFallback').Source -and $window.FindName('ArtStatus').Text.Contains('头像预览')} 'Offline skin did not distinguish its local avatar from full artwork.'
    $tabs.SelectedIndex=3; Await { (Field $book 'editor') -and (Field $book 'editor').IsVisible } 'Loadout editor did not open.'
    $editor=Field $book 'editor'; Check ($editor.Export().PetId -eq 3311) 'Loadout belongs to the wrong pet.'
    Fits $editor 'Loadout editor is wider than the handset.'
    Press $window.FindName('PrimaryAction')
    Await { @($window.OwnedWindows | Where-Object {$_.GetType().Name -eq 'BattleWindow' -and $_.IsVisible}).Count -gt 0 } 'Selected pet did not enter battle.'
    $battle=$window.OwnedWindows | Where-Object {$_.GetType().Name -eq 'BattleWindow'} | Select-Object -First 1
    Check ((Field $battle 'left').Export().PetId -eq 3311 -and $battle.ActualWidth -le 390) 'Battle did not inherit the selected pet and handset width.'
    $battle.Close(); Press $window.FindName('DirectoryBack'); Pump
    Check ($phone.IsVisible -and $directory.IsVisible -and !$detail.IsVisible -and $search.Text -ceq '3311' -and [Object]::ReferenceEquals($selected,$list.SelectedItem)) 'Back lost the active query or selected result.'
    Key $search 'Enter' ([Windows.Input.Keyboard]::KeyDownEvent)
    Check ($detail.IsVisible) 'Search Enter did not open detail.'
    Key $window 'Escape' ([Windows.Input.Keyboard]::PreviewKeyDownEvent)
    Check ($directory.IsVisible -and $search.Text -ceq '3311') 'Escape did not return to the saved query.'
    $phone.SelectedIndex=1; Check ($window.FindName('Section').Text -ceq '皮肤图鉴' -and $list.Items.Count -eq 895) 'Bottom skin navigation failed.'
    $search.Text='1'; Await { $list.SelectedItem -and $list.SelectedItem.Id -eq '1' }; $window.UpdateLayout(); Tap $list.SelectedItem
    Await { $window.FindName('Portrait').Source } 'Bundled #1 skin did not open offline.'
    With-Viewer {param($child) SavedHash (Field $child 'current') '399622E2A7C517E6BEDBEED0887E002A326413D2B665A96B78DE11D055DD6D1F'}
    Check ($detail.IsVisible -and (Field $book 'selectedSkin').id -eq 1) 'Closing a skin original lost the skin detail.'
    Press $window.FindName('DirectoryBack')
    $phone.SelectedIndex=0; Check ($search.Text -ceq '3311' -and $list.SelectedItem.Id -eq '3311') 'Switching back from another directory lost the previous search.'
    $search.Text='布布种子'; Await { $list.SelectedItem -and $list.SelectedItem.Id -eq '1' } 'Name search did not find #1.'
    $window.UpdateLayout(); Tap $list.SelectedItem; Await { $window.FindName('Portrait').Source } 'Bundled #1 original did not load offline.'
    With-Viewer {
        param($child)
        SavedHash (Field $child 'current') '6D2F6E17D043619667F555F22E23034FB30292F111F23DDDA6B309E539691542'
        $variants=Field $child 'variant'; $variants.SelectedIndex=[Array]::IndexOf((Field $child 'kinds'),'alternateBody')
        Await {(Field $child 'current') -and (Field $child 'save').IsEnabled} 'Second artwork source did not load.'
        SavedHash (Field $child 'current') '4A4FD51F080442768C0F3A7C0ABC14A5C40ABEC919758A4FED243FDD7D38F82E'
    }
    Press $window.FindName('DirectoryBack')
    $search.Text='雷'; Await { $list.Items.Count -gt 35 } 'Multi-result name search failed.'
    $later=$list.Items[26]; $list.SelectedItem=$later; $list.ScrollIntoView($later); $window.UpdateLayout(); Pump
    $row=$list.ItemContainerGenerator.ContainerFromItem($later); $vp=[Windows.Media.VisualTreeHelper]::GetParent($row).ScrollOwner; $listAt=$vp.VerticalOffset
    Check ($listAt -gt 0) 'Test did not reach a later search result.'
    Tap $later; Press $window.FindName('DirectoryBack'); Pump
    Check ([Object]::ReferenceEquals($later,$list.SelectedItem) -and [Math]::Abs($vp.VerticalOffset-$listAt) -le 1) 'Returning from a later search result reset the scrolling position.'
    $search.Text='__no_matching_pet__'; Await { $list.Items.Count -eq 0 -and $window.FindName('DirectoryEmpty').IsVisible } 'Empty search state missing.'
    $search.Clear(); Await { $list.Items.Count -eq 4941 } 'Clearing the query did not restore every pet.'
    $window.Width=1210; $window.Height=800; $window.UpdateLayout(); Pump
    Check ($directory.IsVisible -and $detail.IsVisible -and !$phone.IsVisible -and $window.FindName('DesktopNavigation').IsVisible) 'Desktop no longer shows the two-pane directory.'
    Check ([Windows.Controls.Grid]::GetColumn($window.FindName('DetailPane')) -eq 2 -and $window.FindName('InfoWidth').ActualWidth -gt 300) 'Large desktop detail lost its side-by-side layout.'
    $list.SelectedIndex=3; Await { $window.FindName('TitleText').Text -ceq $list.Items[3].Title -and $window.FindName('Portrait').Source } 'Desktop selection did not update its adjacent detail.'
    Screenshot 'directory-1210'
    $window.Width=820; $window.UpdateLayout(); Pump
    Check ($directory.IsVisible -and $detail.IsVisible -and !$phone.IsVisible -and $window.FindName('ListWidth').ActualWidth -eq 212) '820px desktop directory regressed.'
    Write-Output 'PASS: 390x700 search, skins, loadout, battle, photo zoom/pan/tap, original bytes, saved list/detail positions, keyboard, 820px/1210px layout.'
} finally {
    foreach ($child in @($window.OwnedWindows)) { if ($child) { $child.Close() } }
    $window.Close()
    $cacheField.SetValue($null,$priorCache); $folderField.SetValue($null,$priorFolder); $httpField.SetValue($null,$priorHttp); $offline.Dispose()
    $path=Get-Item -LiteralPath $scratch
    if ($path.Parent.FullName -eq $parent -and $path.Name -match '^navigation-run-[0-9a-f]{32}$' -and !($path.Attributes -band [IO.FileAttributes]::ReparsePoint)) {Remove-Item -LiteralPath $path.FullName -Recurse -Force}
}
