try {
    Import-Module (Join-Path $PSScriptRoot 'NoSpeaker.psm1') -ErrorAction Stop
    Invoke-NoSpeakerCli -Arguments $args
} catch {
    $exception = $_.Exception
    while ($exception.InnerException) { $exception = $exception.InnerException }
    [Console]::Error.WriteLine("`n  nospeaker: $($exception.Message)`n")
    exit 1
}
