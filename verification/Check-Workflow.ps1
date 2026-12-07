# Run after a Debug build. Each run uses a fresh database under the Windows temp directory.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$root = Split-Path $PSScriptRoot -Parent
$consoleApp = Join-Path $root 'Library.Console/bin/Debug/net10.0/Library.Console.exe'
$desktopApp = Join-Path $root 'Library.Desktop/bin/Debug/net10.0-windows/Library.Desktop.exe'
$previousDb = $env:UNIVERSITY_LIBRARY_DB
$previousDays = $env:UNIVERSITY_LIBRARY_LOAN_DAYS
$env:UNIVERSITY_LIBRARY_DB = Join-Path ([IO.Path]::GetTempPath()) ("university-library-" + [guid]::NewGuid() + ".db")
$env:UNIVERSITY_LIBRARY_LOAN_DAYS = '14'

function Run-Menu([string[]]$lines) {
    $result = ($lines | & $consoleApp) -join [Environment]::NewLine
    if ($LASTEXITCODE -ne 0) { throw $result }
    return $result
}
function Expect([string]$value, [string]$fragment) {
    if (!$value.Contains($fragment)) { throw "Expected '$fragment' in '$value'" }
}
function Find-Control([string]$label, [string]$kind) {
    $name = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $label)
    $type = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::$kind)
    $condition = [Windows.Automation.AndCondition]::new($name, $type)
    $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
    if (!$element) { throw "Cannot locate $kind '$label'." }
    return $element
}
function Select-Page([string]$label) {
    $tab = Find-Control $label 'TabItem'
    $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 200
}
function Click-Button([string]$label) {
    (Find-Control $label 'Button').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 250
}
function Search([string]$label, [string]$term) {
    (Find-Control $label 'Edit').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($term)
    Start-Sleep -Milliseconds 150
}
function Read-Page {
    $all = $window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
    $text = foreach ($el in $all) {
        $el.Current.Name
        $p = $null
        if ($el.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$p)) { $p.Current.Value }
    }
    return ($text -join ' / ')
}
try {
    $seed = Run-Menu @('1','Maya Silva','maya@example.edu','0771234567','2','River Systems','A. Reed','3','Water Review','Campus Press','0')
    Expect $seed 'Registered item #2'
    $gui = Start-Process -FilePath $desktopApp -WorkingDirectory ([IO.Path]::GetTempPath()) -PassThru
    for ($i=0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 200
        $gui.Refresh()
        if ($gui.HasExited) { throw "Desktop exited during startup ($($gui.ExitCode))." }
        if ($gui.MainWindowHandle -ne 0) { break }
    }
    $window = [Windows.Automation.AutomationElement]::FromHandle($gui.MainWindowHandle)
    Select-Page 'Members'
    Expect (Read-Page) 'Maya Silva'
    Select-Page 'Catalogue'
    $catalogue = Read-Page
    Expect $catalogue 'River Systems'
    Expect $catalogue 'Water Review'
    Search 'Title or creator' 'Campus Press'
    $filtered = Read-Page
    Expect $filtered 'Water Review'
    if ($filtered.Contains('River Systems')) { throw 'Catalogue search included an unrelated book.' }
    Search 'Title or creator' ''
    Select-Page 'Borrow and Return'
    Expect (Read-Page) (Get-Date).AddDays(14).ToString('yyyy-MM-dd')
    Click-Button 'Confirm loan'
    Expect (Read-Page) '[Email]'
    $check = Run-Menu @('7','8','0')
    Expect $check 'River Systems by A. Reed | On loan'
    Expect $check 'Active'
    $check = Run-Menu @('5','1','2','0')
    Expect $check 'SMS | Loan #1'
    Select-Page 'Catalogue'
    Search 'Title or creator' 'River Systems'
    $page = Read-Page
    Expect $page 'River Systems'
    Expect $page 'Available'
    if ($page.Contains('Water Review') -or $page.Contains('On loan')) { throw 'Returned book catalogue row is incorrect.' }
    Select-Page 'Borrow and Return'
    if ((Read-Page).Contains('Unhandled exception')) {
        Click-Button 'Details'
        throw (Read-Page)
    }
    Select-Page 'Loan History'
    $page = Read-Page
    Expect $page 'River Systems'
    if ([regex]::Matches($page, 'Returned').Count -lt 2) { throw 'Expected a returned status in the loan row.' }
    Select-Page 'Members'
    Expect (Read-Page) 'Returned'
    'PASS: Console creation, desktop borrowing, console restart and return, desktop availability and member history.'
    $rules = Run-Menu @('5','1','1','2','Atlas','J Reed','2','Ecology','J Reed','4','1','1','1','4','1','1','2','4','1','2','2','4','1','3','1','4','1','4','1','0')
    Expect $rules 'already been returned'
    Expect $rules 'This item is unavailable'
    Expect $rules 'only three active loans'
    'PASS: Duplicate return, unavailable item, fourth loan, email and SMS notifications.'
}
finally {
    if ($gui -and !$gui.HasExited) {
        $null = $gui.CloseMainWindow()
        if (!$gui.WaitForExit(5000)) { $gui.Kill(); $gui.WaitForExit() }
    }
    $env:UNIVERSITY_LIBRARY_DB = $previousDb
    $env:UNIVERSITY_LIBRARY_LOAN_DAYS = $previousDays
}
