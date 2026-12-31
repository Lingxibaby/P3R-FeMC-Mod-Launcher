# Builds the restyled launcher. Uses Build.ps1 unchanged, then copies the offline payload from the original EXE.
param([string]$OriginalExe)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
Add-Type -AssemblyName PresentationFramework, System.Windows.Forms

Write-Host '[1/3] 检查界面文件 ...'
$stream = [IO.File]::OpenRead((Join-Path $PSScriptRoot 'Main.xaml'))
try { [void][Windows.Markup.XamlReader]::Load($stream) } finally { $stream.Dispose() }

if (!$OriginalExe) {
    $dlg = New-Object Windows.Forms.OpenFileDialog
    $dlg.Title = '选择原版启动器 EXE（取消则生成联网版）'
    $dlg.Filter = 'EXE|*.exe'
    if ($dlg.ShowDialog() -eq 'OK') { $OriginalExe = $dlg.FileName }
}

Write-Host '[2/3] 编译 ...'
& (Join-Path $PSScriptRoot 'Build.ps1') -Online -OutputDir 'out-ui'
$out = Join-Path $PSScriptRoot 'out-ui\哈姆子mod启动器.exe'

if ($OriginalExe) {
    Write-Host '[3/3] 从原版复制内置资源 ...'
    $deps = Get-Content -LiteralPath 'deps.json' -Encoding UTF8 -Raw | ConvertFrom-Json
    [long]$length = 884564519 + 8
    foreach ($d in $deps) { $length += [long]$d.size }
    $src = [IO.File]::OpenRead($OriginalExe)
    try {
        $marker = New-Object byte[] 8
        if ($src.Length -lt $length) { throw '这个 EXE 不含内置资源，请选择完整的原版启动器。' }
        [void]$src.Seek(-8, 'End'); [void]$src.Read($marker, 0, 8)
        if ([Text.Encoding]::ASCII.GetString($marker) -ne 'FEMCPK02') { throw '这个 EXE 不含内置资源，请选择完整的原版启动器。' }
        [void]$src.Seek(-$length, 'End')
        $dst = [IO.File]::Open($out, [IO.FileMode]::Append)
        try { $src.CopyTo($dst) } finally { $dst.Dispose() }
    } finally { $src.Dispose() }
} else {
    Write-Host '[3/3] 未选择原版 EXE：生成的是联网版，首次启动会下载 MOD。'
}
Write-Host "完成：$out"
