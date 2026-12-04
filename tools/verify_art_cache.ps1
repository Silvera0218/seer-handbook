param([string]$Exe = (Join-Path $PSScriptRoot '../dist/SeerHandbook.exe'))
# Windows PowerShell -STA. No real network, desktop input, or user cache is used.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw '请使用 Windows PowerShell -STA。' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Web.Extensions,System.Net.Http,System.IO.Compression
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$instance = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
function Field($obj, [string]$name) { return ,$obj.GetType().GetField($name,$instance).GetValue($obj) }
function Usage($store) { return $store.GetType().GetMethod('Usage',$instance).Invoke($store,@()) }
function Check($condition, [string]$label) { if (!$condition) { throw $label }; Write-Host "PASS $label" }
function Pump([int]$ms) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({ $timer.Stop(); $frame.Continue=$false }.GetNewClosure())
    $timer.Start(); [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Await([scriptblock]$condition, [string]$message) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $condition)) { if ($watch.Elapsed.TotalSeconds -gt 20) { throw $message }; Pump 25 }
}
function Click($button) {
    if (!$button.IsEnabled) { throw "按钮被禁用：$($button.Content)" }
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Complete($task) {
    Await { $task.IsCompleted } '缓存任务未完成。'
    return ,$task.GetAwaiter().GetResult()
}
function Blob([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA1]::Create()
    $header = [Text.Encoding]::ASCII.GetBytes("blob $($bytes.Length)" + [char]0)
    try { return [BitConverter]::ToString($sha.ComputeHash([byte[]]($header+$bytes))).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function DisplaySize([long]$bytes) {
    if ($bytes -lt 1024) { return "$($bytes.ToString('N0')) B" }
    return ($bytes / 1024).ToString('0.#') + ' KB'
}
function UpdateManager([bool]$clear, [bool]$original) {
    # The production buttons use a native Yes/No message box. Run the same post-confirmation
    # handler offscreen, so the regression never opens a Windows system dialog.
    $task = $manager.GetType().GetMethod('Update',$instance).Invoke($manager,[object[]]@($clear,$original))
    $null = Complete $task
}
function CheckDisk($store, [int]$files, [long]$size, [string]$label) {
    $metrics = Usage $store
    Check ((Field $metrics 'Files') -eq $files -and (Field $metrics 'Bytes') -eq $size) $label
}

Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public sealed class HandbookCacheFixture : HttpMessageHandler {
    public readonly Dictionary<string,byte[]> Files = new Dictionary<string,byte[]>();
    public readonly TaskCompletionSource<bool> Release = new TaskCompletionSource<bool>();
    public int Calls;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) {
        byte[] bytes;
        if (request.RequestUri.Host != "cache-qa.invalid" || !Files.TryGetValue(request.RequestUri.AbsolutePath,out bytes))
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        Interlocked.Increment(ref Calls);
        await Release.Task.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
    }
}
'@
$httpField = $assembly.GetType('ArtImages').GetField('http',$static)
$cacheField = $assembly.GetType('ArtImages').GetField('cache',$static)
$configField = $assembly.GetType('Handbook').GetField('buildFolder',$static)
$oldClient = $httpField.GetValue($null); $oldCache = $cacheField.GetValue($null); $oldConfig = $configField.GetValue($null)
$handler = [HandbookCacheFixture]::new(); $client = [Net.Http.HttpClient]::new($handler)
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$scratch = Join-Path $temp ('seer-cache-qa-' + [Guid]::NewGuid().ToString('N'))
$root = Join-Path $scratch 'isolated-art'; $orig = Join-Path $root 'Originals'
$window = $manager = $junction = $null
try {
    $null = [IO.Directory]::CreateDirectory($scratch)
    $httpField.SetValue($null,$client)
    $cacheField.SetValue($null,(Join-Path $scratch 'startup-art'))
    $config = Join-Path $scratch 'Loadouts'
    $configField.SetValue($null,$config)
    $book = [Activator]::CreateInstance($assembly.GetType('Handbook'))
    $window = Field $book 'window'
    $window.ShowInTaskbar=$false; $window.ShowActivated=$false; $window.WindowStartupLocation='Manual'
    $window.Width=1210; $window.Height=820; $window.Left=-12000; $window.Top=-2000
    $window.Show(); $window.FindName('Navigation').SelectedIndex=4
    # A live reference list starts requesting skill thumbnails while its rows are
    # being realized. Keep its list empty before substituting the controlled stores.
    $window.FindName('Search').Text='cache-qa-empty-list-01'
    Await { $window.FindName('Results').Items.Count -eq 0 } '缓存测试的目录仍有在载入的条目。'
    $window.UpdateLayout()
    $read = $book.GetType().GetMethod('Embedded',$instance).CreateDelegate([Func[string,byte[]]],$book)
    $petBytes = $read.Invoke('type/21.png'); $skinBytes = $read.Invoke('type/3.png')
    $petHash = Blob $petBytes; $skinHash = Blob $skinBytes
    $handler.Files.Add('/preview.png',$skinBytes); $handler.Files.Add('/pet.png',$petBytes); $handler.Files.Add('/skin.png',$skinBytes)
    $fixture = @{ version=1; commit=('a'*40); files=@{ body=@{
        '650001'=@{path='pet.png'; blob=$petHash; github='https://cache-qa.invalid/pet.png'}
        '1650001'=@{path='skin.png'; blob=$skinHash; github='https://cache-qa.invalid/skin.png'} } } } | ConvertTo-Json -Depth 6 -Compress
    $cacheField.SetValue($null,$root)
    $art = [ArtImages]::new($read,'{"version":1,"images":{"body":{"650001":"https://cache-qa.invalid/preview.png"}}}')
    $originals = [OriginalArtStore]::new($fixture,$orig)
    # The normal launcher resolves these stores at click time. Startup thumbnail downloads use
    # separate stores even if their continuations finish during this test.
    $book.GetType().GetField('art',$instance).SetValue($book,$art)
    $book.GetType().GetField('originals',$instance).SetValue($book,$originals)

    $entry = $window.FindName('ArtCache')
    $point = $entry.TranslatePoint([Windows.Point]::new(0,0),$window.Content)
    Check ($entry.IsVisible -and $entry.Content -eq '图片缓存' -and $point.X -lt $window.ActualWidth/3 -and $point.Y -gt $window.ActualHeight/2) '主窗口左下角提供图片缓存入口'
    Click $entry
    $manager = $window.OwnedWindows | Where-Object { $_.GetType().Name -eq 'CacheWindow' } | Select-Object -First 1
    Check ($manager -and $manager.IsVisible) '点击入口打开缓存管理窗口'
    $manager.ShowInTaskbar=$false; $manager.Left=-12000; $manager.Top=-2000
    $previewInfo=Field $manager 'previewInfo'; $originalInfo=Field $manager 'originalInfo'
    Await { $previewInfo.Text.Contains('0 个文件') -and $originalInfo.Text.Contains('0 个文件') } '空缓存统计未就绪。'
    $label=[Windows.Automation.AutomationProperties]::GetName((Field $manager 'clearOriginals'))
    Check ($label.Contains('精灵') -and $label.Contains('皮肤')) '原图清理入口明确涵盖精灵和皮肤'

    $token = [Threading.CancellationToken]::None; $picture = [Windows.Controls.Image]::new()
    $icon = $art.TypeIcon(21)
    $oldPreview = $art.Show('body',650001,$picture,$null,$token,$false)
    $oldPet = $originals.LoadAsync('body',650001,$token); $oldSkin = $originals.LoadAsync('body',1650001,$token)
    Await { $handler.Calls -eq 3 } '预览和本体、皮肤原图未进入受控下载。'
    Click (Field $manager 'refresh')
    Await { $previewInfo.Text.Contains('正在读取 1 张') -and $originalInfo.Text.Contains('正在读取 2 张') } '在途请求数不符。'
    UpdateManager $true $false; UpdateManager $true $true
    $handler.Release.SetResult($true)
    $null=Complete $oldPreview; $oldPetImage=Complete $oldPet; $oldSkinImage=Complete $oldSkin
    Check ($picture.Source -and $oldPetImage.Bitmap -and $oldSkinImage.Bitmap) '已打开的图片可在清理后完成显示'
    CheckDisk $art 0 0 '旧预览请求未重新写入清空的磁盘'
    CheckDisk $originals 0 0 '旧本体及皮肤原图请求均未回写'
    Check ((Field (Usage $art) 'MemoryImages') -eq 0 -and ![object]::ReferenceEquals($icon,$art.TypeIcon(21))) '清理释放图标内存，迟到的预览不会重新占用内存'

    $null=Complete ($art.Show('body',650001,$picture,$null,$token,$false))
    $pet=Complete ($originals.LoadAsync('body',650001,$token)); $skin=Complete ($originals.LoadAsync('body',1650001,$token))
    $origBytes=$petBytes.Length+$skinBytes.Length
    Check ($handler.Calls -eq 6) '清理后新请求正常重新下载三个文件'
    CheckDisk $art 1 $skinBytes.Length '预览单独统计文件数及字节'
    CheckDisk $originals 2 $origBytes '本体与皮肤原图均计入原图库，大小相加准确'
    UpdateManager $false $false
    Check ($previewInfo.Text.Contains('1 个文件 · '+(DisplaySize $skinBytes.Length)) -and
        $originalInfo.Text.Contains('2 个文件 · '+(DisplaySize $origBytes))) '窗口的文件数和容量与实际缓存字节一致'

    $null=[IO.Directory]::CreateDirectory($config)
    $configFile=Join-Path $config '650001.json'; [IO.File]::WriteAllText($configFile,'{"PetId":650001,"Level":100}')
    $export=Join-Path $scratch '我保存的原图.png'; $pet.SaveCopy($export)
    $notes=Join-Path $orig '我导出的皮肤.png'; $skin.SaveCopy($notes)
    $nested=Join-Path $root 'body/other'; $null=[IO.Directory]::CreateDirectory($nested)
    $nestedFile=Join-Path $nested '650001-0123456789ABCDEF.img'; [IO.File]::WriteAllBytes($nestedFile,[byte[]]@(1,2))
    UpdateManager $true $false
    Check ((Field $manager 'status').Text.Contains('移除 1 个文件') -and (Field (Usage $art) 'MemoryImages') -eq 0) '清预览后报告实际移除数并释放内存'
    CheckDisk $originals 2 $origBytes '清预览保留两份原图'
    $null=Complete ($art.Show('body',650001,$picture,$null,$token,$false))
    $locked=[IO.File]::Open((Join-Path $orig ($petHash+'.png')),'Open','Read','None')
    try {
        UpdateManager $true $true
        Check ((Field $manager 'status').Text.Contains('1 项未能处理') -and (Field (Usage $originals) 'Files') -eq 1) '锁定的一份原图被保留并报告，另一份照常清理'
    } finally { $locked.Dispose() }
    UpdateManager $true $true
    CheckDisk $originals 0 0 '原图解锁后可以清空'
    CheckDisk $art 1 $skinBytes.Length '清原图保留预览'
    Check ((Blob ([IO.File]::ReadAllBytes($export))) -eq $petHash -and (Blob ([IO.File]::ReadAllBytes($notes))) -eq $skinHash -and
        (Test-Path -LiteralPath $nestedFile) -and [IO.File]::ReadAllText($configFile).Contains('650001')) '已导出图片、非缓存文件、嵌套文件和精灵配装保留'
    $suffix='.'+[Guid]::NewGuid().ToString('N')+'.tmp'
    $partial=Join-Path $orig ($petHash+'.png'+$suffix); $unmanaged=Join-Path $orig ('我的导出.png'+$suffix)
    [IO.File]::WriteAllBytes($partial,[byte[]]@(3,4)); [IO.File]::WriteAllBytes($unmanaged,[byte[]]@(7))
    UpdateManager $true $true
    Check (!(Test-Path -LiteralPath $partial) -and (Test-Path -LiteralPath $unmanaged)) '未完成的缓存写入可回收，同后缀的用户文件保留'

    $target=Join-Path $scratch 'outside-cache'; $null=[IO.Directory]::CreateDirectory($target)
    $sentinel=Join-Path $target '4-0123456789ABCDEF.img'; [IO.File]::WriteAllBytes($sentinel,[byte[]]@(9))
    $junction=Join-Path $root 'cloth'; $null=New-Item -ItemType Junction -Path $junction -Target $target
    UpdateManager $true $false
    Check ((Test-Path -LiteralPath $sentinel) -and (Field $manager 'status').Text.Contains('链接')) '目录联接不会把清理扩展到缓存目录之外'
    Write-Host ("已验证 EXE SHA-256 " + (Get-FileHash -LiteralPath $assembly.Location -Algorithm SHA256).Hash)
} finally {
    $null=$handler.Release.TrySetResult($true)
    if ($manager -and $manager.IsVisible) { $manager.Close() }; if ($window) { $window.Close() }
    $httpField.SetValue($null,$oldClient); $cacheField.SetValue($null,$oldCache); $configField.SetValue($null,$oldConfig)
    $client.Dispose()
    $full=[IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($full) -eq $temp -and [IO.Path]::GetFileName($full) -match '^seer-cache-qa-[0-9a-f]{32}$' -and [IO.Directory]::Exists($full)) {
        if ($junction -and [IO.Directory]::Exists($junction) -and
            (([IO.File]::GetAttributes($junction) -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
            [IO.Directory]::Delete($junction,$false)
        }
        Remove-Item -LiteralPath $full -Recurse -Force
    }
}
