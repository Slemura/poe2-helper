param([int]$ProcId, [string]$OutDir = "spike-out/ui", [string]$ItemFile, [string]$Shot = "craft.png", [ValidateSet("", "Goals", "Steps", "Dps")][string]$Section = "", [int]$SelectRow = -1, [string]$Search = "", [int]$TargetRow = -1, [int]$TierIndex = -1, [int]$TierPick = -1, [string]$MinValue = "", [switch]$Sandbox, [string]$Steps = "")
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type -ReferencedAssemblies System.Drawing @"
using System; using System.Runtime.InteropServices; using System.Drawing;
public static class PW4 {
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
 public struct RECT { public int L, T, R, B; }
 public static void Shot(IntPtr h, string path) {
  RECT r; GetWindowRect(h, out r);
  using (var b = new Bitmap(r.R - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(path); } }
}
"@
[PW4]::SetProcessDPIAware() | Out-Null
$dir = (New-Item -ItemType Directory -Force $OutDir).FullName
$A = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$hwnd = (Get-Process -Id $ProcId).MainWindowHandle
$root = $A::FromHandle($hwnd)
function ById($id) { $root.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id))) }
$tabs = $root.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::TabItem)))
$tabs[2].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 500
if ($ItemFile) {
  $saved = [System.Windows.Forms.Clipboard]::GetText()
  [System.Windows.Forms.Clipboard]::SetText((Get-Content $ItemFile -Raw -Encoding UTF8))
  $paste = ById "CraftPasteButton"
  $paste.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  Start-Sleep -Seconds 4
  if ($saved) { [System.Windows.Forms.Clipboard]::SetText($saved) } else { [System.Windows.Forms.Clipboard]::Clear() }
}
# Sections of the right side (Goals: catalog, Steps: next step and plan, Dps): only the open one is in the tree
function Section($name) {
  $item = ById "CraftSection$name"
  if ($item) { $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 500 }
}
if ($Search -or $TargetRow -ge 0 -or $TierPick -ge 0 -or $MinValue -or $TierIndex -ge 0 -or $SelectRow -ge 0) { Section "Goals" }
if ($Search) { (ById "CraftSearch").GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Search); Start-Sleep -Milliseconds 500 }
# Catalog: two tables (prefixes, then suffixes); rows are numbered across both
function TableItems($type) {
  $all = @()
  foreach ($id in "CraftPrefixTable", "CraftSuffixTable") {
    $t = ById $id
    if ($t) { $all += @($t.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type)))) }
  }
  return ,$all
}
if ($TargetRow -ge 0) {
  $boxes = TableItems ([System.Windows.Automation.ControlType]::CheckBox)
  $boxes[$TargetRow].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 400
}
# Tier of the marked target: item index in the visible TargetTier combo box (0 = common threshold)
if ($TierPick -ge 0) {
  $cb = @($root.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, "TargetTier")))) | Select-Object -First 1
  $ec = $cb.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
  $ec.Expand(); Start-Sleep -Milliseconds 400
  $items = $cb.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
  "tier options: " + $items.Count
  $items[$TierPick].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 400
  $ec.Collapse(); Start-Sleep -Milliseconds 600
}
# Minimum value of the marked target (Divine Orb): first visible TargetMinValue box
if ($MinValue) {
  $mv = @($root.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, "TargetMinValue")))) | Select-Object -First 1
  $mv.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($MinValue); Start-Sleep -Milliseconds 1500
}
if ($TierIndex -ge 0) {
  $tb = ById "CraftTierBox"
  $items = $tb.FindAll($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
  $items[$TierIndex].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 400
}
if ($SelectRow -ge 0) {
  # Section titles are list items too: rows are the CraftRow ones
  $rows = @(TableItems ([System.Windows.Automation.ControlType]::ListItem) | Where-Object { $_.Current.Name -like "*CraftRow*" })
  $rows[$SelectRow].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 400
}
# Sandbox: -Sandbox toggles it; -Steps "3,r0,u" = apply step row 3, reveal option 0, undo (comma-separated, in order)
function ByIdAll($id) { @($root.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)))) }
function Press($el) { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 500 }
if ($Sandbox) { Press (ById "CraftSandboxButton") }
if ($Steps) { Section "Steps" }
foreach ($s in ($Steps -split "," | Where-Object { $_ })) {
  if ($s -eq "u") { Press (ById "CraftSandboxUndo") }
  elseif ($s.StartsWith("r")) { Press ((ByIdAll "RevealOption")[[int]$s.Substring(1)]) }
  else { Press ((ByIdAll "StepApply")[[int]$s]) }
}
if ($Section) { Section $Section }
"status: " + (ById "CraftStatus").Current.Name
[PW4]::Shot($hwnd, "$dir\$Shot")
