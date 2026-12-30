param([string]$Release = '..\research-loader\Release.zip')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$releaseFile = (Resolve-Path -LiteralPath $Release).Path
if ((Get-FileHash -LiteralPath $releaseFile).Hash -ne '68a7018c142443a0ccbd925315742c09ea6f1ede709b333e96f5bffb3aab2da3') {throw 'A verified Release.zip from 1.32.0 is required'}
$temp=[IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot ('core-build-'+[Guid]::NewGuid().ToString('N')))).FullName
# Extract only the supported library, x64 loader, redistribution notices and runtime dependencies.
$names=@(
'LICENSE.txt','IoC.dll','AnyOf.dll','Reloaded.Mod.Launcher.Lib.dll','Reloaded.Mod.Loader.IO.dll',
'Reloaded.Mod.Loader.Server.dll','Reloaded.Memory.dll','Reloaded.Mod.Interfaces.dll','McMaster.NETCore.Plugins.dll',
'Mapster.dll','Mapster.Core.dll','LiteNetLib.dll','MessagePack.dll','MessagePack.Annotations.dll',
'Microsoft.NET.StringTools.dll','System.Text.Json.dll','System.Text.Encodings.Web.dll','System.IO.Pipelines.dll',
'System.Management.dll','System.CodeDom.dll','DeepCloner.dll','Standart.Hash.xxHash.dll',
'dll_syringe.Net.Sys.dll','runtimes/win-x64/native/dll_syringe.dll')
$zip = [IO.Compression.ZipFile]::OpenRead($releaseFile)
try {
    foreach ($item in $zip.Entries){
        $rel=$item.FullName.Replace('\','/')
        if (!$item.Name){continue}
        if ($rel -eq 'Reloaded-II.runtimeconfig.json') {$rel='FeMC.Host.runtimeconfig.json'}
        elseif ($rel -notin $names -and $rel -notlike 'Loader/X64/*' -and $rel -notlike 'Reloaded.Messaging*.dll') {continue}
        if ($rel -eq 'runtimes/win-x64/native/dll_syringe.dll') {$rel=$item.Name}
        if ($rel -match '\.exe$|^Reloaded-II[.]|\.\.') {throw "Unexpected file in core $rel"}
        $dest=Join-Path $temp $rel
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))|Out-Null
        [IO.Compression.ZipFileExtensions]::ExtractToFile($item,$dest)
    }
}finally{$zip.Dispose()}

# Use PowerShell 7's Roslyn with .NET 9 references. No SDK is required.
$net=Get-ChildItem -LiteralPath "$env:ProgramFiles\dotnet\shared\Microsoft.NETCore.App" -Directory | Where-Object Name -like '9.0.*' | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
if(!$net){throw 'Requires .NET 9 x64 runtime'}
$assemblyNames=@('System.Private.CoreLib','System.Runtime','System.Console','System.Linq','System.Collections','System.Threading','System.ComponentModel.ObjectModel','System.ObjectModel','System.Runtime.Extensions')
$paths=@(foreach($n in $assemblyNames){$p=Join-Path $net.FullName ($n+'.dll');if (Test-Path -LiteralPath $p){$p}})
$paths+=@(foreach($n in 'Reloaded.Mod.Launcher.Lib','Reloaded.Mod.Loader.IO','Reloaded.Mod.Interfaces','IoC'){ Join-Path $temp ($n+'.dll') })
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($p in $paths){[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)})
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot\Host.cs"))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithDeterministic($true)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('FeMC.Host',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$options)
$stream=[IO.File]::Create((Join-Path $temp 'FeMC.Host.dll'))
try{$result=$comp.Emit($stream)}finally{$stream.Dispose()}
if(!$result.Success){$result.Diagnostics | ForEach-Object ToString; throw 'Host compile failed'}

$items = @(Get-ChildItem -LiteralPath $temp -Recurse -File | Sort-Object FullName | ForEach-Object {
  [ordered]@{path=[IO.Path]::GetRelativePath($temp,$_.FullName).Replace('\','/'); sha256=(Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()}
})
$items | ConvertTo-Json | Set-Content -Encoding utf8 CoreFiles.json
$archive=Join-Path $PSScriptRoot 'Core.zip'
$staged=$temp+'.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($temp,$staged,[IO.Compression.CompressionLevel]::Optimal,$false)
[IO.File]::Copy($staged,$archive,$true)
Remove-Item -LiteralPath $staged
if([IO.Path]::GetDirectoryName($temp) -eq $PSScriptRoot -and [IO.Path]::GetFileName($temp) -match '^core-build-[a-f0-9]{32}$'){Remove-Item -LiteralPath $temp -Recurse}
Get-Item -LiteralPath $archive | Format-List FullName,Length
