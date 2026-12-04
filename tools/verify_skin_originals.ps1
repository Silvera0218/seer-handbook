param(
    [string]$Exe = (Join-Path $PSScriptRoot '..\dist\SeerHandbook.exe'),
    [string]$ReferenceDirectory,
    [switch]$Live
)
# Run in Windows PowerShell -STA. -Live exercises the release's actual image servers.
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw '请使用 powershell.exe -STA 运行。' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Net.Http
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$storeType = $assembly.GetType('OriginalArtStore',$true)
$instance = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
function Field($object,[string]$name) { return ,$object.GetType().GetField($name,$instance).GetValue($object) }
function Check($ok,[string]$message) { if (-not $ok) { throw $message }; Write-Host "PASS $message" }
function Pump([int]$ms) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({ $timer.Stop(); $frame.Continue=$false }.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Wait-Until([scriptblock]$test,[string]$failure,[int]$seconds=55) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not (& $test)) {
        if ($watch.Elapsed.TotalSeconds -gt $seconds) { throw $failure }
        Pump 40
    }
}
function Click($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Hash([byte[]]$bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

# Only this process uses the fixture handler. Fresh stores must serve a warm cache without any HTTP.
Add-Type -ReferencedAssemblies System.Net.Http -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
public sealed class SkinOriginalFixtureHandler : HttpMessageHandler {
    public readonly Dictionary<string,byte[]> Files = new Dictionary<string,byte[]>();
    public volatile bool Offline;
    public byte[] Replacement;
    public int Requests;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        Interlocked.Increment(ref Requests);
        byte[] bytes = null;
        if (!Offline) {
            string path=request.RequestUri.AbsolutePath;
            foreach (var file in Files)
                if(path.EndsWith(file.Key,StringComparison.Ordinal)) { bytes=Replacement??file.Value; break; }
        }
        var response = new HttpResponseMessage(bytes==null?HttpStatusCode.NotFound:HttpStatusCode.OK);
        if(bytes!=null) response.Content=new ByteArrayContent(bytes);
        return Task.FromResult(response);
    }
}
'@
$cases = @(
    @{ Id=1; Art=1400001; W=1108; H=824; Size=430809; Sha='399622e2a7c517e6bedbeed0887e002a326413d2b665a96b78de11d055dd6d1f' },
    @{ Id=212; Art=1400212; W=1048; H=888; Size=820572; Sha='064465adec8e71d432305beddc757389781e85e2e17cafb9146df079729d90dd' }
)
$handler = [SkinOriginalFixtureHandler]::new()
$client = [Net.Http.HttpClient]::new($handler)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $tempRoot ('seer-skin-qa-'+[guid]::NewGuid().ToString('N'))
$previewDirectory = Join-Path $scratch 'Art'
$originalDirectory = Join-Path $previewDirectory 'Originals'
$null = [IO.Directory]::CreateDirectory((Join-Path $previewDirectory 'body'))
$imageType = $assembly.GetType('ArtImages',$true)
$httpField = $imageType.GetField('http',$static)
$cacheField = $imageType.GetField('cache',$static)
$realClient = $httpField.GetValue($null)
$realCache = $cacheField.GetValue($null)
$window = $null
$token = [Threading.CancellationToken]::None

function Check-Viewer($owner,$sample,$output) {
    $state = @{ Error=$null; Done=$false }
    $liveVariants=$Live -and $sample.Id -eq 212
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(120)
    $timer.add_Tick({
        $timer.Stop()
        $viewer = $owner.OwnedWindows | Select-Object -First 1
        try {
            Check ($viewer -and $viewer.GetType().Name -eq 'OriginalArtWindow') "皮肤 $($sample.Id) 的「查看原图」打开原图窗口"
            Wait-Until { (Field $viewer 'current') -ne $null } '原图窗口未完成加载'
            $current = Field $viewer 'current'
            $picture = Field $viewer 'picture'
            Check ($current.Extension -eq '.png' -and (Field $viewer 'save').IsEnabled) '保存按钮可用，扩展名匹配原文件'
            Click (Field $viewer 'native')
            $scale=[Windows.PresentationSource]::FromVisual($viewer).CompositionTarget.TransformToDevice
            Check ([Math]::Abs($picture.Width*$scale.M11-$sample.W) -lt 0.001 -and
                [Math]::Abs($picture.Height*$scale.M22-$sample.H) -lt 0.001) "100% 显示 $($sample.W) × $($sample.H) 个屏幕像素"
            Click (Field $viewer 'fit')
            Check ([double]::IsNaN($picture.Width) -and $picture.Stretch -eq 'Uniform') '恢复适应窗口'
            $current.SaveCopy($output)
            Check ((Hash ([IO.File]::ReadAllBytes($output))) -eq $sample.Sha) "保存文件与图鉴站原 PNG 的 SHA-256 相同（皮肤 $($sample.Id)）"
            $kinds=Field $viewer 'kinds'
            Check ($kinds[0] -eq 'body' -and $kinds -contains 'half' -and $kinds -contains 'webHead') '查看原图提供立绘、卡面与站方头像'
            if ($liveVariants) {
                $variants=@(
                    @{Kind='half'; W=396; H=704; Ext='.png'; Sha='c23403386a0c5eb02496b0a2cdaf159ee526ea533626ac01bd28c7c6f4c716e1'},
                    @{Kind='webHead'; W=199; H=200; Ext='.webp'; Sha='6aa1a8753d1a51b8568397bfeb2f57b76d0501e7b0529d3457684e93e57bef7d'}
                )
                foreach ($variant in $variants) {
                    (Field $viewer 'variant').SelectedIndex=[Array]::IndexOf($kinds,$variant.Kind)
                    Wait-Until { (Field $viewer 'current') -and $picture.Source.PixelWidth -eq $variant.W } "未载入 $($variant.Kind) 原图"
                    $alternative=Field $viewer 'current'
                    $file=[IO.Path]::ChangeExtension($output,$variant.Kind+$variant.Ext)
                    $alternative.SaveCopy($file)
                    Check ($picture.Source.PixelHeight -eq $variant.H -and $alternative.Extension -eq $variant.Ext -and
                        (Hash ([IO.File]::ReadAllBytes($file))) -eq $variant.Sha) "切换 $($variant.Kind) 后保存的尺寸、格式与源文件 SHA-256 均匹配"
                }
            }
        } catch { $state.Error=$_ }
        finally { if ($viewer) { $viewer.Close() }; $state.Done=$true }
    }.GetNewClosure())
    $timer.Start()
    Click ($owner.FindName('Zoom'))
    Wait-Until { $state.Done } '查看原图按钮未打开可用窗口' 5
    if ($state.Error) { throw $state.Error }
}

try {
    foreach ($sample in $cases) {
        $file = "$($sample.Art).png"
        if ($ReferenceDirectory) {
            $bytes = [IO.File]::ReadAllBytes((Join-Path $ReferenceDirectory $file))
        } else {
            $web = [Net.WebClient]::new()
            try { $bytes = $web.DownloadData("https://img.yuyuqaq.cn/seer-pet/body/$file") }
            finally { $web.Dispose() }
        }
        Check ($bytes.Length -eq $sample.Size -and (Hash $bytes) -eq $sample.Sha) "图鉴站皮肤 $($sample.Id) 参考字节"
        $handler.Files.Add("/body/$file",$bytes)
    }
    if (-not $Live) { $httpField.SetValue($null,$client) }
    $cacheField.SetValue($null,$previewDirectory)
    $book = [Activator]::CreateInstance($assembly.GetType('Handbook',$true))
    $manifest = $book.GetType().GetMethod('Read',$instance).Invoke($book,@('skin-originals.json'))
    $shipped=Field $book 'originals'
    $httpField.SetValue($null,$client)
    $handler.Offline=$true
    $before=$handler.Requests
    foreach ($sample in $cases) {
        $item=$shipped.LoadAsync('body',$sample.Art,$token).GetAwaiter().GetResult()
        $file=Join-Path $scratch "bundled-$($sample.Art).png"
        $item.SaveCopy($file)
        Check ((Hash ([IO.File]::ReadAllBytes($file))) -eq $sample.Sha) "全新离线安装可打开皮肤 $($sample.Id) 的原文件"
    }
    Check ($before -eq $handler.Requests) '随包的两张原图不访问网络或已有磁盘缓存'
    $handler.Offline=$false
    if ($Live) { $httpField.SetValue($null,$realClient) }
    $store = [OriginalArtStore]::new($manifest,$originalDirectory)
    $book.GetType().GetField('originals',$instance).SetValue($book,$store)
    $window = Field $book 'window'
    $window.ShowInTaskbar=$false
    $window.WindowStartupLocation='Manual'
    $window.Left=-12000
    $window.Show()
    $paths = Field (Field $book 'art') 'paths'
    # Valid but small PNG at the exact legacy preview-cache path.
    $preview = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGPgbNr4HwAEEAI8M4clcAAAAABJRU5ErkJggg==')
    foreach ($sample in $cases) {
        $key = $sample.Art.ToString()
        $fingerprint = $imageType.GetMethod('Fingerprint',$static).Invoke($null,@($paths['body'][$key]))
        [IO.File]::WriteAllBytes((Join-Path $previewDirectory "body/$key-$fingerprint.img"),$preview)
        ($window.FindName('Navigation')).SelectedIndex=1
        ($window.FindName('Search')).Text=$sample.Id.ToString()
        Wait-Until { (Field $book 'selectedSkin').id -eq $sample.Id -and
            $null -ne ($window.FindName('Portrait')).Source } "皮肤 $($sample.Id) 详情主图未加载"
        $portrait = ($window.FindName('Portrait')).Source
        Check ($portrait.PixelWidth -eq $sample.W -and $portrait.PixelHeight -eq $sample.H -and
            (Field $book 'selectedArtKind') -eq 'body') "皮肤 $($sample.Id) 主图为 $($sample.W) × $($sample.H)，旧预览缓存未串入"
        Check-Viewer $window $sample (Join-Path $scratch "saved-$key.png")
        Click ($window.FindName('PrimaryAction'))
        Wait-Until { (Field $book 'selectedSkin').id -eq $sample.Id -and
            ($window.FindName('Portrait')).Source.PixelWidth -eq $sample.W } '精灵配套皮肤未加载原图'
        Check (($window.FindName('PageTabs')).SelectedIndex -eq 1 -and
            ($window.FindName('Portrait')).Source.PixelHeight -eq $sample.H) "所属精灵保留所选皮肤 $($sample.Id) 的原图"
    }
    $window.Close()
    $window=$null
    Pump 250
    $httpField.SetValue($null,$client)
    $handler.Offline=$true
    $fresh=[OriginalArtStore]::new($manifest,$originalDirectory)
    $count=$handler.Requests
    foreach ($sample in $cases) {
        $result=$fresh.LoadAsync('body',$sample.Art,$token).GetAwaiter().GetResult()
        $path=Join-Path $scratch "offline-$($sample.Art).png"
        $result.SaveCopy($path)
        Check ((Hash ([IO.File]::ReadAllBytes($path))) -eq $sample.Sha) "重新打开后可离线保存皮肤 $($sample.Id)"
    }
    Check ($count -eq $handler.Requests) '读取原图磁盘缓存期间发出零次 HTTP 请求'
    $handler.Offline=$false
    $badDirectory=Join-Path $scratch 'damaged-cache'
    $null=[IO.Directory]::CreateDirectory($badDirectory)
    $entry=(Field $fresh 'index').files['body']['1400001']
    [IO.File]::WriteAllBytes((Join-Path $badDirectory ($entry.blob+'.png')),$preview)
    $handler.Replacement=[Text.Encoding]::UTF8.GetBytes('<html>temporarily unavailable</html>')
    $bad=[OriginalArtStore]::new($manifest,$badDirectory)
    $rejected=$false
    try { $null=$bad.LoadAsync('body',1400001,$token).GetAwaiter().GetResult() }
    catch { if ($_.Exception.GetBaseException() -is [IO.IOException]) { $rejected=$true } else {throw} }
    Check $rejected '拒绝被缩略图覆盖的缓存及返回 HTTP 200 的 HTML'
    $handler.Replacement=$null
    $repaired=$bad.LoadAsync('body',1400001,$token).GetAwaiter().GetResult()
    $repairFile=Join-Path $scratch 'recovered.png'
    $repaired.SaveCopy($repairFile)
    Check ((Hash ([IO.File]::ReadAllBytes($repairFile))) -eq $cases[0].Sha) '重试后重新取得并保存正确的原 PNG'
} finally {
    if ($window) { $window.Close() }
    $httpField.SetValue($null,$realClient)
    $cacheField.SetValue($null,$realCache)
    $client.Dispose()
    $resolvedScratch=[IO.Path]::GetFullPath($scratch)
    if ([IO.Path]::GetDirectoryName($resolvedScratch).TrimEnd('\') -eq $tempRoot.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolvedScratch) -match '^seer-skin-qa-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
    }
}
