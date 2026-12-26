# Tests the launcher with small dummy files in a temporary folder.
param([string]$Exe="$PSScriptRoot\..\RA2 Launcher.exe",[string]$Work=$env:TEMP)
$Exe=(Resolve-Path $Exe).Path
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem,System.Windows.Forms,System.Drawing
[void][Reflection.Assembly]::LoadFrom($Exe)
$script:fail=0
function Check($n,$ok){ if($ok){"PASS $n"}else{"FAIL $n";$script:fail++} }
function Throws($n,$b,$like){ try{ & $b | Out-Null; Check $n $false }catch{ $m=$_.Exception; while($m.InnerException){$m=$m.InnerException}; Check "$n [$($m.GetType().Name)]" ($m -is [Ra2Launcher.UserError] -and $m.Message -like $like) } }
function Put($p,$t){ [void](New-Item -ItemType Directory -Force (Split-Path $p)); [IO.File]::WriteAllText($p,$t) }
$W=Join-Path $Work ('t'+[guid]::NewGuid().ToString('N').Substring(0,6)); [void](New-Item -ItemType Directory $W)
$base="$W\clean"; foreach($f in 'gamemd.exe','RA2MD.exe','ra2.mix','ra2md.mix','language.mix','Taunts\a.wav'){ Put "$base\$f" "orig $f" }
(Get-Item "$base\ra2.mix").IsReadOnly=$true
function Snap{ (Get-ChildItem $base -Recurse -File | Sort-Object FullName | ForEach-Object { $_.FullName+(Get-FileHash $_.FullName).Hash+$_.LastWriteTimeUtc.Ticks+$_.Attributes }) -join '|' }
$before=Snap
$c=New-Object Ra2Launcher.Core "$W\mods.xml"; $c.Config.CleanGame=$base; $c.Config.ModsFolder="$W\mods"
# full game, wrapped in a folder, with an & in its name
foreach($f in 'gamemd.exe','ra2.mix','ra2md.mix','language.mix','XXLauncher.exe','Syringe.exe'){ Put "$W\z1\Full & Play\$f" "full $f" }
[IO.Compression.ZipFile]::CreateFromDirectory("$W\z1","$W\full.zip")
$m=$c.AddZip("$W\full.zip",'Full Mod')
Check 'full zip placed' (Test-Path "$W\mods\Full Mod\ra2.mix"); Check 'client guessed' ($m.Exe -eq 'XXLauncher.exe')
$i=[Ra2Launcher.Core]::StartInfo($m); Check 'start info' ($i.WorkingDirectory -eq "$W\mods\Full Mod" -and $i.FileName -eq "$W\mods\Full Mod\XXLauncher.exe")
# overlay
Put "$W\z2\expandmd05.mix" 'mod'; Put "$W\z2\ra2.mix" 'modded'; Put "$W\z2\Taunts\b.wav" 'b'; Put "$W\z2\Syringe.exe" 's'
[IO.Compression.ZipFile]::CreateFromDirectory("$W\z2","$W\ov.zip")
$m=$c.AddZip("$W\ov.zip",'Overlay')
Check 'overlay merged' ((Get-Content "$W\mods\Overlay\ra2.mix") -eq 'modded' -and (Test-Path "$W\mods\Overlay\Taunts\a.wav") -and (Test-Path "$W\mods\Overlay\Taunts\b.wav"))
Check 'syringe guessed' ($m.Exe -eq 'Syringe.exe' -and $m.Args -eq '"gamemd.exe" -CD')
$m=$c.AddFolder("$W\z2",'Overlay folder'); Check 'folder overlay, source kept' ((Test-Path "$W\z2\ra2.mix") -and (Test-Path "$W\mods\Overlay folder\RA2MD.exe"))
$m=$c.AddFolder("$W\z1",'In place'); Check 'full folder used in place' ($m.Folder -eq "$W\z1\Full & Play")
$m=$c.AddCleanCopy('Copy'); Check 'clean copy' ($m.Exe -eq 'RA2MD.exe' -and (Test-Path "$W\mods\Copy\language.mix"))
# refusals
Throws 'duplicate name' { $c.AddZip("$W\ov.zip",'overlay') } '*already*'
[void](New-Item -ItemType Directory "$W\mods\Taken"); Throws 'existing folder' { $c.AddZip("$W\ov.zip",'Taken') } '*already a folder*'
foreach($badName in '','..','a\b','a:b','x.',' x'){ Throws "bad name '$badName'" { $c.AddZip("$W\ov.zip",$badName) } '*folder name*' }
Throws 'clean folder refused' { $c.AddFolder($base,'Q') } '*clean game*'
Throws 'parent of clean refused' { $c.AddFolder($W,'Q') } '*clean game*'
$fs=[IO.File]::Create("$W\slip.zip"); $a=New-Object IO.Compression.ZipArchive($fs,[IO.Compression.ZipArchiveMode]::Create); $s=New-Object IO.StreamWriter($a.CreateEntry('../../../evil.mix').Open()); $s.Write('x'); $s.Dispose(); $a.Dispose(); $fs.Dispose()
Throws 'escaping zip refused' { $c.AddZip("$W\slip.zip",'Slip') } '*outside*'; Check 'nothing escaped' (@(Get-ChildItem $Work -Recurse -Filter evil.mix).Count -eq 0)
Put "$W\bad.zip" 'nope'; Throws 'broken zip' { $c.AddZip("$W\bad.zip",'Bad') } '*readable*'
Put "$W\z3\setup.exe" 'i'; Throws 'installer' { $c.AddFolder("$W\z3",'Inst') } '*installer*'
Put "$W\z4\readme.txt" 'i'; Throws 'not a mod' { $c.AddFolder("$W\z4",'No') } '*No mod files*'
Put "$base\Ares.dll" 'x'; Throws 'dirty base refused' { $c.AddCleanCopy('D') } '*Ares.dll*'; Remove-Item "$base\Ares.dll"
$m=New-Object Ra2Launcher.ModEntry; $m.Folder=$W; $m.Exe='gone.exe'; Throws 'missing exe' { [Ra2Launcher.Core]::StartInfo($m) } '*Can''t find*'
Check 'no staging left' (@(Get-ChildItem "$W\mods" -Force -Filter '.adding-*').Count -eq 0)
Check 'failed adds not listed' ($c.Config.Mods.Count -eq 5)
$r=New-Object Ra2Launcher.Core "$W\mods.xml"; Check 'list survives restart' ($r.Config.Mods.Count -eq 5 -and $r.Config.Mods[1].Args -eq '"gamemd.exe" -CD')
# first start and settings
$sg='steamapps\common\Command & Conquer Red Alert II'
foreach($f in 'gamemd.exe','RA2MD.exe','ra2.mix','ra2md.mix','language.mix'){ Put "$W\lib2\$sg\$f" 'x' }
Put "$W\steam\steamapps\libraryfolders.vdf" ('"libraryfolders" { "0" { "path" "'+"$W\steam".Replace('\','\\')+'" } "1" { "path" "'+"$W\lib2".Replace('\','\\')+'" } }')
$n1=New-Object Ra2Launcher.Core "$W\new1.xml"; $n1.FirstStart("$W/steam".Replace('\','/'))
Check 'game found in second Steam library' ($n1.Config.CleanGame -eq "$W\lib2\$sg" -and $n1.Config.Mods.Count -eq 1 -and $n1.Config.Mods[0].IsSteam)
$n1.Config.Mods.Clear(); $n1.Save(); $n1=New-Object Ra2Launcher.Core "$W\new1.xml"; $n1.FirstStart("$W\steam"); Check 'later starts change nothing' ($n1.Config.Mods.Count -eq 0)
$n2=New-Object Ra2Launcher.Core "$W\new2.xml"; $n2.FirstStart($null); Check 'no Steam is fine' ($n2.Config.CleanGame -eq '' -and $n2.Config.Mods.Count -eq 0)
Throws 'no clean game set' { $n2.AddCleanCopy('A') } '*Settings*'
Throws 'wrong game folder' { $n2.ChangeFolders("$W\z4","$W\m2") } '*wasn''t found*'
Throws 'mods inside clean game' { $n2.ChangeFolders($base,"$base\Mods") } '*inside*'
Throws 'relative mods folder' { $n2.ChangeFolders($base,'Mods') } '*full path*'
$n2.ChangeFolders($base,"$W\m2"); Check 'non-Steam game added' ($n2.Config.Mods.Count -eq 1 -and $n2.Config.Mods[0].Exe -eq 'RA2MD.exe')
$n2.ChangeFolders($base,"$W\m3"); Check 'original not added twice' ($n2.Config.Mods.Count -eq 1)
Check 'clean game untouched' ($before -eq (Snap))
"FAILURES: $script:fail  (work folder $W)"
exit $script:fail
