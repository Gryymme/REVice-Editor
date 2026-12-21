param(
    [Parameter(Mandatory)]
    [string] $Ffmpeg,

    [string] $OutputDirectory = 'obj/PlaybackFixtures'
)

$ErrorActionPreference = 'Stop'
$ffmpegPath = (Get-Command $Ffmpeg -CommandType Application).Source
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

function Invoke-FixtureEncode {
    & $ffmpegPath -hide_banner -loglevel error -nostdin -y @args
    if ($LASTEXITCODE -ne 0) {
        throw "FFmpeg failed with exit code $LASTEXITCODE."
    }
}

$mp4 = Join-Path $OutputDirectory 'test-720p.mp4'
$encodeArgs = @(
    '-f', 'lavfi', '-i', 'testsrc2=size=1280x720:rate=30',
    '-f', 'lavfi', '-i', 'sine=frequency=440:sample_rate=48000', '-t', '24',
    '-vf', 'hue=h=45*t', '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-profile:v', 'high', '-level:v', '3.1',
    '-preset', 'veryfast', '-crf', '21', '-g', '30', '-keyint_min', '30', '-sc_threshold', '0',
    '-threads', '4', '-c:a', 'aac', '-b:a', '96k', '-af', 'volume=0.2', '-movflags', '+faststart', $mp4
)
Invoke-FixtureEncode @encodeArgs

foreach ($extension in 'mkv', 'mov') {
    Invoke-FixtureEncode -i $mp4 -map 0:v:0 -map 0:a:0 -c copy (Join-Path $OutputDirectory "test-720p.$extension")
}

foreach ($extension in 'mp4', 'mkv', 'mov') {
    Invoke-FixtureEncode -i $mp4 -map 0:v:0 -c copy (Join-Path $OutputDirectory "test-720p-silent.$extension")
}
