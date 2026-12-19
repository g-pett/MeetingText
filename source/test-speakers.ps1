# Run against the local build after source/build.ps1. No model or network required.
param([string]$Application=(Join-Path (Split-Path $PSScriptRoot) 'MeetingText.exe'))
$ErrorActionPreference='Stop'
[void][System.Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Application).Path)
$turns=[Collections.Generic.List[string]]::new()
$turns.Add('0.000 -- 1.100 speaker_00')
$turns.Add('1.450 -- 3.600 speaker_01')
$words=@"
1
00:00:00,000 --> 00:00:00,900
Yes.

2
00:00:00,900 --> 00:00:01,200
Next

3
00:00:01,200 --> 00:00:02,800
question.
"@
$dialogue=[MeetingText.Dialogue]::Align($turns,$words,$false)
$lines=$dialogue.Render().Trim().Split([char]10)
if($lines.Count -ne 2 -or $lines[0].Trim() -notlike '*1: Yes.' -or $lines[1] -notlike '*2: Next question.'){
 throw 'An early word after a sentence boundary must follow the speaker change.'
}
$continuous=[MeetingText.Dialogue]::Align($turns,$words.Replace('Yes.','Yes,'),$false)
if($continuous.Render() -notlike '*1: Yes, Next*'){throw 'A comma must not force a speaker change.'}
$turns.Clear()
$single=[MeetingText.Dialogue]::Align($turns,$words,$true)
if($single.Names.Count -ne 1 -or $single.Render().Trim() -notlike '*1: Yes. Next question.'){
 throw 'Single participant mode should label all the words without a voice model.'
}
if(!$single.Subtitles().Contains('00:00:00,000 --> 00:00:02,800')){throw 'Wrong subtitle times.'}
Write-Output 'Speaker alignment and single participant tests passed.'
