param([string]$Exe, [switch]$BuildOnly)
$ErrorActionPreference = 'Stop'
if (!$BuildOnly) {
    if (!$Exe) { throw 'Pass -Exe with the release EXE path, or -BuildOnly.' }
    $release = (Resolve-Path -LiteralPath $Exe).Path
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
Push-Location -LiteralPath (Split-Path -LiteralPath $PSScriptRoot)
try {
    $out = 'evidence\v250\ui'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $test = Join-Path $out 'ReleaseUi250.exe'
    $options = @('/nologo','/codepage:65001','/utf8output','/platform:x64','/target:exe','/optimize+',
        '/r:System.Core.dll','/r:System.Xaml.dll','/r:System.IO.Compression.dll','/r:System.Web.Extensions.dll',
        "/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll")
    & "$framework\csc.exe" "/out:$test" @options 'tools\ReleaseUi250.cs'
    if ($LASTEXITCODE) { throw 'WPF regression test build failed.' }
    if (!$BuildOnly) {
        & $test $release | Tee-Object -FilePath (Join-Path $out 'result.log')
        if ($LASTEXITCODE) { throw "WPF regression test failed ($LASTEXITCODE)." }
    }
} finally {
    Pop-Location
}

