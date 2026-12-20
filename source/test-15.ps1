# Offline checks after source/build.ps1. For release.py use -Application ./dist/MeetingText.exe.
param([string]$Application=(Join-Path (Split-Path $PSScriptRoot) 'MeetingText.exe'))
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Application).Path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
function Invoke-Internal([string]$type,[string]$name,[object[]]$parameters){
    $method=$assembly.GetType("MeetingText.$type",$true).GetMethod($name,$flags)
    if(!$method){throw "Missing $type.$name"}
    for($i=0;$i -lt $parameters.Length;$i++){
        $parameters[$i]=$parameters[$i].PSObject.BaseObject
    }
    return $method.Invoke($null,$parameters)
}
function Assert-Rejected([scriptblock]$action,[string]$message){
    try { $null=& $action }
    catch {
        if($_.Exception.GetBaseException() -is [IO.InvalidDataException]){return}
        throw
    }
    throw "Accepted invalid input: $message"
}
function Read-Release([string]$json){
    $stream=[IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($json))
    try { return Invoke-Internal Release Parse @($stream) }
    finally { $stream.Dispose() }
}

# Keep fixture files away from real dictionaries, recordings and settings.
$root=[IO.Path]::Combine([IO.Path]::GetTempPath(),'MeetingText-'+[guid]::NewGuid().ToString('N'))
$active=Join-Path $root 'glossary.txt'
$external=Join-Path $root 'Словарь.txt'
$wrongExtension=Join-Path $root 'sample.csv'
$null=[IO.Directory]::CreateDirectory($root)
try {
    $original="  Мария `nмария`n"
    [IO.File]::WriteAllText($active,$original,[Text.UTF8Encoding]::new($true))
    $current=Invoke-Internal Glossary Read @($root)
    if($current -cne 'Мария'){throw 'BOM, whitespace or duplicate in the active dictionary'}
    $example="MeetingText`nмитинг текст=MeetingText"
    $incoming=Invoke-Internal Glossary Import @($current,$example,$false)
    if($incoming -cne $example.Replace("`n",[Environment]::NewLine)){throw 'Replace must discard the previous list'}
    $merged=Invoke-Internal Glossary Import @($current,"$example`nМАРИЯ`nМитинг текст = MeetingText",$true)
    if($merged -cne ($current+[Environment]::NewLine+$incoming)){throw 'Merge must preserve order and remove duplicates'}
    $correct=Invoke-Internal Glossary Corrector @($merged)
    if($correct.Invoke('МИТИНГ ТЕКСТ, мария и марияна') -cne 'MeetingText, Мария и марияна'){throw 'Replacement damaged word boundaries'}
    Assert-Rejected { Invoke-Internal Glossary Import @($merged,'Митинг текст=Other',$true) } 'conflicting replacements'
    Assert-Rejected { Invoke-Internal Glossary Import @($current," `r`n ",$false) } 'blank replacement list'
    Assert-Rejected { Invoke-Internal Glossary Parse @("a=b`na=c") } 'conflicting manual edits'
    Assert-Rejected { Invoke-Internal Glossary Parse @('a=b=c') } 'multiple separators'
    Assert-Rejected { Invoke-Internal Glossary Parse @('=b') } 'missing source'
    Assert-Rejected { Invoke-Internal Glossary Parse @('a=') } 'missing replacement'
    Assert-Rejected { Invoke-Internal Glossary Parse @(('a'*81)) } 'line longer than 80'
    $forty=1..40 -join "`n"
    $null=Invoke-Internal Glossary Parse @($forty)
    Assert-Rejected { Invoke-Internal Glossary Import @($forty,'extra',$true) } 'merge beyond 40 lines'
    $limit=(1..5 | ForEach-Object { "$_" + ('x'*77) }) -join "`n"
    $null=Invoke-Internal Glossary Parse @(($limit+'xx'))
    Assert-Rejected { Invoke-Internal Glossary Parse @(($limit+"`na")) } 'more than 400 characters with separators'
    [IO.File]::WriteAllBytes($external,[byte[]]@(0xc3,0x28))
    Assert-Rejected { Invoke-Internal Glossary ReadText @($external) } 'broken UTF-8'
    [IO.File]::WriteAllBytes($external,[byte[]]::new(4097))
    Assert-Rejected { Invoke-Internal Glossary ReadText @($external) } 'file larger than 4 KiB'

    Invoke-Internal Glossary Export @($external,$merged,$active)
    $readBack=Invoke-Internal Glossary ReadText @($external)
    if((Invoke-Internal Glossary Import @('',$readBack,$false)) -cne $merged){throw 'UTF-8 round trip failed'}
    Assert-Rejected { Invoke-Internal Glossary Export @($active,$merged,$active) } 'overwrite of active dictionary'
    Assert-Rejected { Invoke-Internal Glossary Export @($wrongExtension,$merged,$active) } 'wrong file extension'
    Assert-Rejected { Invoke-Internal Glossary Export @($external,'',$active) } 'empty export'
    Assert-Rejected { Invoke-Internal Glossary Export @($external,'broken=',$active) } 'malformed export'
    if([IO.File]::ReadAllText($active) -cne $original -or [IO.File]::ReadAllText($external) -cne $merged -or [IO.File]::Exists($wrongExtension)){
        throw 'An import or failed export modified an existing file or created a new one'
    }
} finally {
    foreach($path in @($active,$external,$wrongExtension)){[IO.File]::Delete($path)}
    [IO.Directory]::Delete($root)
}
Write-Output 'Glossary read, import, validation, corrections and export passed.'

# Use in-memory responses, never a GitHub request.
$currentVersion=$assembly.GetName().Version
$number="$($currentVersion.Major).$($currentVersion.Minor+1).0"
$json='{"tag_name":"vVERSION","draft":false,"prerelease":false,"assets":[{"name":"MeetingText-VERSION-Portable-win-x64.zip","state":"uploaded"}]}'
$next=$json.Replace('VERSION',$number)
if((Read-Release $next) -cne "v$number"){throw 'Missed a completed stable release'}
if($null -ne (Read-Release $json.Replace('VERSION',$currentVersion.ToString(3)))){throw 'Offered installed version'}
Assert-Rejected { Read-Release $next.Replace('"draft":false','"draft":true') } 'draft'
Assert-Rejected { Read-Release $next.Replace('"prerelease":false','"prerelease":true') } 'prerelease'
Assert-Rejected { Read-Release $next.Replace('uploaded','new') } 'unfinished upload'
Assert-Rejected { Read-Release $next.Replace('Portable','Lite') } 'missing portable package'
Assert-Rejected { Read-Release $next.Replace("v$number","v$number-beta") } 'unexpected tag'
Write-Output 'Offline update checks passed.'

$srt="1`n00:00:00,000 --> 00:00:12,000`nПервый`n`n2`n00:00:12,000 --> 00:00:13,000`nвторой`n"
if((Invoke-Internal Transcriber LimitSubtitles @($srt,14.0)) -cne $srt){throw 'Valid subtitles changed'}
$clamped=Invoke-Internal Transcriber LimitSubtitles @($srt,11.15)
if($clamped.Trim().Replace("`r","") -cne "1`n00:00:00,000 --> 00:00:11,150`nПервый второй"){
    throw 'Subtitle overflow should preserve all words in the final playable cue'
}
$wordSrt="1`r`n00:00:00,000 --> 00:00:00,200`r`n`r`n`r`n2`r`n00:00:00,200 --> 00:00:12,000`r`n Пример`r`n"
$capped=Invoke-Internal Transcriber LimitSubtitles @($wordSrt,11.15)
if($capped.Trim().Replace("`r","") -cne "1`n00:00:00,200 --> 00:00:11,150`n Пример"){throw 'Empty first cue broke clipping'}
$short=Invoke-Internal TimeEstimate Create @('small',$false,$false,100.0,0.0,2.0,0.2,0.0)
$long=Invoke-Internal TimeEstimate Create @('small',$false,$false,200.0,0.0,2.0,0.2,0.0)
$voices=Invoke-Internal TimeEstimate Create @('small',$true,$false,100.0,0.0,2.0,0.2,0.1)
$cold=Invoke-Internal TimeEstimate Create @('small',$false,$false,100.0,0.0,0.0,0.0,0.0)
if($cold.Measured -or $cold.Seconds -le 0){throw 'Cold-start estimate must not claim local measurements'}
if(!$short.Measured -or $short.Seconds -le 0 -or $long.Seconds -le $short.Seconds -or $long.Seconds -ge 2*$short.Seconds){
    throw 'Duration estimate must count fixed startup only once'
}
if([Math]::Abs($voices.Seconds-$short.Seconds-10) -gt 0.001){throw 'Missing sequential CPU speaker time'}
Write-Output 'Subtitle clipping and processing time estimates passed.'
