$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $root 'NoSpeaker.Native.cs')

function Assert($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

$flags = [Reflection.BindingFlags]'Static,NonPublic'
$readWave = [NoSpeaker.Native].GetMethod('ReadWave', $flags)
$analyze = [NoSpeaker.Native].GetMethod('Analyze', $flags)

function Invoke-Private($Method, $Value) {
    $arguments = [object[]]::new(1)
    if ($Value -is [string]) { $arguments[0] = [string]$Value }
    else { $arguments[0] = $Value }
    return ,$Method.Invoke($null, $arguments)
}

$samples = [float[]]::new(16000)
for ($i = 0; $i -lt $samples.Length; $i++) {
    $samples[$i] = [float](0.5 * [Math]::Sin(2 * [Math]::PI * 200 * $i / 16000))
}
$frames = Invoke-Private $analyze $samples
Assert ($frames.Length -eq 98) 'Analysis should produce a frame for every 10 ms hop.'
Assert ($frames[40].Voiced -and [Math]::Abs($frames[40].F0 - 200) -lt 5) 'Analysis should detect a 200 Hz voiced pitch.'
Assert ($frames[40].Level -gt 0.9) 'Analysis should preserve the level of a constant-amplitude signal.'
$silentFrames = Invoke-Private $analyze ([float[]]::new(800))
Assert (($silentFrames | Where-Object Level -ne 0).Count -eq 0) 'Silent audio must not produce haptic speech.'

$path = Join-Path ([IO.Path]::GetTempPath()) ("nospeaker-test-{0}.wav" -f [Guid]::NewGuid().ToString('N'))
try {
    foreach ($extensible in @($false, $true)) {
        $stream = [IO.File]::Open($path, [IO.FileMode]::Create)
        $writer = [IO.BinaryWriter]::new($stream)
        try {
            $formatLength = if ($extensible) { 40 } else { 16 }
            $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
            $writer.Write([int](4 + 8 + $formatLength + 8 + 8))
            $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
            $writer.Write([int]$formatLength)
            $writer.Write([uint16]$(if ($extensible) { 65534 } else { 3 }))
            $writer.Write([uint16]1)
            $writer.Write([int]16000)
            $writer.Write([int]64000)
            $writer.Write([uint16]4)
            $writer.Write([uint16]32)
            if ($extensible) {
                $writer.Write([uint16]22)
                $writer.Write([uint16]32)
                $writer.Write([uint32]0)
                $writer.Write(([Guid]'00000003-0000-0010-8000-00aa00389b71').ToByteArray())
            }
            $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
            $writer.Write([int]8)
            $writer.Write([float]0.25)
            $writer.Write([float]-0.5)
        } finally { $writer.Dispose() }
        $decoded = Invoke-Private $readWave $path
        Assert ($decoded.Length -eq 2 -and $decoded[0] -eq 0.25 -and $decoded[1] -eq -0.5) "Float WAV decoding failed (extensible: $extensible)."
    }
} finally {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
}

$pwsh = (Get-Process -Id $PID).Path
$app = Join-Path $root 'nospeaker.ps1'
$help = & $pwsh -NoLogo -NoProfile -File $app --help
Assert ($LASTEXITCODE -eq 0 -and ($help -join "`n") -match '--sweep') 'CLI help should succeed and list options.'
$errorOutput = & $pwsh -NoLogo -NoProfile -File $app --unknown 2>&1
Assert ($LASTEXITCODE -ne 0 -and ($errorOutput -join "`n") -match 'Unknown option') 'Unknown options must fail clearly.'
if (-not $IsMacOS) {
    $errorOutput = & $pwsh -NoLogo -NoProfile -File $app --sweep 2>&1
    Assert ($LASTEXITCODE -ne 0 -and ($errorOutput -join "`n") -match 'needs macOS') 'Non-macOS platforms must fail clearly.'
}
Write-Output 'All non-hardware tests passed.'
