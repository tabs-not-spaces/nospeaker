@{
    RootModule = 'NoSpeaker.psm1'
    ModuleVersion = '0.1.0'
    GUID = 'cb2e01c8-e95f-4686-af20-6b6b054e9ea6'
    Author = 'Cody Collier and contributors'
    Description = 'Speech, music, and demonstrations through a Mac Force Touch trackpad.'
    PowerShellVersion = '7.4'
    CompatiblePSEditions = @('Core')
    FunctionsToExport = @(
        'Invoke-NoSpeakerSpeech'
        'Invoke-NoSpeakerSong'
        'Invoke-NoSpeakerSparkle'
        'Invoke-NoSpeakerTouch'
        'Invoke-NoSpeakerShow'
        'Invoke-NoSpeakerCli'
    )
    CmdletsToExport = @()
    VariablesToExport = @()
    AliasesToExport = @()
}
