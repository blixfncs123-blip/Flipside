# Checks which things "Run as administrator" is offered for. Makes a few shortcuts in the temp folder and asks Flipside about each. Starts nothing and never asks for permission.
param([string]$Exe = "$PSScriptRoot\..\app\Flipside.exe")
$d = Join-Path $env:TEMP ('flipside-admin-' + [guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $d | Out-Null
try {
  $sh = New-Object -ComObject WScript.Shell; $sys = "$env:windir\System32"
  function Link($name, $to, $with = '') { $l = $sh.CreateShortcut("$d\$name.lnk"); $l.TargetPath = $to; $l.Arguments = $with; $l.WorkingDirectory = $d; $l.Save(); "$d\$name.lnk" }
  Set-Content "$d\notes.txt" 'x'; Set-Content "$d\run.cmd" '@exit'; Set-Content "$d\site.url" "[InternetShortcut]`r`nURL=steam://rungameid/10"; Copy-Item "$d\run.cmd" "$d\Flipside.exe"
  $t = @(
    @('yes', 'a program', "$sys\notepad.exe"), @('yes', 'a shortcut to a program', (Link 'app' "$sys\notepad.exe")), @('yes', 'a shortcut with arguments', (Link 'args' "$sys\cmd.exe" '/k echo hi')),
    @('yes', 'a batch file', "$d\run.cmd"), @('yes', 'a console like Services', "$sys\services.msc"),
    @('no', 'a folder', $d), @('no', 'a shortcut to a folder', (Link 'folder' $d)), @('no', 'a document', "$d\notes.txt"), @('no', 'a shortcut to a document', (Link 'doc' "$d\notes.txt")),
    @('no', 'a Steam game', "$d\site.url"), @('no', 'a program that is gone', "$d\gone.exe"), @('no', 'a shortcut to a program that is gone', (Link 'gone' "$d\gone.exe")), @('no', 'a shortcut that is gone', "$d\none.lnk"),
    @('no', 'Flipside itself', "$d\Flipside.exe"), @('no', 'a Store app that is not installed', 'shell:AppsFolder\Nobody.Nothing_8wekyb3d8bbwe!App'), @('no', 'nothing', '')
  )
  # every Store app on this PC, against what Windows itself says it is (1 = lives in a closed box)
  foreach ($i in (New-Object -ComObject Shell.Application).NameSpace('shell:AppsFolder').Items()) { if ($i.Path -like '*!*') { $t += ,@($(if ($i.ExtendedProperty('System.AppUserModel.HostEnvironment') -eq 1) { 'no' } else { 'yes' }), "Store: $($i.Name)", "shell:AppsFolder\$($i.Path)") } }
  [IO.File]::WriteAllLines("$d\ask.list", [string[]]($t | ForEach-Object { $_[2] })); Start-Process $Exe "--admin `"$d\ask.list`" `"$d\said.list`"" -Wait; $said = @(Get-Content "$d\said.list")
  $bad = 0; for ($k = 0; $k -lt $t.Count; $k++) { if ($said[$k] -ne $t[$k][0]) { $bad++; "WRONG: $($t[$k][1]) should be $($t[$k][0]), is $($said[$k])" } }
  # the words are there in every language
  foreach ($f in Get-ChildItem "$PSScriptRoot\Languages\*.txt" -Exclude list.txt) { $w = [IO.File]::ReadAllLines($f.FullName); $at = [Array]::IndexOf($w, 'Run as administrator'); if ($at -lt 0 -or -not $w[$at + 1]) { $bad++; "WRONG: no words in $($f.Name)" } }
  "$($t.Count) things asked, $bad wrong"; if ($bad) { exit 1 }
} finally { Remove-Item $d -Recurse -Force }
