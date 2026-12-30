param(
    [string]$Current=(Join-Path $env:LOCALAPPDATA 'FeMCLauncher\R2\Mods\p3rpc.femc\2d'),
    [string]$Earlier=(Join-Path $env:LOCALAPPDATA 'FeMCLauncher\Previous\2d'),
    [string]$Work=(Join-Path $PSScriptRoot '..\evidence\v23'),
    [string]$Output=(Join-Path $PSScriptRoot '..\Portraits.zip')
)
$ErrorActionPreference='Stop'
$lib=(Resolve-Path -LiteralPath "$Work\codec\lib\net10.0\AssetRipper.TextureDecoder.dll").Path
if(!('SourceTexture' -as [type])){
    $null=[Reflection.Assembly]::LoadFrom($lib)
    Add-Type -Path "$PSScriptRoot\ReadTexture23.cs" -ReferencedAssemblies $lib,System.Text.RegularExpressions
}
$map=Get-Content -LiteralPath "$Work\audit\map.json" -Encoding utf8 -Raw|ConvertFrom-Json
$root=Join-Path $Work 'tiles'
New-Item -ItemType Directory -Force -Path $root|Out-Null
$manifest=[Collections.Generic.List[string]]::new()
function Write-MenuTile([Drawing.Image]$image,[Drawing.Rectangle]$rect,[string]$name){
    if($rect.Width -le 0 -or $rect.Height -le 0){throw "Empty $name"}
    foreach($scale in @('large','small')){
        $max=if($scale -eq 'large'){760}else{188}
        $ratio=[Math]::Min(1.0,$max/[Math]::Max($rect.Width,$rect.Height))
        $width=[Math]::Max(1,[int]($rect.Width*$ratio));$height=[Math]::Max(1,[int]($rect.Height*$ratio))
        $bitmap=[Drawing.Bitmap]::new($width,$height,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g=[Drawing.Graphics]::FromImage($bitmap)
        try{
            $g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.DrawImage($image,[Drawing.Rectangle]::new(0,0,$width,$height),$rect,[Drawing.GraphicsUnit]::Pixel)
            $id=$name+".$scale.png"
            $bitmap.Save((Join-Path $root $id),[Drawing.Imaging.ImageFormat]::Png)
            $manifest.Add($id)
        }finally{$g.Dispose();$bitmap.Dispose()}
    }
}
foreach($item in $map){
    $old=$item.version -eq '2.7.0'
    if($old -and ($item.key -ne 'BustupTrue' -or $item.value -ne 'Kaia')){continue}
    $parent=if($old){$Earlier}else{$Current}
    $name=$item.key+'.'+$item.value
    if($old){$name+='.270'}
    if($name -notmatch '^[A-Za-z0-9_.-]+$'){throw $name}
    if($item.key -eq 'KyotoEventTrue'){
        foreach($frame in @('270','240')){
            $view=[Drawing.Image]::FromFile((Resolve-Path -LiteralPath "$Work\kyoto\$($item.value)-$frame.png").Path)
            try{Write-MenuTile $view ([Drawing.Rectangle]::new(0,0,$view.Width,$view.Height)) ($name+$(if($frame -eq '240'){'.alt'}else{''}))}finally{$view.Dispose()}
        }
        continue
    }
    $variants=if($item.key -eq 'AOATrue'){@(2,0)}elseif($item.key -eq 'PartyPanelTrue'){@(2)}else{@(0)}
    foreach($index in $variants){
        $path=Join-Path $parent $item.files[$index]
        $texture=[SourceTexture]::new($path)
        if($item.key -in @('BustupTrue','CustomBustups')){
            $isCustom=$item.key -eq 'CustomBustups'
            foreach($kind in 'E1','M1'){
                $sprite=Get-ChildItem -LiteralPath ([IO.Path]::GetDirectoryName($path)) -File -Filter "*_F00_*_$kind.uasset"|Select-Object -First 1
                if($sprite){
                    $x=if($isCustom){718}else{668}
                    $y=if($isCustom){1058}else{1072}
                    if($kind -eq 'M1'){$y+=238}
                    $texture.PortraitLayer($sprite.FullName,$x,$y)
                }
            }
            $texture.PortraitOpacity()
        }
        $image=[Drawing.Bitmap]::new($texture.Width,$texture.Height,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try{
            $mem=$image.LockBits([Drawing.Rectangle]::new(0,0,$image.Width,$image.Height),[Drawing.Imaging.ImageLockMode]::WriteOnly,$image.PixelFormat)
            [Runtime.InteropServices.Marshal]::Copy($texture.Bgra,0,$mem.Scan0,$texture.Bgra.Length)
            $image.UnlockBits($mem)
            $bounds=$texture.Bounds(18)
            $rect=[Drawing.Rectangle]::new($bounds[0],$bounds[1],$bounds[2],$bounds[3])
            if($item.key -eq 'LevelUpTrue'){$rect=[Drawing.Rectangle]::new(0,0,1220,1024)}
            if($item.key -eq 'PartyPanelTrue'){$rect=[Drawing.Rectangle]::new(12,15,150,138)}
            $entry=$name
            if($item.key -eq 'AOATrue' -and $index -eq 0){$entry+='.alt'}
            Write-MenuTile $image $rect $entry
        }finally{$image.Dispose()}
    }
}
if($manifest.Count -ne 234 -or ($manifest|Sort-Object -Unique).Count -ne 234){throw "Unexpected count $($manifest.Count)"}
$dest=[IO.Path]::GetFullPath($Output)
$stream=[IO.File]::Open($dest,[IO.FileMode]::Create)
$zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
try{
    foreach($id in ($manifest|Sort-Object)){
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root $id),$id,[IO.Compression.CompressionLevel]::NoCompression) |Out-Null
    }
}finally{$zip.Dispose();$stream.Dispose()}
Get-Item -LiteralPath $dest|Select-Object Name,Length
