param([string]$Python="python")
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
    & $Python -X utf8 tools/build_catalog.py
    if ($LASTEXITCODE) { throw "Catalogue build failed" }
    $framework = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
    $references = @("PresentationFramework","PresentationCore","WindowsBase") | ForEach-Object { "/reference:$framework/WPF/$_.dll" }
    New-Item -ItemType Directory -Force dist | Out-Null
    & "$framework/csc.exe" /nologo /target:winexe /optimize+ /out:dist\SeerHandbook.exe @references /reference:System.Xaml.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /resource:src\Main.xaml,Main.xaml /resource:build\catalog.zip,catalog.zip src\Handbook.cs
    if ($LASTEXITCODE) { throw "Windows build failed" }
} finally { Pop-Location }

