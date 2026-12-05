param([string]$Python="python",[string]$OutputDirectory="dist")
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
    & $Python -X utf8 tools/build_catalog.py
    if ($LASTEXITCODE) { throw "Catalogue build failed" }
    $framework = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
    $references = @("PresentationFramework","PresentationCore","WindowsBase") | ForEach-Object { "/reference:$framework/WPF/$_.dll" }
    $folder = New-Item -ItemType Directory -Path $OutputDirectory -Force
    $executable = Join-Path $folder.FullName "SeerHandbook.exe"
    $sources = Get-ChildItem src -Filter "*.cs" | ForEach-Object { $_.FullName }
    & "$framework/csc.exe" /nologo /codepage:65001 /target:winexe /win32icon:assets\handbook.ico /optimize+ "/out:$executable" @references /reference:System.Xaml.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /resource:src\Main.xaml,Main.xaml /resource:src\Controls.xaml,Controls.xaml /resource:src\BattleHud.xaml,BattleHud.xaml /resource:build\catalog.zip,catalog.zip @sources
    if ($LASTEXITCODE) { throw "Windows build failed" }
} finally { Pop-Location }
