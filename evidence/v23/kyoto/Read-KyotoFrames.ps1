param(
    [string]$ModFolder = (Join-Path $env:LOCALAPPDATA 'FeMCLauncher\R2\Mods\p3rpc.femc'),
    [string]$Ffmpeg = 'ffmpeg.exe'
)
$ErrorActionPreference='Stop'
# Direct decode of the video stream only, no image filters or audio.
foreach ($artist in 'Ely','Mekki') {
    foreach ($event in '240','270') {
        $video=Join-Path $ModFolder "2d\Events\Kyoto\$artist\P3R\Content\Xrd777\CriData\Stream\Movie_VP9\Event\MS_Event_main_190_$($event)_C_Movi_VP9.usm"
        $hash=(Get-FileHash -LiteralPath $video -Algorithm SHA256).Hash
        $frame=Join-Path $PSScriptRoot "$artist-$event.png"
        & $Ffmpeg -nostdin -loglevel error -an -i $video -an -map 0:v:0 -ss 1.00 -frames:v 1 -update 1 -y $frame
        if ($LASTEXITCODE -ne 0) { throw "Frame decode failed for $artist-$event." }
        [PSCustomObject]@{Name="$artist-$event"; SourceSHA256=$hash; FrameSHA256=(Get-FileHash -LiteralPath $frame -Algorithm SHA256).Hash}
    }
}
