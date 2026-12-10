$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSVersion -lt [version]'7.4') {
    throw 'PowerShell 7.4 or newer is required.'
}
$nativeSource = Join-Path $PSScriptRoot 'NoSpeaker.Native.cs'
if (-not (Test-Path -LiteralPath $nativeSource -PathType Leaf)) {
    throw "The native support file is missing: $nativeSource"
}
if (-not ('NoSpeaker.Native' -as [type])) {
    Add-Type -Path $nativeSource -ErrorAction Stop
}
$mouseSource = Join-Path $PSScriptRoot 'NoSpeaker.Mouse.cs'
if (-not (Test-Path -LiteralPath $mouseSource -PathType Leaf)) {
    throw "The mouse haptics support file is missing: $mouseSource"
}
if (-not ('NoSpeaker.Mouse' -as [type])) {
    Add-Type -Path $mouseSource -ErrorAction Stop
}
. (Join-Path $PSScriptRoot 'NoSpeaker.Mouse.ps1')

function Show-Help {
    @'
NO SPEAKER · a90.com presents
Your Mac's Force Touch trackpad has no speaker. This makes it talk through its haptic motor.

  pwsh -File ./nospeaker.ps1                     play the show (space skips, q goes to the end)
  pwsh -File ./nospeaker.ps1 "any words"         say something
  pwsh -File ./nospeaker.ps1 --sweep             sweep from 100 Hz to 4 kHz
  --voice <name>                     use a voice from `say -v '?'`
  --dark                             use a dark terminal theme
  --plain                            print text without terminal visuals or keyboard controls
  --external                         use an external Magic Trackpad

Mute your Mac first. Put it on a table, and keep your hands off the trackpad until asked.
'@
}

function Write-Part([string]$Name, [string]$Message) {
    if (-not $script:Plain -and -not [Console]::IsOutputRedirected) {
        Clear-Host
        $color = if ($script:Dark) { 'White' } else { 'Black' }
        $background = if ($script:Dark) { 'Black' } else { 'White' }
        Write-Host '──────────────────────  a90.com presents  ──────────────────────' -ForegroundColor DarkGray -BackgroundColor $background
        Write-Host ''
        Write-Host '  _   __ ____      _____  ____   ______ ___     __ __  ______ ____' -ForegroundColor $color -BackgroundColor $background
        Write-Host ' / | / // __ \    / ___/ / __ \ / ____//   |   / //_/ / ____// __ \' -ForegroundColor $color -BackgroundColor $background
        Write-Host '/  |/ // / / /    \__ \ / /_/ // __/  / /| |  / ,<   / __/  / /_/ /' -ForegroundColor $color -BackgroundColor $background
        Write-Host '/ /|  // /_/ /    ___/ // ____// /___ / ___ | / /| | / /___ / _, _/' -ForegroundColor $color -BackgroundColor $background
        Write-Host '/_/ |_/ \____/    /____//_/    /_____//_/  |_|/_/ |_|/_____//_/ |_|' -ForegroundColor $color -BackgroundColor $background
        Write-Host ''
        Write-Host '─  haptic voice synthesis  ───────────────────────────  trackpad  ─' -ForegroundColor DarkGray -BackgroundColor $background
        Write-Host ''
        Write-Host ("  {0}" -f $Name.ToUpperInvariant()) -ForegroundColor $color -BackgroundColor $background
        Write-Host ("  {0}" -f $Message) -ForegroundColor $color -BackgroundColor $background
        Write-Host ''
        Write-Host '  space skip · q end' -ForegroundColor DarkGray -BackgroundColor $background
    } else {
        Write-Output ("[{0}] {1}" -f $Name, $Message)
    }
}

function Wait-Show([double]$Seconds) {
    $until = [DateTime]::UtcNow.AddSeconds($Seconds)
    while ([DateTime]::UtcNow -lt $until -and
        -not [NoSpeaker.Native]::StopRequested -and
        -not [NoSpeaker.Native]::JumpToCredits -and
        -not [NoSpeaker.Native]::SkipRequested) {
        Start-Sleep -Milliseconds 25
    }
}

function Say-Line([string]$Text) {
    if ([string]::IsNullOrWhiteSpace($Text)) { return }
    Write-Output ('trackpad: "{0}"' -f $Text)
    [NoSpeaker.Native]::Speak($Text, $script:Voice)
}

function Voice-Exists([string]$Name) {
    $voices = & /usr/bin/say -v '?'
    if ($LASTEXITCODE -ne 0) { throw 'Could not list the installed macOS voices.' }
    foreach ($line in $voices) {
        if ($line -match ('^\s*' + [regex]::Escape($Name) + '(\s|$)')) { return $true }
    }
    return $false
}

function Run-Show {
    $hour = (Get-Date).Hour
    if ($hour -lt 5 -or $hour -ge 22) { $greeting = "You're up late." }
    elseif ($hour -lt 12) { $greeting = 'Good morning.' }
    elseif ($hour -lt 17) { $greeting = 'Good afternoon.' }
    else { $greeting = 'Good evening.' }
    $firstLine = "$greeting I'm your trackpad. I don't have a speaker. I've been meaning to say something."

    if (-not $script:Plain -and -not [Console]::IsInputRedirected -and -not [Console]::IsOutputRedirected) {
        [NoSpeaker.Native]::StartInput()
    }
    try {
        Write-Part 'Loading' 'Mute your Mac. The trackpad will still talk.'
        Write-Output 'Preparing macOS speech and connecting to the trackpad...'
        Wait-Show 1

        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            Write-Part 'Waking up' 'A heartbeat, through the motor.'
            [NoSpeaker.Native]::Heartbeat()
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            Write-Part 'First words' $firstLine
            Say-Line $firstLine
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            Write-Part 'Sweep' '100 Hz to 4 kHz'
            [NoSpeaker.Native]::Sweep(6)
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            Write-Part 'Melody' "An original hook in the motor's clearest octave."
            [NoSpeaker.Native]::Melody()
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            $rap = 'No speaker. No wires. Just a motor and a beat.'
            Write-Part 'Beat and rap' $rap
            [NoSpeaker.Native]::Groove($rap, $script:Voice)
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            Write-Part 'Your turn' 'Your turn. Be gentle.'
            Say-Line 'Your turn. Be gentle.'
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not [NoSpeaker.Native]::StopRequested -and -not [NoSpeaker.Native]::JumpToCredits) {
            Write-Part 'Touch to play' 'Put a finger on the trackpad and slide for pitch.'
            $touchPlayed = [NoSpeaker.Native]::TouchPlay()
            if (-not $touchPlayed -and -not [NoSpeaker.Native]::SkipRequested -and
                -not [NoSpeaker.Native]::JumpToCredits -and -not [NoSpeaker.Native]::StopRequested) {
                Write-Warning 'No touch detected, or touch input is unavailable; continuing the show.'
                Wait-Show 1.5
            }
        }
        [NoSpeaker.Native]::BeginPart()
        if (-not $script:Plain -and -not [Console]::IsInputRedirected -and
            -not [Console]::IsOutputRedirected -and -not [NoSpeaker.Native]::StopRequested -and
            -not [NoSpeaker.Native]::JumpToCredits) {
            [NoSpeaker.Native]::StopInput()
            for ($i = 0; $i -lt 5; $i++) {
                $text = Read-Host 'Say anything (empty line to finish)'
                if ([string]::IsNullOrWhiteSpace($text)) { break }
                Say-Line $text
                if ([NoSpeaker.Native]::StopRequested) { break }
            }
            [NoSpeaker.Native]::StartInput()
        }
    } finally {
        [NoSpeaker.Native]::StopInput()
    }

    if (-not [NoSpeaker.Native]::StopRequested) {
        [NoSpeaker.Native]::BeginCredits()
        Write-Part 'Credits' 'Thanks for listening · 0 speakers used'
        Say-Line 'Okay. Back to clicking.'
        [NoSpeaker.Native]::Sparkle()
        if (-not $script:Plain -and -not [Console]::IsInputRedirected -and -not [Console]::IsOutputRedirected) {
            Write-Output 'Press any key to exit (q or Ctrl-C also works).'
            [NoSpeaker.Native]::StartInput()
            while (-not [NoSpeaker.Native]::StopRequested) { Start-Sleep -Milliseconds 50 }
            [NoSpeaker.Native]::StopInput()
        }
    }
}

function Invoke-NoSpeakerSession {
    param([bool]$External, [scriptblock]$Action)
    try {
        [NoSpeaker.Native]::Initialize($External)
        & $Action
    } finally {
        [NoSpeaker.Native]::Close()
    }
}

function Invoke-NoSpeakerSpeech {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory, ValueFromPipeline)]
        [ValidateNotNullOrEmpty()]
        [string]$Text,
        [string]$Voice,
        [switch]$External
    )
    process {
        if ([string]::IsNullOrWhiteSpace($Text)) { throw 'Text must not be blank.' }
        Invoke-NoSpeakerSession $External {
            if ($Voice -and -not (Voice-Exists $Voice)) {
                throw "There is no voice called '$Voice' on this Mac. List installed voices with: say -v '?'"
            }
            [NoSpeaker.Native]::Speak($Text, $Voice)
        }
    }
}

function ConvertTo-NoSpeakerSong {
    param([object[]]$Notes, [double]$Tempo)
    $frequencies = [System.Collections.Generic.List[double]]::new()
    $beats = [System.Collections.Generic.List[double]]::new()
    $names = @('C', 'C#', 'D', 'D#', 'E', 'F', 'F#', 'G', 'G#', 'A', 'A#', 'B')
    foreach ($entry in $Notes) {
        if ($null -eq $entry -or $entry -isnot [System.Collections.IDictionary] -or
            -not $entry.Contains('Note') -or -not $entry.Contains('Beats')) {
            throw 'Each song entry must be a hashtable with Note and Beats keys.'
        }
        $note = [string]$entry.Note
        $length = 0.0
        if (-not [double]::TryParse([string]$entry.Beats, [System.Globalization.NumberStyles]::Float,
                [System.Globalization.CultureInfo]::InvariantCulture, [ref]$length) -or
            -not [double]::IsFinite($length) -or $length -le 0 -or $length -gt 64) {
            throw "Invalid beat length '$($entry.Beats)'; use a number greater than 0 and at most 64."
        }
        if ($note -ieq 'rest') {
            $frequency = 0.0
        } elseif ($note -match '^([A-Ga-g]#?)([0-9])$') {
            $index = [array]::IndexOf($names, $Matches[1].ToUpperInvariant())
            $frequency = 440 * [math]::Pow(2, ($index - 9 + ([int]$Matches[2] - 4) * 12) / 12.0)
            if ($frequency -lt 100 -or $frequency -gt 4000) {
                throw "Note '$note' is outside the supported range of 100 to 4000 Hz."
            }
        } else {
            throw "Invalid note '$note'; use a note such as C6 or F#5, or Rest."
        }
        $frequencies.Add($frequency)
        $beats.Add($length)
    }
    return @{ Frequencies = $frequencies.ToArray(); Beats = $beats.ToArray(); Tempo = $Tempo }
}

function Invoke-NoSpeakerSong {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [ValidateNotNullOrEmpty()]
        [object[]]$Notes,
        [ValidateRange(20, 400)]
        [double]$Tempo = 120,
        [ValidateRange(0, 1)]
        [float]$Level = 1,
        [switch]$External
    )
    if (-not [double]::IsFinite($Tempo) -or -not [float]::IsFinite($Level)) {
        throw 'Tempo and Level must be finite numbers.'
    }
    $song = ConvertTo-NoSpeakerSong $Notes $Tempo
    Invoke-NoSpeakerSession $External {
        [NoSpeaker.Native]::PlaySong($song.Frequencies, $song.Beats, $song.Tempo, $Level)
    }
}

function Invoke-NoSpeakerSparkle {
    [CmdletBinding()]
    param([switch]$External)
    Invoke-NoSpeakerSession $External {
        [NoSpeaker.Native]::Sparkle()
    }
}

function Invoke-NoSpeakerTouch {
    [CmdletBinding()]
    param([switch]$External)
    Invoke-NoSpeakerSession $External {
        if (-not [NoSpeaker.Native]::TouchPlay()) {
            Write-Warning 'No touch detected within 8 seconds, or touch input is unavailable.'
        }
    }
}

function Invoke-NoSpeakerShow {
    [CmdletBinding()]
    param([string]$Voice, [switch]$External, [switch]$Dark, [switch]$Plain)
    $script:Voice = $Voice
    $script:Dark = $Dark
    $script:Plain = $Plain
    Invoke-NoSpeakerSession $External {
        if ($Voice -and -not (Voice-Exists $Voice)) {
            throw "There is no voice called '$Voice' on this Mac. List installed voices with: say -v '?'"
        }
        Run-Show
    }
}

function Invoke-NoSpeakerCli {
    param([string[]]$Arguments)
    $remaining = [System.Collections.Generic.List[string]]::new()
    foreach ($argument in $Arguments) { $remaining.Add($argument) }

    if ($remaining.Contains('--help') -or $remaining.Contains('-h')) {
        Show-Help
        return
    }
    if ($remaining.Contains('--check')) {
        Write-Output 'PowerShell and native support source loaded successfully.'
        return
    }

    $script:Dark = $remaining.Remove('--dark')
    $script:Plain = $remaining.Remove('--plain')
    $script:External = $remaining.Remove('--external')
    $wantsSweep = $remaining.Remove('--sweep')
    $script:Voice = $null
    $voiceIndex = $remaining.IndexOf('--voice')
    if ($voiceIndex -ge 0) {
        if ($voiceIndex + 1 -ge $remaining.Count -or $remaining[$voiceIndex + 1].StartsWith('-')) {
            throw '--voice needs a value, like: --voice Daniel'
        }
        $script:Voice = $remaining[$voiceIndex + 1]
        $remaining.RemoveAt($voiceIndex + 1)
        $remaining.RemoveAt($voiceIndex)
    }

    $unknown = @($remaining | Where-Object { $_.StartsWith('-') })
    if ($unknown.Count -gt 0) { throw "Unknown option '$($unknown[0])'. See nospeaker.ps1 --help." }

    Invoke-NoSpeakerSession $script:External {
        if ($script:Voice -and -not (Voice-Exists $script:Voice)) {
            throw "There is no voice called '$($script:Voice)' on this Mac. List installed voices with: say -v '?'"
        }
        if ($remaining.Count -gt 0 -or $wantsSweep) {
            if (-not [Console]::IsInputRedirected) { [NoSpeaker.Native]::StartInput() }
        }
        if ($wantsSweep) {
            Write-Output 'Sweeping 100 Hz to 4 kHz...'
            [NoSpeaker.Native]::Sweep(5)
        }
        if ($remaining.Count -gt 0) {
            if (-not [NoSpeaker.Native]::JumpToCredits -and -not [NoSpeaker.Native]::StopRequested) {
                [NoSpeaker.Native]::BeginPart()
                Say-Line ($remaining -join ' ')
            }
        } elseif (-not $wantsSweep) { Run-Show }
    }
}

Export-ModuleMember -Function Invoke-NoSpeakerSpeech, Invoke-NoSpeakerSong, Invoke-NoSpeakerSparkle, Invoke-NoSpeakerTouch, Invoke-NoSpeakerShow, Invoke-NoSpeakerCli, `
    Get-NoSpeakerMouse, Invoke-NoSpeakerMouseHaptic, Invoke-NoSpeakerMouseRhythm, Invoke-NoSpeakerMouseSparkle, `
    Invoke-NoSpeakerMouseHeartbeat
