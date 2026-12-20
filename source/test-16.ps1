param([string]$Application=(Join-Path (Split-Path $PSScriptRoot) 'MeetingText.exe'))
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Application).Path)
$kind=$assembly.GetType('MeetingText.CueDocument',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
$parse=$kind.GetMethod('Parse',$flags)
$nl=[Environment]::NewLine
$subs=@('1','00:00:00,250 --> 00:00:02,800','First sentence.','','2','00:00:03,000 --> 00:00:07,100','Second sentence.','') -join $nl
$txt=@('[00:00:00] Alice: First sentence.','[00:00:03] Bob: Second sentence.','') -join $nl
$doc=$parse.Invoke($null,@($subs,$txt,$true))
$rows=$kind.GetField('Rows',$instance).GetValue($doc)
if($rows.Count -ne 2){throw 'Cue count'}
$row=$rows[0];$rowType=$row.GetType()
if($rowType.GetField('Start',$instance).GetValue($row) -ne 250){throw 'Milliseconds lost'}
$rowType.GetField('Words',$instance).SetValue($row,'Corrected first sentence.')
$newText=$kind.GetMethod('Text',$instance).Invoke($doc,@())
$newSrt=$kind.GetMethod('Srt',$instance).Invoke($doc,@())
if(!$newText.Contains('Alice: Corrected first sentence.') -or !$newSrt.Contains('00:00:00,250 --> 00:00:02,800') -or !$newSrt.Contains('Corrected first sentence.')){throw 'Text or timing changed incorrectly'}
$null=$parse.Invoke($null,@($newSrt,$newText,$true))
$plainText=@('First sentence.','Second sentence.','') -join $nl
$plain=$parse.Invoke($null,@($subs,$plainText,$false))
if($kind.GetMethod('Text',$instance).Invoke($plain,@()) -ne $plainText){throw 'Plain transcript changed'}
$dir=Join-Path ([IO.Path]::GetTempPath()) ('MeetingText16-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($dir)|Out-Null
$a=Join-Path $dir 'transcript.txt';$b=Join-Path $dir 'transcript.srt'
try{
 [IO.File]::WriteAllText($a,$txt);[IO.File]::WriteAllText($b,$subs)
 $kind.GetMethod('Save',$flags).Invoke($null,@($a.PSObject.BaseObject,$b.PSObject.BaseObject,$newText.PSObject.BaseObject,$newSrt.PSObject.BaseObject))
 if([IO.File]::ReadAllText($a) -ne $newText -or [IO.File]::ReadAllText($b) -ne $newSrt){throw 'Pair save'}
 $lock=[IO.File]::Open($b,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 try{
  $failed=$false
  try{$kind.GetMethod('Save',$flags).Invoke($null,@($a.PSObject.BaseObject,$b.PSObject.BaseObject,$txt.PSObject.BaseObject,$subs.PSObject.BaseObject))}catch{$failed=$true}
  if(!$failed -or [IO.File]::ReadAllText($a) -ne $newText -or [IO.File]::ReadAllText($b) -ne $newSrt){throw 'Failed write did not roll back'}
 }finally{$lock.Dispose()}
 if((Get-ChildItem -LiteralPath $dir -File).Count -ne 2){throw 'Temporary files leaked'}
}finally{[IO.File]::Delete($a);[IO.File]::Delete($b);[IO.Directory]::Delete($dir)}
Write-Output 'Cue parsing, millisecond timing, edit, reopen and paired write rollback passed.'

$suggest=$assembly.GetType('MeetingText.MainForm').GetMethod('SuggestedReplacement',$flags)
$before='FTO, TATSPERTPROM, TSP, DIXI, AVIR, BULKOR'
$after='FTO, Tatspirtprom, TSP, DIXI, OVIR, BACKLOG'
$pairs=$suggest.Invoke($null,@($before,$after))
$expected=@('TATSPERTPROM = Tatspirtprom','AVIR = OVIR','BULKOR = BACKLOG')
if(($pairs.Split([Environment]::NewLine,[StringSplitOptions]::RemoveEmptyEntries) -join '|') -ne ($expected -join '|')){throw 'Multiple corrected words must be separate pairs'}
$phrase=$suggest.Invoke($null,@('We checked Meeting text today.','We checked MeetingText today.'))
if($phrase -ne 'Meeting text = MeetingText'){throw 'Multi-word name correction failed'}
if($suggest.Invoke($null,@('We checked it today.','We checked it today.')) -ne ''){throw 'Unchanged text should not produce a pair'}
if($suggest.Invoke($null,@('We already checked it.','We checked it.')) -ne ''){throw 'Deleted word should not become a replacement'}
$glossary=$assembly.GetType('MeetingText.Glossary')
$merged=$glossary.GetMethod('Import',$flags).Invoke($null,@('Existing',$pairs.PSObject.BaseObject,$true))
$correct=$glossary.GetMethod('Corrector',$flags).Invoke($null,@($merged.PSObject.BaseObject))
if($correct.Invoke($before) -ne $after){throw 'Multiple replacements are not applied'}
Write-Output 'Multiple glossary suggestions, merging, and correction passed.'
