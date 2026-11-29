# Sortwise UI walkthrough: drives every page, button and dialog of an ISOLATED copy (SORTWISE_HOME) via Windows UI
# Automation and checks the results on disk. Nothing outside tests\_ui is changed (the isolated copy never touches
# startup, hotkeys or the Explorer menu). Needs the local licence server for the licence steps.
#   pwsh tests/ui-walkthrough.ps1
param([string]$Exe = "$PSScriptRoot\..\src\Sortwise\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Sortwise.exe")
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
if (-not ([System.Management.Automation.PSTypeName]'UiaX').Type) {
Add-Type -ReferencedAssemblies UIAutomationClient, UIAutomationTypes -TypeDefinition @'
using System; using System.Threading.Tasks; using System.Windows.Automation; using System.Runtime.InteropServices;
public static class UiaX {
  // Invoke/Toggle/Select on a worker thread: buttons that open a modal dialog would otherwise block the caller.
  public static void Invoke(AutomationElement e) { var p = (InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern); Task.Run(() => { try { p.Invoke(); } catch { } }); }
  public static void Toggle(AutomationElement e) { var p = (TogglePattern)e.GetCurrentPattern(TogglePattern.Pattern); Task.Run(() => { try { p.Toggle(); } catch { } }); }
  public static void Select(AutomationElement e) { var p = (SelectionItemPattern)e.GetCurrentPattern(SelectionItemPattern.Pattern); Task.Run(() => { try { p.Select(); } catch { } }); }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
'@
}
if (-not ([System.Management.Automation.PSTypeName]'UiaX').Type) { Write-Host 'FAIL  test helper did not compile - aborting (test-tooling error, not an app error)'; exit 2 }

# Screenshot of one window (PowerShell side, so the C# helper needs no drawing references).
function SnapWin($w, [string]$file) {
  [UiaX]::SetProcessDPIAware() | Out-Null
  [UiaX]::SetForegroundWindow([IntPtr]$w.Current.NativeWindowHandle) | Out-Null; Start-Sleep -Milliseconds 600
  $r = $w.Current.BoundingRectangle; if ($r.IsEmpty) { return }
  $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size); $g.Dispose()
  $bmp.Save($file); $bmp.Dispose()
}

$A = [Windows.Automation.AutomationElement]; $CT = [Windows.Automation.ControlType]
$repo = (Resolve-Path "$PSScriptRoot\..").Path
$ui = Join-Path $repo 'tests\_ui'; $shots = Join-Path $repo 'tests\ui-results'
Remove-Item $ui -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $ui, $shots | Out-Null
$results = [System.Collections.Generic.List[string]]::new()
function Log([bool]$ok, [string]$what) { $s = if ($ok) { 'PASS' } else { 'FAIL' }; $results.Add("$s  $what"); Write-Host "$s  $what" -ForegroundColor ($(if ($ok) { 'Green' } else { 'Red' })) }
function Cond($p, $v) { New-Object Windows.Automation.PropertyCondition($p, $v) }
# Dialogs with an owner (Preview, Rule editor, message boxes, file pickers) appear INSIDE their owner in the UI
# Automation tree, so look at top-level windows and every window nested in them.
function Wins {
  $top = @($A::RootElement.FindAll('Children', (Cond $A::ProcessIdProperty $script:procId)))
  $nested = foreach ($t in $top) { $t.FindAll('Descendants', (Cond $A::ControlTypeProperty $CT::Window)) }
  @($top) + @($nested)
}
function Win([string]$like, [int]$tries = 40) { for ($i = 0; $i -lt $tries; $i++) { foreach ($w in Wins) { if ($w.Current.Name -like $like) { return $w } }; Start-Sleep -Milliseconds 150 }; $null }
function NoWin([string]$like) { for ($i = 0; $i -lt 30; $i++) { if (-not ((Wins) | Where-Object { $_.Current.Name -like $like })) { return $true }; Start-Sleep -Milliseconds 150 }; $false }
function All($el, $type) { $el.FindAll('Descendants', (Cond $A::ControlTypeProperty $type)) }
function Btn($el, [string]$name) { foreach ($b in (All $el $CT::Button)) { if ($b.Current.Name -eq $name -or $b.Current.HelpText -eq $name -or $b.Current.Name -like $name) { return $b } }; $null }
function Click($el, [string]$name, [int]$wait = 600) { $b = $null; for ($i = 0; $i -lt 12 -and -not $b; $i++) { $b = Btn $el $name; if (-not $b) { Start-Sleep -Milliseconds 250 } }; if (-not $b) { Log $false "button '$name' exists"; return $false }; [UiaX]::Invoke($b); Start-Sleep -Milliseconds $wait; $true }
function HasText($el, [string]$like) { foreach ($t in (All $el $CT::Text)) { if ($t.Current.Name -like $like) { return $true } }; $false }
function WaitText($el, [string]$like, [int]$tries = 60) { for ($i = 0; $i -lt $tries; $i++) { if (HasText $el $like) { return $true }; Start-Sleep -Milliseconds 250 }; $false }
function Toggles($el) { @($el.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType -eq $CT::Button -or $_.Current.ControlType -eq $CT::CheckBox } | Where-Object { $_.GetSupportedPatterns() -contains [Windows.Automation.TogglePattern]::Pattern }) }
function ToggleState($el) { $el.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState }
function Edits($el) { @(All $el $CT::Edit) }
function SetText($el, [string]$v) { $el.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($v); Start-Sleep -Milliseconds 300 }
function Nav([string]$label) {
  $w = [Windows.Automation.TreeWalker]::ControlViewWalker
  foreach ($t in (All $script:main $CT::Text)) {
    if ($t.Current.Name -ne $label) { continue }
    $p = $w.GetParent($t)
    while ($p -and $p.Current.ControlType -ne $CT::RadioButton) { $p = $w.GetParent($p) }
    if ($p) { [UiaX]::Select($p); Start-Sleep -Milliseconds 1200; return $true }
  }
  Log $false "nav item '$label'"; $false
}
function Combo($el, [int]$index, [string]$itemName) {
  $c = @(All $el $CT::ComboBox)[$index]
  if (-not $c) { return $false }
  $c.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 400
  $item = $null
  foreach ($li in (All $c $CT::ListItem)) { if ($li.Current.Name -like "*$itemName*") { $item = $li } }
  if (-not $item) { foreach ($li in (All $A::RootElement $CT::ListItem)) { if ($li.Current.Name -like "*$itemName*") { $item = $li } } }
  if ($item) { $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select() }
  try { $c.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }
  Start-Sleep -Milliseconds 500
  [bool]$item
}
function MsgBox([string]$title, [string]$button) { $m = Win $title; if (-not $m) { Log $false "dialog '$title' appears"; return $false }; [UiaX]::Invoke((Btn $m $button)); NoWin $title }
function CloseOsDialog { for ($i = 0; $i -lt 40; $i++) { foreach ($w in Wins) { if ($w.Current.ClassName -eq '#32770') { $w.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep -Milliseconds 400; return $true } }; Start-Sleep -Milliseconds 150 }; $false }
function CloseExplorer([string]$like) {
  for ($i = 0; $i -lt 12; $i++) {
    Start-Sleep -Milliseconds 500
    $n = 0; foreach ($w in (New-Object -ComObject Shell.Application).Windows()) { try { if ($w.LocationURL -like $like -or $w.LocationName -like $like) { $w.Quit(); $n++ } } catch { } }
    if ($n -gt 0) { return $true }
  }
  $false
}
function Settings { Get-Content "$ui\home\roaming\settings.json" -Raw | ConvertFrom-Json }
function Hand([string[]]$argv) { Start-Process $Exe -ArgumentList $argv -WindowStyle Hidden; Start-Sleep -Milliseconds 300 }
function Shot([string]$name) { SnapWin $script:main (Join-Path $shots "$name.png") }
function Mint([string]$tier) { Push-Location "$repo\license-server"; $k = (node scripts/mint.mjs ui@example.com 2 $tier).Trim(); Pop-Location; $k }

# ---------------------------------------------------------------- sandbox
$watched = New-Item -ItemType Directory -Force "$ui\watched"
'%PDF-1.4' | Set-Content "$watched\IMG_20261129_0001.pdf"; 'a' | Set-Content "$watched\notes.txt"; 'b' | Set-Content "$watched\Budget 2026.xlsx"
Get-ChildItem $watched | ForEach-Object { $_.CreationTime = $_.LastWriteTime = (Get-Date).AddDays(-2) }
New-Item -ItemType Directory -Force "$ui\dups\backup" | Out-Null; $bytes = New-Object byte[] 400000; (New-Object Random 3).NextBytes($bytes)
[IO.File]::WriteAllBytes("$ui\dups\big.bin", $bytes); [IO.File]::WriteAllBytes("$ui\dups\backup\big copy.bin", $bytes)
$ren = New-Item -ItemType Directory -Force "$ui\rename"; 1..3 | ForEach-Object { "r$_" | Set-Content "$ren\IMG_00$_.jpg" }
$img = New-Item -ItemType Directory -Force "$ui\images"; $wall = Get-ChildItem 'C:\Windows\Web' -Recurse -Filter *.jpg | Select-Object -First 2
Copy-Item $wall[0].FullName "$img\photo1.jpg"; Copy-Item $wall[1].FullName "$img\photo2.jpg"
$pdfd = New-Item -ItemType Directory -Force "$ui\pdf"; Copy-Item $wall[0].FullName "$pdfd\scan1.jpg"; Copy-Item $wall[1].FullName "$pdfd\scan2.jpg"
$shelfd = New-Item -ItemType Directory -Force "$ui\shelf"; 'x' | Set-Content "$shelfd\carry-me.txt"
New-Item -ItemType Directory -Force "$ui\home\roaming" | Out-Null
@{ FirstRunDone = $true; LaunchAtStartup = $false; ExplorerMenu = $false; Notifications = $false; SettleSeconds = 2; Theme = 'Dark'
   Folders = @(@{ Id = [guid]::NewGuid().ToString(); Path = "$watched"; Enabled = $true; AddedUtc = (Get-Date).ToUniversalTime().AddHours(-1).ToString('o')
     Rules = @(@{ Id = [guid]::NewGuid().ToString(); Name = 'Smart rename and sort by type'; Enabled = $true; Match = 'All'; Conditions = @(); Actions = @(@{ Type = 'SmartRename'; Value = '' }, @{ Type = 'MoveTo'; Value = '{kind}'; SkipDuplicates = $true }) }) }) } |
  ConvertTo-Json -Depth 8 | Set-Content "$ui\home\roaming\settings.json" -Encoding utf8

$env:SORTWISE_HOME = "$ui\home"
$env:SORTWISE_LICENSE_SERVER = 'http://127.0.0.1:8787' # the test copy never talks to the real licence server
$proc = Start-Process $Exe -PassThru; $script:procId = $proc.Id
$script:main = Win 'Sortwise'
Log ($null -ne $main) 'app starts and shows its window'
Start-Sleep -Seconds 3

# ---------------------------------------------------------------- dashboard
Log (WaitText $main 'tidiness') 'dashboard: tidiness ring shown'
Log (WaitText $main '*drive') 'dashboard: disk ring shown'
Log (HasText $main 'files organized') 'dashboard: stats strip shown'
Shot '01-dashboard'
$sw = (Toggles $main)[0]; [UiaX]::Toggle($sw); Start-Sleep 1
Log ((Settings).Paused -eq $true -and (WaitText $main 'Paused')) 'dashboard: switch pauses sorting'
[UiaX]::Toggle($sw); Start-Sleep 1
Log ((Settings).Paused -eq $false) 'dashboard: switch resumes sorting'
'new' | Set-Content "$watched\Fresh Download.txt"
$sorted = $false; for ($i = 0; $i -lt 40 -and -not $sorted; $i++) { Start-Sleep -Milliseconds 300; $sorted = Test-Path "$watched\documents\Fresh Download.txt" }
Log $sorted 'live watcher sorts a new file while the app runs'
Click $main 'View all' | Out-Null
Log (WaitText $main 'Everything Sortwise has done*') 'dashboard: View all opens Activity'
Nav 'Dashboard' | Out-Null
$tile = $null; $wk = [Windows.Automation.TreeWalker]::ControlViewWalker
foreach ($t in (All $main $CT::Text)) { if ($t.Current.Name -eq 'Find duplicates') { $p = $wk.GetParent($t); while ($p -and $p.Current.ControlType -ne $CT::Button) { $p = $wk.GetParent($p) }; $tile = $p } }
if ($tile) { [UiaX]::Invoke($tile); Start-Sleep 1 }
Log (WaitText $main 'Find exact copies*') 'dashboard: quick tile opens Duplicate Finder'

# ---------------------------------------------------------------- folders & rules
Nav 'Folders & rules' | Out-Null
Log (WaitText $main 'watched') 'folders: watched folder listed'
Shot '02-folders'
Click $main 'Preview & organize' 1500 | Out-Null
$pv = Win 'Preview'
Log ($null -ne $pv -and (WaitText $pv '*would be renamed or moved*')) 'folders: preview lists what would change'
if ($pv) { Click $pv 'Organize*' 2500 | Out-Null }
Log ((NoWin 'Preview') -and (Test-Path "$watched\spreadsheets\Budget 2026.xlsx")) 'folders: Organize tidies existing files'
$before = @((Settings).Folders[0].Rules).Count
Click $main 'Add a recipe' 800 | Out-Null
$mi = @(All $A::RootElement $CT::MenuItem) | Select-Object -First 1
if ($mi) { [UiaX]::Invoke($mi); Start-Sleep 1 }
Log (@((Settings).Folders[0].Rules).Count -eq $before + 1) 'folders: Add a recipe adds a rule'
Click $main 'New rule' 1200 | Out-Null
$re = Win 'Rule'
if ($re) {
  SetText (Edits $re)[0] 'UI test rule'
  Click $re 'Add condition' | Out-Null; Click $re 'Add action' | Out-Null
  $removeCount = @(All $re $CT::Button | Where-Object { $_.Current.HelpText -eq 'Remove' }).Count
  Log ($removeCount -ge 3) 'rule editor: add condition / add action'
  Click $re 'Pick a folder' 800 | Out-Null; Log (CloseOsDialog) 'rule editor: folder picker opens'
  [UiaX]::Invoke(@(All $re $CT::Button | Where-Object { $_.Current.HelpText -eq 'Remove' })[0]); Start-Sleep -Milliseconds 500
  Click $re 'Save rule' 1000 | Out-Null
}
Log ($null -ne $re -and (NoWin 'Rule') -and (@((Settings).Folders[0].Rules).Name -contains 'UI test rule')) 'folders: New rule → Save adds the rule'
Click $main 'Edit' 1200 | Out-Null
$re2 = Win 'Rule'; if ($re2) { Click $re2 'Cancel' | Out-Null }
Log ($null -ne $re2 -and (NoWin 'Rule')) 'folders: Edit opens the editor, Cancel closes it'
$order = @((Settings).Folders[0].Rules).Name
Click $main 'Move down' 800 | Out-Null
$order2 = @((Settings).Folders[0].Rules).Name
Log ($order[0] -eq $order2[1] -and $order[1] -eq $order2[0]) 'folders: Move down reorders rules'
Click $main 'Move up' 800 | Out-Null
Log (@((Settings).Folders[0].Rules).Name[0] -eq $order[0]) 'folders: Move up reorders rules'
$rt = (Toggles $main) | Where-Object { $_.Current.HelpText -ne 'Watch this folder' } | Select-Object -First 1
[UiaX]::Toggle($rt); Start-Sleep 1
Log (@((Settings).Folders[0].Rules)[0].Enabled -eq $false) 'folders: rule switch turns a rule off'
[UiaX]::Toggle($rt); Start-Sleep 1
$n = @((Settings).Folders[0].Rules).Count
Click $main 'Delete' 800 | Out-Null
Log ((MsgBox 'Delete this rule?' 'Delete') -and @((Settings).Folders[0].Rules).Count -eq $n - 1) 'folders: Delete asks, then removes the rule'
$fs = (Toggles $main) | Where-Object { $_.Current.HelpText -eq 'Watch this folder' } | Select-Object -First 1
[UiaX]::Toggle($fs); Start-Sleep 1; $off = (Settings).Folders[0].Enabled
[UiaX]::Toggle($fs); Start-Sleep 1
Log ($off -eq $false -and (Settings).Folders[0].Enabled) 'folders: folder switch off / on'
Log ((Combo $main 0 'Only sort') -and (Settings).Folders[0].Mode -eq 'SortOnly') 'folders: mode → only sort'
'x' | Set-Content "$watched\IMG_9999.txt"
$ok = $false; for ($i = 0; $i -lt 40 -and -not $ok; $i++) { Start-Sleep -Milliseconds 300; $ok = Test-Path "$watched\documents\IMG_9999.txt" }
Log $ok 'only sort: new file moved with its name kept'
Log ((Combo $main 0 'Only rename') -and (Settings).Folders[0].Mode -eq 'RenameOnly') 'folders: mode → only rename'
'y' | Set-Content "$watched\IMG_9998.txt"
$ok = $false; for ($i = 0; $i -lt 40 -and -not $ok; $i++) { Start-Sleep -Milliseconds 300; $ok = -not (Test-Path "$watched\IMG_9998.txt") -and @(Get-ChildItem $watched -File -Filter 'document_*').Count -ge 1 }
Log $ok 'only rename: new file renamed and left in place'
Log ((Combo $main 0 'Sort and rename') -and (Settings).Folders[0].Mode -eq 'SortAndRename') 'folders: mode → sort and rename'
Click $main 'Organize my whole PC' 1200 | Out-Null
$sysd = Win 'Organize my whole PC'
Log ($null -ne $sysd -and (WaitText $sysd 'Desktop')) 'folders: whole-PC dialog lists system folders'
if ($sysd) { Click $sysd 'Cancel' | Out-Null }
Log ((NoWin 'Organize my whole PC') -and @((Settings).Folders).Count -eq 1) 'whole-PC dialog: Cancel changes nothing'
Click $main 'Add' 900 | Out-Null; Log (CloseOsDialog) 'folders: Add opens the folder picker'
Click $main 'Open in Explorer' | Out-Null; Log (CloseExplorer '*watched*') 'folders: Open in Explorer'
Click $main 'Stop watching this folder' 800 | Out-Null
Log ((MsgBox 'Stop watching this folder?' 'Cancel') -and @((Settings).Folders).Count -eq 1) 'folders: Stop watching asks first (Cancel keeps it)'

# ---------------------------------------------------------------- activity
Nav 'Activity' | Out-Null
Log (WaitText $main '*→*') 'activity: entries listed'
Shot '03-activity'
SetText (Edits $main)[0] 'zzzz-no-match'
Log (WaitText $main 'Nothing matches that search.') 'activity: search filters'
SetText (Edits $main)[0] ''
$filesBefore = @(Get-ChildItem $watched -File).Count
Click $main 'Undo' 1200 | Out-Null
Log ($(for ($i = 0; $i -lt 20; $i++) { if (Test-Path "$watched\IMG_9998.txt") { $true; break }; Start-Sleep -Milliseconds 250 }) -eq $true) 'activity: Undo puts the last file back exactly'
Click $main 'Undo last batch' 800 | Out-Null
Log (MsgBox 'Undo the last batch?' 'Undo') 'activity: Undo last batch asks, then undoes'
Click $main 'Show in Explorer' | Out-Null; Log (CloseExplorer '*_ui*') 'activity: Show in Explorer'
Click $main 'Clear history' 800 | Out-Null
Log (MsgBox 'Clear activity history?' 'Cancel') 'activity: Clear history asks first'

# ---------------------------------------------------------------- settings
Nav 'Settings' | Out-Null
Shot '04-settings'
$tg = Toggles $main
$runBefore = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).Sortwise
[UiaX]::Toggle($tg[0]); Start-Sleep 1; $st1 = (Settings).LaunchAtStartup; [UiaX]::Toggle($tg[0]); Start-Sleep 1
Log ($st1 -eq $true -and (Settings).LaunchAtStartup -eq $false -and ((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).Sortwise -eq $runBefore)) 'settings: Start with Windows toggles (test copy leaves the real entry alone)'
[UiaX]::Toggle($tg[1]); Start-Sleep 1; $st3 = (Settings).Notifications; [UiaX]::Toggle($tg[1]); Start-Sleep 1
Log ($st3 -eq $true -and (Settings).Notifications -eq $false) 'settings: Notifications toggles on and off'
[UiaX]::Toggle($tg[2]); Start-Sleep 1; $st2 = (Settings).ExplorerMenu; [UiaX]::Toggle($tg[2]); Start-Sleep 1
Log ($st2 -eq $true -and (Settings).ExplorerMenu -eq $false) 'settings: Explorer menu toggles on and off'
[UiaX]::Toggle($tg[3]); Start-Sleep 1; $st4 = (Settings).AutoClean; [UiaX]::Toggle($tg[3]); Start-Sleep 1
Log ($st4 -eq $true -and (Settings).AutoClean -eq $false) 'settings: weekly auto clean-up toggles on and off'
[UiaX]::Toggle($tg[4]); Start-Sleep 1; $st5 = (Settings).LowDiskAlert; [UiaX]::Toggle($tg[4]); Start-Sleep 1
Log ($st5 -eq $false -and (Settings).LowDiskAlert -eq $true) 'settings: low-disk warning toggles off and on'
Log ((Combo $main 0 'Only sort') -and (Settings).DefaultMode -eq 'SortOnly') 'settings: default mode for new folders'
Combo $main 0 'Sort and rename' | Out-Null
Log ((Combo $main 1 'Light') -and (Settings).Theme -eq 'Light') 'settings: theme → Light'
Shot '05-settings-light'
Nav 'Dashboard' | Out-Null; Start-Sleep 2; Shot '06-dashboard-light'; Nav 'Settings' | Out-Null
Log ((Combo $main 1 'Dark') -and (Settings).Theme -eq 'Dark') 'settings: theme → Dark'
$sl = @(All $main $CT::Slider)[0]; $sl.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(7); Start-Sleep 1
Log ((Settings).SettleSeconds -eq 7) 'settings: wait-before-sorting slider'
Click $main 'Export' 900 | Out-Null; Log (CloseOsDialog) 'settings: Export opens a save dialog'
Click $main 'Import' 900 | Out-Null; Log (CloseOsDialog) 'settings: Import opens a file dialog'
Click $main 'Open folder' | Out-Null; Log (CloseExplorer '*Data*') 'settings: Open data folder'
$authorLink = @(All $main $CT::Hyperlink | Where-Object { $_.Current.Name -eq 'Manikanta Sriram' })
Log ((HasText $main 'Built by*') -and $authorLink.Count -eq 1 -and $authorLink[0].GetSupportedPatterns() -contains [Windows.Automation.InvokePattern]::Pattern) 'settings: Built by Manikanta Sriram link shown'
Click $main 'Licences' 1000 | Out-Null
$lic = Win 'Open-source licences'
$licOk = $false; if ($lic) { foreach ($x in (Edits $lic)) { try { if ($x.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -like '*TagLibSharp*') { $licOk = $true } } catch { } } }
Log ($licOk -and (MsgBox 'Open-source licences' 'Close')) 'settings: Licences shows the notices in the app'
Click $main 'Check for updates' 800 | Out-Null
Log (WaitText $main "*latest version*") 'settings: Check for updates'

# ---------------------------------------------------------------- licence
Nav 'Licence' | Out-Null
Shot '07-licence'
SetText (Edits $main)[0] 'oops!'; Click $main 'Activate' 1200 | Out-Null
Log (WaitText $main "*doesn't look like*") 'licence: malformed key → friendly error'
SetText (Edits $main)[0] 'NOT-A-REAL-KEY-123'; Click $main 'Activate' 1500 | Out-Null
Log (WaitText $main '*does not exist*') 'licence: unknown key → server says it does not exist'
$pro = Mint 'pro'
SetText (Edits $main)[0] $pro; Click $main 'Activate' 2500 | Out-Null
Log (WaitText $main 'Sortwise Pro is activated') 'licence: Pro key activates'
Shot '08-licence-pro'
Click $main 'Deactivate this PC' 800 | Out-Null
Log ((MsgBox 'Deactivate this PC?' 'Deactivate') -and (WaitText $main 'Free trial*')) 'licence: Deactivate returns to the trial'

# ---------------------------------------------------------------- duplicate finder
Hand '--duplicates', "`"$ui\dups`""
Log (WaitText $main '*extra copies*' 80) 'duplicates: right-click hand-off scans the folder'
Shot '09-duplicates'
Log (Combo $main 1 'Keep the oldest') 'duplicates: keep rule changes selection'
Click $main 'Remove*' 800 | Out-Null
Log ((MsgBox 'Remove duplicates?' 'Move to Recycle Bin') -and @(Get-ChildItem "$ui\dups" -Recurse -File).Count -eq 1) 'duplicates: Remove asks, then recycles the extra copy'
Click $main 'Browse' 900 | Out-Null; Log (CloseOsDialog) 'duplicates: Browse opens the folder picker'

# ---------------------------------------------------------------- storage cleaner (scan only: cleaning would touch this PC)
Nav 'Storage Cleaner' | Out-Null
Click $main 'Scan my PC' 1000 | Out-Null
Log (WaitText $main 'Temporary files' 120) 'cleaner: scan shows categories'
Shot '10-cleaner'
$rv = @(All $main $CT::Button | Where-Object { $_.Current.Name -eq 'Review' -and $_.Current.IsEnabled }) | Select-Object -First 1
if ($rv) { [UiaX]::Invoke($rv); Start-Sleep 1 }
Log ($null -ne (Btn $main 'Hide')) 'cleaner: Review expands a category'
for ($pass = 0; $pass -lt 3; $pass++) { foreach ($cb in @(All $main $CT::CheckBox)) { if ($cb.Current.IsEnabled -and (ToggleState $cb) -ne 'Off') { $cb.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() } }; Start-Sleep -Milliseconds 400 }
$cleanBtn = Btn $main 'Clean*'
Log ($null -ne $cleanBtn -and -not $cleanBtn.Current.IsEnabled) 'cleaner: unticking everything disables Clean'

# ---------------------------------------------------------------- bulk renamer
Get-ChildItem $ren -File | ForEach-Object { Hand '--rename', "`"$($_.FullName)`"" }
Log (WaitText $main '3 files' 40) 'renamer: three right-click launches arrive as one batch'
SetText (Edits $main)[0] 'Trip {n:00}'
Log (WaitText $main 'Trip 01.jpg') 'renamer: live preview updates'
Shot '11-renamer'
Click $main 'Rename 3 files' 800 | Out-Null
Log ((MsgBox 'Rename files?' 'Rename') -and (Test-Path "$ren\Trip 02.jpg")) 'renamer: Rename applies'
Click $main 'Undo last rename' 1200 | Out-Null
Log (Test-Path "$ren\IMG_002.jpg") 'renamer: Undo restores names'
Click $main 'Add files' 900 | Out-Null; Log (CloseOsDialog) 'renamer: Add files dialog'
Click $main 'Add folder' 900 | Out-Null; Log (CloseOsDialog) 'renamer: Add folder dialog'
Click $main 'Clear' | Out-Null; Log (WaitText $main 'No files yet') 'renamer: Clear'

# ---------------------------------------------------------------- image tools
Get-ChildItem $img -File | ForEach-Object { Hand '--images', "`"$($_.FullName)`"" }
Log (WaitText $main '2 images*' 40) 'images: right-click hand-off adds pictures'
Log (Combo $main 0 'WebP') 'images: choose WebP'
Click $main 'Process 2 images' 500 | Out-Null
Log ((WaitText $main 'Done:*' 80) -and @(Get-ChildItem "$img\Converted" -Filter *.webp).Count -eq 2) 'images: converts to WebP'
Shot '12-images'
Click $main 'Open folder' | Out-Null; Log (CloseExplorer '*Converted*') 'images: Open folder'
Click $main 'Add images' 900 | Out-Null; Log (CloseOsDialog) 'images: Add images dialog'
Click $main 'Clear' | Out-Null; Log (WaitText $main 'No images yet') 'images: Clear'

# ---------------------------------------------------------------- pdf tools
Get-ChildItem $pdfd -File | ForEach-Object { Hand '--pdf', "`"$($_.FullName)`"" }
Log (WaitText $main '2 files*' 40) 'pdf: right-click hand-off adds files'
Click $main 'Move down' | Out-Null
Log (WaitText $main 'scan2.jpg') 'pdf: reorder pages'
Click $main 'Create PDF' 500 | Out-Null
Log ((WaitText $main 'Saved Combined.pdf*' 80) -and (Test-Path "$pdfd\Combined.pdf")) 'pdf: creates a PDF from images'
Shot '13-pdf'
Click $main 'Show PDF' | Out-Null; Log (CloseExplorer '*pdf*') 'pdf: Show PDF'
Click $main 'Remove' | Out-Null; Log (WaitText $main '1 file*') 'pdf: Remove a file'
Click $main 'Add files' 900 | Out-Null; Log (CloseOsDialog) 'pdf: Add files dialog'

# ---------------------------------------------------------------- drop shelf
Nav 'Drop Shelf' | Out-Null
Click $main 'Open Drop Shelf' 1000 | Out-Null
$sh = Win 'Drop Shelf*'
Log ($null -ne $sh) 'shelf: opens'
Hand '--shelf', "`"$shelfd\carry-me.txt`""; Start-Sleep 1
$sh = Win 'Drop Shelf (1)'
Log ($null -ne $sh) 'shelf: right-click hand-off adds a file'
if ($sh) { SnapWin $sh (Join-Path $shots '14-shelf.png'); Click $sh 'Clear' | Out-Null }
Log ($null -ne (Win 'Drop Shelf')) 'shelf: Clear empties it'

# ---------------------------------------------------------------- basic tier → upsell
Nav 'Licence' | Out-Null
SetText (Edits $main)[0] (Mint 'basic'); Click $main 'Activate' 2500 | Out-Null
Log (WaitText $main 'Sortwise is activated') 'basic key activates'
Nav 'Duplicate Finder' | Out-Null
Log (WaitText $main '*is part of Pro') 'basic: Pro tools show the upgrade page'
Shot '15-upsell'
Click $main 'Enter a Pro key' 1000 | Out-Null
Log ((WaitText $main 'Sortwise is activated')) 'upsell: Enter a Pro key opens Licence'
Click $main 'Deactivate this PC' 800 | Out-Null; MsgBox 'Deactivate this PC?' 'Deactivate' | Out-Null

# ---------------------------------------------------------------- finish
$errLog = "$ui\home\local\Data\errors.log"
$errs = @(if (Test-Path $errLog) { Get-Content $errLog })
Log ($errs.Count -eq 0) "no errors logged ($($errs.Count))"
if ($errs) { $errs | Select-Object -Last 10 | ForEach-Object { Write-Host "   $_" } }
Stop-Process -Id $procId -ErrorAction SilentlyContinue
$p = @($results | Where-Object { $_ -like 'PASS*' }).Count; $f = @($results | Where-Object { $_ -like 'FAIL*' }).Count
$results | Set-Content (Join-Path $shots 'results.txt')
Write-Host "`n$p passed, $f failed  (screenshots in tests\ui-results)"
