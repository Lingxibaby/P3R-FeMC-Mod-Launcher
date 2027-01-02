param([Parameter(Mandatory=$true)][string]$Release)
$ErrorActionPreference='Stop'
$official=(Resolve-Path -LiteralPath $Release).Path
if((Get-FileHash -LiteralPath $official -Algorithm SHA256).Hash -ne '2f285607c44b7e7b05bdaf4e6799ff95b26358ea8e5492b428b59e23e81546c4'){
    throw 'Expected the official Reloaded-II 1.32.1 Release.zip'
}
$project=Split-Path -Parent $PSScriptRoot
$original=[IO.Compression.ZipFile]::OpenRead((Join-Path $project 'Core.zip'))
$source=[IO.Compression.ZipFile]::OpenRead($official)
$out=Join-Path $project 'Core-1.32.1.zip'
$temp=$out+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
$target=[IO.Compression.ZipFile]::Open($temp,[IO.Compression.ZipArchiveMode]::Create)
try{
    $manifest=Get-Content -LiteralPath (Join-Path $project 'CoreFiles.json') -Raw -Encoding UTF8|ConvertFrom-Json
    $records=foreach($row in $manifest){
        $name=$row.path
        if($name -match '\\|:|\.\.|^/|\.exe$'){throw "Unexpected component $name"}
        $entry=switch($name){
            'FeMC.Host.dll' {$original.GetEntry($name)}
            'FeMC.Host.runtimeconfig.json' {$source.GetEntry('Reloaded-II.runtimeconfig.json')}
            'dll_syringe.dll' {$source.GetEntry('runtimes/win-x64/native/dll_syringe.dll')}
            default {$source.GetEntry($name)}
        }
        if(!$entry){throw "Missing component $name"}
        $stream=$entry.Open()
        try{$digest=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant()}finally{$stream.Dispose()}
        if($name -eq 'FeMC.Host.dll' -and $digest -ne $row.sha256){throw 'Host hash mismatch'}
        $file=$target.CreateEntry($name,[IO.Compression.CompressionLevel]::Optimal)
        $file.LastWriteTime=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        $stream=$entry.Open()
        $dest=$file.Open()
        try{$stream.CopyTo($dest)}finally{$stream.Dispose();$dest.Dispose()}
        [ordered]@{path=$name;sha256=$digest}
    }
}finally{$target.Dispose();$source.Dispose();$original.Dispose()}
[IO.File]::Move($temp,$out,$true)
$records|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $project 'CoreFiles-1.32.1.json') -Encoding utf8
Get-Item -LiteralPath $out|Select-Object Name,Length
