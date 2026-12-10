$ErrorActionPreference = 'Stop'

function Show-Help {
    @'
NO SPEAKER · a90.com presents
Your Mac's Force Touch trackpad has no speaker. This makes it talk through its haptic motor.

  nospeaker                          play the show (space skips a part, q goes to the end)
  nospeaker "any words"              say something
  nospeaker --sweep                  sweep from 100 Hz to 4 kHz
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
    if ($LASTEXITCODE -ne 0) { return $true }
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

try {
    if ($PSVersionTable.PSVersion -lt [version]'7.4') {
        throw 'PowerShell 7.4 or newer is required.'
    }
    $nativeSource = Join-Path $PSScriptRoot 'NoSpeaker.Native.cs'
    if (-not (Test-Path -LiteralPath $nativeSource -PathType Leaf)) {
        throw "The native support file is missing: $nativeSource"
    }
    Add-Type -Path $nativeSource

    $remaining = [System.Collections.Generic.List[string]]::new()
    foreach ($argument in $args) { $remaining.Add([string]$argument) }

    if ($remaining.Contains('--help') -or $remaining.Contains('-h')) {
        Show-Help
        exit 0
    }
    if ($remaining.Contains('--check')) {
        Write-Output 'PowerShell and native support source loaded successfully.'
        exit 0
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
    if ($unknown.Count -gt 0) { throw "Unknown option '$($unknown[0])'. See nospeaker --help." }

    try {
        [NoSpeaker.Native]::Initialize($script:External)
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
    } finally { [NoSpeaker.Native]::Close() }
} catch {
    $exception = $_.Exception
    while ($exception.InnerException) { $exception = $exception.InnerException }
    [Console]::Error.WriteLine("`n  nospeaker: $($exception.Message)`n")
    exit 1
}
