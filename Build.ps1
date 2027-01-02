param([string]$Mod,[string]$Deps,[string]$OutputDir='out',[switch]$Test,[switch]$Preview,[switch]$Online)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$framework\WPF"
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$output = (Resolve-Path -LiteralPath $OutputDir).Path
$file = Join-Path $output '哈姆子mod启动器.exe'
$params = @('/nologo','/utf8output','/codepage:65001','/platform:x64','/optimize+', '/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/resource:mod-options.json,mod-settings', '/r:System.Xaml.dll', '/r:System.Core.dll',
"/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll",
'/r:System.IO.Compression.dll','/resource:Core.zip,engine','/resource:Core-1.32.1.zip,core-patch','/resource:CoreFiles-1.32.1.json,patch-list','/resource:CoreFiles.json,engine-list','/resource:7za.exe,7za','/resource:7-Zip-License.txt,license','/resource:deps.json,dependencies','/resource:Credits.txt,credits','/resource:hero.png,hero',
'/resource:UI.i18n.json,ui-i18n','/resource:Options.i18n.json,options-i18n',
'/resource:Panels.i18n.json,panels-i18n','/resource:Backend.i18n.json,backend-i18n')
if($Test){
    $file = Join-Path $output 'LauncherTest.exe'
    $params += '/target:exe','/main:Femc.Tests','/define:TEST','Tests.cs','UpdateTests.cs','OptionTests.cs','LocationTests.cs'
}else{
    $params += '/target:winexe','/main:Femc.Program','/win32icon:icon.ico','/win32manifest:app.manifest','/resource:Main.xaml,layout','/resource:icon.ico,icon','UI.cs','LanguageView.cs','LocationView.cs','UpdateView.cs','ModOptions.cs','Gallery.cs','/resource:Portraits.zip,portraits'
}
if($Preview){$params+="/define:PREVIEW"}
& "$framework\csc.exe" "/out:$file" @params 'I18n.cs' 'Packages.cs' 'Updates.cs' 'ModSettings.cs' 'Installer.cs' 'CoreUpdate.cs' 'Runtimes.cs' 'Game.cs' 'SteamLocator.cs'
if ($LASTEXITCODE) {throw 'Compilation failed'}
if(!$Online) {
    function Add-VerifiedPayload([string]$Path,[string]$Sha) {
        $inputFile=[IO.File]::OpenRead((Resolve-Path -LiteralPath $Path).Path)
        try {
            $hash=[Security.Cryptography.SHA256]::Create()
            try {$digest=[BitConverter]::ToString($hash.ComputeHash($inputFile)).Replace('-','')} finally {$hash.Dispose()}
            if ($digest -ne $Sha){ throw "Incorrect SHA256 for $Path" }
            $inputFile.Position=0
            $inputFile.CopyTo($outputFile)
        }finally {$inputFile.Dispose()}
    }
    $outputFile=[IO.File]::Open($file,[IO.FileMode]::Append)
    try{
        foreach($entry in (Get-Content -LiteralPath 'deps.json' -Encoding UTF8 -Raw | ConvertFrom-Json)) {
            Add-VerifiedPayload (Join-Path $Deps ($entry.id+'.7z')) $entry.sha256
        }
        Add-VerifiedPayload $Mod '40e3db52cbe284d105513b5e3918ab19f3e73bae3f3f33dc073c61da20fde24b'
        $outputFile.Write([Text.Encoding]::ASCII.GetBytes('FEMCPK02'),0,8)
    }finally{$outputFile.Dispose()}
}
Get-Item -LiteralPath $file | Format-List FullName,Length




