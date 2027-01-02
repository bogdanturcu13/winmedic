# Installs, updates and uninstalls WinMedic for real. Only for a throwaway Windows machine (the CI runs it).
#   test.ps1 -Setup out\WinMedic-Setup-x64.exe -OldSetup old\WinMedic-Setup-x64.exe -Version 1.0.0
param([Parameter(Mandatory)] $Setup, [Parameter(Mandatory)] $OldSetup, [Parameter(Mandatory)] $Version)
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'Only for CI: it changes Windows settings and uninstalls WinMedic.' }

$old = "$env:LOCALAPPDATA\Programs\WinMedic"
$new = "$env:ProgramFiles\WinMedic"
$data = "$env:LOCALAPPDATA\WinMedic"
$tweak = 'explorer.show-file-extensions'
$log = "$env:TEMP\winmedic-setup.log"
$silent = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log"

function Check($ok, $what) { if (-not $ok) { throw "FAIL: $what" }; Write-Host "  ok  $what" }
function Run($file, $arguments) {
  # Not -Wait: a silent install opens WinMedic, and -Wait would wait for it too.
  $p = Start-Process $file -ArgumentList $arguments -PassThru
  $null = $p.Handle
  if (-not $p.WaitForExit(120000)) {
    Get-Process | Where-Object ProcessName -match 'WinMedic|unins|cmd|tasklist|taskkill' | Format-Table Id, ProcessName, StartTime, Responding | Out-String | Write-Host
    Get-Content $log -Tail 40 -ErrorAction SilentlyContinue | Write-Host
    throw "$file did not finish"
  }
  $p.ExitCode
}
function State { (& "$new\winmedic-cli.exe" tweaks status $tweak --lang en) -join ' ' }
function CheckWindow($what) {
  $p = $null
  foreach ($i in 1..60) {
    $p = Get-Process WinMedic -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0
    if ($p) { break }
    Start-Sleep 1
  }
  Check $p "$what opens its window"
  Check ($p.Path -eq "$new\WinMedic.exe") 'it is the copy in Program Files'
  Start-Sleep 5
  Check (-not (Test-Path "$data\errors.log")) 'no errors in the log'
}
function Uninstall($folder, $arguments) {
  $code = Run "$folder\unins000.exe" ($silent + $arguments)
  # The uninstaller removes itself last, after its first process has ended.
  foreach ($i in 1..60) { if (-not (Test-Path "$folder\unins000.exe")) { break }; Start-Sleep 1 }
  Start-Sleep 2
  $code
}

Write-Host 'From an earlier version, installed for one user'
Check ((Run $OldSetup ($silent + '/TASKS=desktopicon')) -eq 0) 'the earlier version installs'
Get-Process WinMedic -ErrorAction SilentlyContinue | Stop-Process -Force
Check (Test-Path "$old\WinMedic.exe") 'it is in the user folder'
& "$old\winmedic-cli.exe" tweaks revert $tweak --no-restore-point --lang en
& "$old\winmedic-cli.exe" tweaks apply $tweak --no-restore-point --lang en
Check (Test-Path "$data\history.json") 'it has a history'

Check ((Run $Setup $silent) -eq 0) 'the new version installs over it'
CheckWindow 'after updating, WinMedic'
Check (-not (Test-Path "$old\WinMedic.exe")) 'the earlier copy is gone'
Check ((& "$new\winmedic-cli.exe" version) -match [regex]::Escape($Version)) "version $Version"
$entries = @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -eq 'WinMedic')
Check ($entries.Count -eq 1) 'one entry in installed apps'
Check (Test-Path "$env:PUBLIC\Desktop\WinMedic.lnk") 'the desktop shortcut is kept'
Check ((State) -match '^\s*Applied') 'the settings it applied are still in place'

$rules = (Get-Acl "$new\WinMedic.exe").Access | Where-Object { $_.IdentityReference -match 'Users|Everyone|Authenticated' -and $_.FileSystemRights -match 'Write|Modify|FullControl' }
Check (-not $rules) 'ordinary programs cannot change WinMedic.exe'

Write-Host 'Over itself, with WinMedic open'
Check ((Run $Setup ($silent + '/CLOSEAPPLICATIONS')) -eq 0) 'the update installs'
CheckWindow 'WinMedic'

Write-Host 'Over itself five more times, with WinMedic just opened'
foreach ($n in 1..5) {
  Check ((Run $Setup ($silent + '/CLOSEAPPLICATIONS')) -eq 0) "update $n"
  Write-Host "      closed by force: $([bool](Select-String -Path $log -Pattern 'did not close by itself' -Quiet))"
  Start-Sleep $n
}
CheckWindow 'WinMedic'

Write-Host 'Uninstall'
& "$new\winmedic-cli.exe" tweaks undo-all --check --lang en
Check ($LASTEXITCODE -eq 10) 'there are settings to put back'
Check ((Uninstall $new @()) -eq 0) 'silent uninstall'
Check (-not (Test-Path "$new\WinMedic.exe")) 'the program is gone'
Check (-not (Test-Path "$env:PUBLIC\Desktop\WinMedic.lnk")) 'the shortcut is gone'
Check ((Run $Setup $silent) -eq 0) 'installed again'
Check ((State) -match '^\s*Applied') 'without /UNDO the settings stay'
Check ((Uninstall $new '/UNDO') -eq 0) 'uninstall with /UNDO'
Check ((Run $Setup $silent) -eq 0) 'installed again'
Check ((State) -notmatch '^\s*Applied') 'with /UNDO the settings go back'
& "$new\winmedic-cli.exe" tweaks undo-all --check --lang en
Check ($LASTEXITCODE -eq 0) 'nothing left to put back'
Check (-not (Test-Path "$data\errors.log")) 'no errors in the log'
Check ((Uninstall $new @()) -eq 0) 'clean uninstall'
Write-Host 'All good.'
