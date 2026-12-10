function Invoke-NoSpeakerMouseSession {
    param([scriptblock]$Action)
    try {
        [NoSpeaker.Mouse]::Open()
        & $Action
    } finally {
        [NoSpeaker.Mouse]::Close()
    }
}

function ConvertTo-NoSpeakerMousePattern {
    param([object[]]$Pattern, [double]$Tempo)
    $waveforms = [System.Collections.Generic.List[string]]::new()
    $seconds = [System.Collections.Generic.List[double]]::new()
    foreach ($entry in $Pattern) {
        if ($null -eq $entry -or $entry -isnot [System.Collections.IDictionary] -or
            -not $entry.Contains('Waveform') -or -not $entry.Contains('Beats')) {
            throw 'Each pattern entry must be a hashtable with Waveform and Beats keys.'
        }
        $length = 0.0
        if (-not [double]::TryParse([string]$entry.Beats, [System.Globalization.NumberStyles]::Float,
                [System.Globalization.CultureInfo]::InvariantCulture, [ref]$length) -or
            -not [double]::IsFinite($length) -or $length -le 0 -or $length -gt 64) {
            throw "Invalid beat length '$($entry.Beats)'; use a number greater than 0 and at most 64."
        }
        $name = [string]$entry.Waveform
        if ($name -ine 'Rest') { [void][NoSpeaker.Mouse]::WaveformId($name) }
        $waveforms.Add($name)
        $seconds.Add($length * 60 / $Tempo)
    }
    return @{ Waveforms = $waveforms.ToArray(); Seconds = $seconds.ToArray() }
}

function Get-NoSpeakerMouse {
    [CmdletBinding()]
    param()
    Invoke-NoSpeakerMouseSession { [NoSpeaker.Mouse]::Info }
}

function Invoke-NoSpeakerMouseHaptic {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory, Position = 0)]
        [ArgumentCompleter({
            param($commandName, $parameterName, $wordToComplete)
            [NoSpeaker.Mouse]::WaveformNames() | Where-Object { $_ -like "$wordToComplete*" }
        })]
        [string]$Waveform,
        [ValidateRange(1, 64)]
        [int]$Count = 1,
        [ValidateRange(0.05, 10)]
        [double]$Interval = 0.3
    )
    if ($Waveform -ieq 'Rest') { throw 'Choose a waveform to play, not Rest.' }
    [void][NoSpeaker.Mouse]::WaveformId($Waveform)
    $waveforms = [string[]]@(1..$Count | ForEach-Object { $Waveform })
    $seconds = [double[]]@(1..$Count | ForEach-Object { $Interval })
    $seconds[-1] = 0
    Invoke-NoSpeakerMouseSession {
        [NoSpeaker.Mouse]::PlayPattern($waveforms, $seconds)
    }
}

function Invoke-NoSpeakerMouseRhythm {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [ValidateNotNullOrEmpty()]
        [object[]]$Pattern,
        [ValidateRange(20, 400)]
        [double]$Tempo = 120
    )
    if (-not [double]::IsFinite($Tempo)) { throw 'Tempo must be a finite number.' }
    $rhythm = ConvertTo-NoSpeakerMousePattern $Pattern $Tempo
    Invoke-NoSpeakerMouseSession {
        [NoSpeaker.Mouse]::PlayPattern($rhythm.Waveforms, $rhythm.Seconds)
    }
}

function Invoke-NoSpeakerMouseSparkle {
    [CmdletBinding()]
    param()
    Invoke-NoSpeakerMouseSession { [NoSpeaker.Mouse]::Sparkle() }
}

function Invoke-NoSpeakerMouseHeartbeat {
    [CmdletBinding()]
    param()
    Invoke-NoSpeakerMouseSession { [NoSpeaker.Mouse]::Heartbeat() }
}
