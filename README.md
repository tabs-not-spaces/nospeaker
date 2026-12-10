```text
────────────────────────  a90.com presents  ─────────────────────────

    _   __ ____      _____  ____   ______ ___     __ __  ______ ____
   / | / // __ \    / ___/ / __ \ / ____//   |   / //_/ / ____// __ \
  /  |/ // / / /    \__ \ / /_/ // __/  / /| |  / ,<   / __/  / /_/ /
 / /|  // /_/ /    ___/ // ____// /___ / ___ | / /| | / /___ / _, _/
/_/ |_/ \____/    /____//_/    /_____//_/  |_|/_/ |_|/_____//_/ |_|

─  haptic voice synthesis  ─────────────────────────────  trackpad  ─
```

**Mute your Mac. Your trackpad will still talk.**

There's no speaker in a MacBook trackpad, just a small haptic motor that taps the glass so you feel a click.
NO SPEAKER drives that motor up to 4,000 times a second, fast enough to make sound you can hear, and turns it
into a voice. It talks, sings, raps, and becomes an instrument under your finger.

No speakers used.

[Watch the demo on X](https://x.com/codycollier/status/2124505859883716918), with the sound on.

## 01 / before you start

```text
[ mute your mac ]        it still talks; that's the point
[ put it on a table ]    on your lap it's much quieter
[ hands off the glass ]  until it asks you to touch it
```

In an interactive terminal, **Space** skips a part. **q** or **Ctrl-C** goes to the end.
These controls are not available in `--plain` mode.

## 02 / run it

Install PowerShell 7.4 or newer (`pwsh`); Xcode and Swift are not needed. Clone the source and run
the show:

```sh
git clone https://github.com/os6/nospeaker
cd nospeaker
pwsh -NoProfile -File ./nospeaker.ps1
```

PowerShell uses its bundled .NET runtime to compile the C# interop and audio engine when the module loads.
Keep `nospeaker.ps1` alongside the `NoSpeaker` module directory when copying the project.

The rewrite uses simpler static terminal screens than the Swift show and does not detect speaker mute state;
mute the Mac yourself before starting.

## 03 / play with it

```text
pwsh -File ./nospeaker.ps1 "hello there"            say anything
pwsh -File ./nospeaker.ps1 --voice Daniel "hello"   in another macOS voice
pwsh -File ./nospeaker.ps1 --sweep                  a rising tone, 100 Hz to 4 kHz

--dark                               white on black
--plain                              no visuals, plain text
--external                           play through an external Magic Trackpad
```

For reusable commands, start `pwsh` and import the module:

```powershell
Import-Module ./NoSpeaker/NoSpeaker.psd1
Invoke-NoSpeakerSpeech "Hello from my trackpad"
Invoke-NoSpeakerSpeech "Hello" -Voice Daniel -External
Invoke-NoSpeakerSparkle
Invoke-NoSpeakerTouch
Invoke-NoSpeakerShow -Plain
```

Try this original, upbeat game-style melody:

```powershell
$song = @(
    @{ Note = 'G5'; Beats = 0.5 }
    @{ Note = 'B5'; Beats = 0.5 }
    @{ Note = 'D6'; Beats = 1 }
    @{ Note = 'B5'; Beats = 0.5 }
    @{ Note = 'A5'; Beats = 0.5 }
    @{ Note = 'G5'; Beats = 0.5 }
    @{ Note = 'Rest'; Beats = 0.5 }

    @{ Note = 'E6'; Beats = 0.5 }
    @{ Note = 'D6'; Beats = 0.5 }
    @{ Note = 'B5'; Beats = 1 }
    @{ Note = 'A5'; Beats = 0.5 }
    @{ Note = 'G5'; Beats = 0.5 }
    @{ Note = 'F#5'; Beats = 1 }

    @{ Note = 'G5'; Beats = 0.5 }
    @{ Note = 'A5'; Beats = 0.5 }
    @{ Note = 'B5'; Beats = 0.5 }
    @{ Note = 'D6'; Beats = 0.5 }
    @{ Note = 'E6'; Beats = 1 }
    @{ Note = 'F#6'; Beats = 1 }

    @{ Note = 'G6'; Beats = 1 }
    @{ Note = 'D6'; Beats = 0.5 }
    @{ Note = 'B5'; Beats = 0.5 }
    @{ Note = 'A5'; Beats = 0.5 }
    @{ Note = 'F#5'; Beats = 0.5 }
    @{ Note = 'G5'; Beats = 1 }
)
Invoke-NoSpeakerSong -Notes $song -Tempo 150 -Level 0.8
```

For a hip-hop-style beat, try this four-bar pattern at 92 BPM. Low `C3` hits stand in for a kick,
`D5` for a snare, and short `B7` hits for hi-hats. These are pitched approximations, not drum samples:
`Invoke-NoSpeakerSong` is monophonic, so each hat follows rather than overlaps the kick or snare.

```powershell
Import-Module ./NoSpeaker/NoSpeaker.psd1

$beat = @(
    foreach ($bar in 0..3) {
        foreach ($step in 0..15) {
            # Sixteenth-note grid: snare on beats 2 and 4, with syncopated kicks.
            $hit = if ($step -in @(0, 6, 10)) { 'C3' }
                elseif ($step -in @(4, 12)) { 'D5' }
                elseif ($step -eq 11) { 'G3' }
                else { 'Rest' }
            @{ Note = $hit; Beats = 0.125 }

            # Eighth-note hats, plus a short roll at the end of each bar.
            $hat = if ($step % 2 -eq 0 -or $step -eq 15) { 'B7' } else { 'Rest' }
            @{ Note = $hat; Beats = 0.0625 }
            @{ Note = 'Rest'; Beats = 0.0625 }
        }
    }
)
Invoke-NoSpeakerSong -Notes $beat -Tempo 92 -Level 0.8
```

Each song entry is a hashtable with `Note` and `Beats`. Notes use scientific pitch notation with optional
sharps (such as `F#5`) or `Rest`; supported pitches are 100–4,000 Hz. Beats must be greater than zero and at
most 64, tempo is 20–400 beats per minute (default 120), and level is 0–1 (default 1). Commands also accept
`-External` for a Magic Trackpad. Module commands run synchronously and open and close the trackpad for each
call; the show retains its interactive controls.

`Invoke-NoSpeakerTouch` waits up to 8 seconds for a finger, then plays for 12 seconds. Slide left or right
to change pitch, move up or down to adjust vibrato, and change contact size to adjust volume. It follows one
contact at a time and warns if no touch is detected or touch input is unavailable.

To make the module available by name from any directory, copy the complete `NoSpeaker` directory to a
directory in `$env:PSModulePath`, then run `Import-Module NoSpeaker`.

### Logitech MX Master 4 on Windows and macOS

The MX Master 4 has a small haptic motor under its thumb rest. It can't be given a frequency, so it can't
speak or play a tune. It only plays tactile waveforms built into the mouse, such as `KNOCK`, `JINGLE` and
`SHARP_COLLISION`. NoSpeaker can play those waveforms one at a time or as rhythms:

```powershell
Get-NoSpeakerMouse                                    # name, connection, intensity, supported waveforms
Invoke-NoSpeakerMouseHaptic KNOCK -Count 3 -Interval 0.25
Invoke-NoSpeakerMouseSparkle
Invoke-NoSpeakerMouseHeartbeat
Invoke-NoSpeakerMouseRhythm -Tempo 140 -Pattern @(
    @{ Waveform = 'SHARP_COLLISION'; Beats = 0.5 }
    @{ Waveform = 'Rest';            Beats = 0.5 }
    @{ Waveform = 'KNOCK';           Beats = 1 }
)
```

These commands work on Windows and macOS, over Bluetooth or a Logi Bolt receiver. Haptic feedback must be
turned on in Logi Options+. macOS may ask you to give your terminal Input Monitoring permission. Press Ctrl+C
to stop a pattern.

## 04 / needs

A Force Touch trackpad (built into MacBooks from 2015 on, or a Magic Trackpad 2 or newer), a macOS version
supported by your PowerShell installation, and PowerShell 7.4 or newer. Without a Force Touch trackpad, it
says so and exits.

```text
tested on

MacBook Pro (Mac17,10)         M5 Max   macOS 27.2.1   everything works
MacBook Pro (MacBookPro15,1)   Intel    macOS 15.7.4   works, built from source
```

The tested machines above were tested with the original Swift build. The PowerShell rewrite has not yet been
tested on physical trackpad hardware. A Magic Trackpad and macOS versions older than 15 are also untested.
MultitouchSupport is private, so an update could remove functions it uses, and loudness differs between
trackpads. If you try it on another Mac, open an issue with your model, your macOS version and how it sounded.

The mouse commands need a Logitech MX Master 4 on Windows or macOS with PowerShell 7.4 or newer. They have not
yet been tested on a physical mouse.

## 05 / how it works

```text
say ──▶ formants ──▶ two tones ──▶ motor ──▶ glass
        per 10 ms    F1 + F2       haptics   sound
```

**Why you can hear it.** The trackpad has no speaker, but the motor moves the glass. Driven back and forth
hundreds or thousands of times a second, the glass vibrates fast enough to make sound you can hear. It's quiet
because the motor is built for short taps, not for sound.

**The motor.** `MultitouchSupport` is the private framework macOS uses for the trackpad. Its function
`MTActuationCreateFromDictionary` takes a description of a vibration, a list of sine tones with a frequency,
a strength and a length each, and `MTActuationActuate` plays it on the motor. Apple's public haptics API only
offers three fixed taps.

**The range.** Measured with the MacBook's own microphone, every semitone from 98 Hz to 3,951 Hz: how loud it
is over a quiet room, and how much of the sound is the note itself.

```text
│                                      ###
│                          #+#     +++#####        #
│                         +#+#+   .+++#####       .#
│              .       ++++#+#+   .+++#####    # #.# #
│   ++        +. . #..+++++#+#++++.+++#####+ #####.###          .#
│   +++#.     +...+#..+++++#+#++++.+++#####+ #####.####+        .#
│  ++++#...   +...+#..+++++#+#++++.+++#####+.#####.####+        .#
│ .++++#...++++...+#..+++++#+#++++.+++#####+.#####.####+  +#    .#
│..++++#...++++...+#..+++++#+#++++.+++#####+.#####.####+#.+#  .#.#
│..++++#...++++...+#..+++++#+#++++.+++#####+.#####.####+#.+#+..#.#
└─────────────────────────────────────────────────────────────────
      131         262         523         1047        2093    3951
   public notes stop at 600 Hz ─┘

across: every semitone, in Hz · up: loudness, +16 to +34 dB
# clean note   + fair   . mostly buzz
```

It's loud from about 100 Hz to 4 kHz, with a few dead spots where the glass resonates. Its loudest, cleanest
notes are around 1 kHz, which covers the most important part of a voice.

**The voice.** macOS's own voice speaks the line into memory. Every 10 ms, linear prediction finds the voice's
two strongest resonances (formants), its loudness and its pitch. The motor plays those two resonances as tones,
restarted on every beat of the pitch, so they buzz like a voice instead of whistling. Hiss sounds (s, f, t)
become quick bursts of high tones. Two resonances beat three: in a blind test they were clearer, and louder,
because the motor's strength is split fewer ways.

It sounds robotic, and it's much easier to follow when you can read along, which is why the show displays
each line as it speaks.

**The code.** [nospeaker.ps1](nospeaker.ps1) is the command-line entry point; [NoSpeaker.psm1](NoSpeaker/NoSpeaker.psm1)
provides the reusable commands and show flow, with its manifest in [NoSpeaker.psd1](NoSpeaker/NoSpeaker.psd1).
[NoSpeaker.Native.cs](NoSpeaker/NoSpeaker.Native.cs) supplies the macOS interop, speech analysis and timing-sensitive haptics;
PowerShell compiles it at launch using its .NET runtime.
[NoSpeaker.Mouse.cs](NoSpeaker/NoSpeaker.Mouse.cs) talks to the MX Master 4 over HID++ 2.0 (haptics feature `0x19B0`),
through the Windows HID API or macOS IOKit, and [NoSpeaker.Mouse.ps1](NoSpeaker/NoSpeaker.Mouse.ps1) adds the mouse commands.
Run the non-hardware checks with `pwsh -NoProfile -File ./tests/NoSpeaker.Tests.ps1`.

## 06 / caveats

- **Is it safe?** It never drives the motor past its normal maximum strength. Going past it is possible and
  louder, but the driver starts to stall, so nospeaker doesn't.
- MultitouchSupport is private and undocumented, so a macOS update could break this.

The MultitouchSupport function names were learned from the open-source Tactile project. Everything else was
measured on a MacBook.

```text
──────────────────────  thanks for listening  ───────────────────────
```

Made by [Cody Collier](https://x.com/codycollier) · [a90.com](https://a90.com) · [MIT license](LICENSE)
