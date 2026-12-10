$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$modulePath = Join-Path $root 'NoSpeaker/NoSpeaker.psd1'
Add-Type -Path (Join-Path $root 'NoSpeaker/NoSpeaker.Native.cs')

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

$manifest = Test-ModuleManifest -Path $modulePath
Assert ($manifest.Version -eq [version]'0.1.0') 'The module manifest should be valid.'
$oldModulePath = $env:PSModulePath
try {
    $env:PSModulePath = $root + [IO.Path]::PathSeparator + $oldModulePath
    $discoveredPath = & $pwsh -NoLogo -NoProfile -Command 'Import-Module NoSpeaker; (Get-Module NoSpeaker).ModuleBase'
    Assert ($LASTEXITCODE -eq 0 -and $discoveredPath -eq (Split-Path -Parent $modulePath)) 'The module should be importable by name from PSModulePath.'
} finally {
    $env:PSModulePath = $oldModulePath
}
Import-Module $modulePath -Force
Import-Module $modulePath -Force
$module = Get-Module NoSpeaker
Assert ($null -ne (Get-Command Invoke-NoSpeakerSpeech -ErrorAction SilentlyContinue)) 'Speech should be exported.'
Assert ($null -ne (Get-Command Invoke-NoSpeakerSong -ErrorAction SilentlyContinue)) 'Song playback should be exported.'
Assert ($null -ne (Get-Command Invoke-NoSpeakerSparkle -ErrorAction SilentlyContinue)) 'Sparkle should be exported.'
Assert ($null -ne (Get-Command Invoke-NoSpeakerTouch -ErrorAction SilentlyContinue)) 'Touch playback should be exported.'
Assert ($null -ne (Get-Command Invoke-NoSpeakerShow -ErrorAction SilentlyContinue)) 'The show should be exported.'

$sparkleTest = @'
Add-Type @"
namespace NoSpeaker {
    public static class Native {
        public static int Opened, Played, Closed, TouchCalls;
        public static bool External, TouchDetected = true, ThrowOnTouch;
        public static void Initialize(bool external) { Opened++; External = external; }
        public static void Sparkle() { Played++; }
        public static bool TouchPlay() {
            TouchCalls++;
            if (ThrowOnTouch) throw new System.InvalidOperationException("Touch failed");
            return TouchDetected;
        }
        public static void Close() { Closed++; }
    }
}
"@
Import-Module $env:NoSpeakerTestModulePath
Invoke-NoSpeakerSparkle -External
if ([NoSpeaker.Native]::Opened -ne 1 -or [NoSpeaker.Native]::Played -ne 1 -or
    [NoSpeaker.Native]::Closed -ne 1 -or -not [NoSpeaker.Native]::External) {
    throw 'Sparkle must open the selected trackpad, play, and close it.'
}
Invoke-NoSpeakerTouch -External
if ([NoSpeaker.Native]::Opened -ne 2 -or [NoSpeaker.Native]::TouchCalls -ne 1 -or
    [NoSpeaker.Native]::Closed -ne 2 -or -not [NoSpeaker.Native]::External) {
    throw 'Touch playback must open the selected trackpad, play, and close it.'
}
[NoSpeaker.Native]::TouchDetected = $false
Invoke-NoSpeakerTouch -WarningVariable touchWarning -WarningAction SilentlyContinue
if ($touchWarning -notmatch 'No touch detected' -or [NoSpeaker.Native]::External -or
    [NoSpeaker.Native]::Closed -ne 3) {
    throw 'Unavailable touch must produce a warning and close the trackpad.'
}
[NoSpeaker.Native]::ThrowOnTouch = $true
$failed = $false
try { Invoke-NoSpeakerTouch } catch { $failed = $_.Exception.ToString() -match 'Touch failed' }
if (-not $failed -or [NoSpeaker.Native]::Closed -ne 4) {
    throw 'Touch errors must propagate and close the trackpad.'
}
'@
$oldTestModulePath = $env:NoSpeakerTestModulePath
try {
    $env:NoSpeakerTestModulePath = $modulePath
    & $pwsh -NoLogo -NoProfile -Command $sparkleTest
    Assert ($LASTEXITCODE -eq 0) 'Sparkle should run within a trackpad session.'
} finally {
    $env:NoSpeakerTestModulePath = $oldTestModulePath
}

$song = & $module {
    ConvertTo-NoSpeakerSong @(
        @{ Note = 'A4'; Beats = 1 }
        @{ Note = 'c#6'; Beats = 0.5 }
        @{ Note = 'Rest'; Beats = 2 }
    ) 120
}
Assert ([Math]::Abs($song.Frequencies[0] - 440) -lt 0.001) 'A4 should be 440 Hz.'
Assert ([Math]::Abs($song.Frequencies[1] - 1108.7305) -lt 0.001) 'Sharps and lowercase notes should convert correctly.'
Assert ($song.Frequencies[2] -eq 0 -and $song.Beats[1] -eq 0.5 -and $song.Beats[2] -eq 2) 'Rests and fractional beat lengths should be preserved.'

foreach ($badNote in @(
    @{ Note = 'H6'; Beats = 1 }
    @{ Note = 'C2'; Beats = 1 }
    @{ Note = 'C6'; Beats = 0 }
    @{ Note = 'C6'; Beats = 'NaN' }
    @{ Note = 'C6' }
)) {
    $failed = $false
    try { Invoke-NoSpeakerSong -Notes @($badNote) } catch { $failed = $true }
    Assert $failed 'Invalid song entries must fail before attempting playback.'
}
foreach ($tempo in @(0, [double]::NaN, [double]::PositiveInfinity)) {
    $failed = $false
    try { Invoke-NoSpeakerSong -Notes @(@{ Note = 'A4'; Beats = 1 }) -Tempo $tempo } catch { $failed = $true }
    Assert $failed 'Invalid tempos must fail before attempting playback.'
}
& $module {
    function script:Invoke-NoSpeakerSession {
        param([bool]$External, [scriptblock]$Action)
        $script:LastSession = @{ External = $External; Song = $song; Text = $Text }
    }
}
Invoke-NoSpeakerSong -Notes @(@{ Note = 'A4'; Beats = 0.5 }) -Tempo 90 -External
$session = & $module { $script:LastSession }
Assert ($session.External -and $session.Song.Tempo -eq 90 -and $session.Song.Frequencies[0] -eq 440 -and $session.Song.Beats[0] -eq 0.5) 'Song playback must pass the converted song and device selection to the session.'
'hello', 'again' | Invoke-NoSpeakerSpeech -External
$session = & $module { $script:LastSession }
Assert ($session.External -and $session.Text -eq 'again') 'Speech should accept pipeline input and select the requested device.'
Remove-Module NoSpeaker
Import-Module $modulePath
if (-not $IsMacOS) {
    foreach ($attempt in 1..2) {
        $failed = $false
        try { Invoke-NoSpeakerSpeech 'hello' } catch { $failed = $_.Exception.ToString() -match 'needs macOS' }
        Assert $failed 'Repeated module playback should report the platform error.'
    }
}

$stop = [NoSpeaker.Native].GetField('_stopRequested', $flags)
$jump = [NoSpeaker.Native].GetField('_jumpToCredits', $flags)
$skip = [NoSpeaker.Native].GetField('_skipRequested', $flags)
if (-not $IsMacOS) {
    $stop.SetValue($null, $true)
    $jump.SetValue($null, $true)
    $skip.SetValue($null, $true)
    try { [NoSpeaker.Native]::Initialize($false) } catch {}
    Assert (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits -and -not [NoSpeaker.Native]::SkipRequested) 'Initialization must reset playback state for the next command.'
    [NoSpeaker.Native]::Close()
}
Write-Output 'All non-hardware tests passed.'
