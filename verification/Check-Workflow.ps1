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
    $tab = Find-Control $label 'RadioButton'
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
    $seed = Run-Menu @('1','Maya Silva','bad-email','0771234567','maya@example.edu','2','River Systems','A. Reed','3','Water Review','Campus Press','0')
    Expect $seed 'Enter a valid email address'
    Expect $seed 'Registered item #2'
    Expect (Run-Menu @('6','0')) '0771234567'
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
    Add-Type -AssemblyName System.Windows.Forms
    (Find-Control 'Edit selected' 'Button').SetFocus()
    [System.Windows.Forms.SendKeys]::SendWait(' ')
    Start-Sleep -Milliseconds 300
    $mainWindow = $window
    $window = Find-Control 'Edit member' 'Window'
    Search 'Email' 'bad-email'
    Click-Button 'Save'
    Expect (Read-Page) 'Enter a valid email address'
    if (![Windows.Automation.AutomationElement]::FocusedElement.Current.Name.Equals('Email')) { throw 'Email field did not receive focus.' }
    Search 'Email' 'updated@example.edu'
    Expect (Run-Menu @('27','1','','','0779998888','0')) 'Member saved.'
    Click-Button 'Save'
    Expect (Read-Page) 'This record changed'
    Click-Button 'Reload latest values'
    Expect (Read-Page) '0779998888'
    Search 'Email' 'updated@example.edu'
    Click-Button 'Save'
    $window = $mainWindow
    $contacts = Run-Menu @('6','0')
    Expect $contacts 'updated@example.edu'
    Expect $contacts '0779998888'
    'PASS: Field-specific retry, desktop focus and conflict reload preserve both staff edits.'
    Select-Page 'Catalogue'
    $catalogue = Read-Page
    Expect $catalogue 'River Systems'
    Expect $catalogue 'Water Review'
    Search 'Title, creator or barcode' 'Campus Press'
    $filtered = Read-Page
    Expect $filtered 'Water Review'
    if ($filtered.Contains('River Systems')) { throw 'Catalogue search included an unrelated book.' }
    Search 'Title, creator or barcode' ''
    Select-Page 'Borrow and Return'
    Expect (Read-Page) (Get-Date).AddDays(14).ToString('yyyy-MM-dd')
    if ((Find-Control 'Confirm loan' 'Button').Current.IsEnabled) { throw 'Checkout was enabled without selection.' }
    $memberBox = Find-Control 'Member' 'ComboBox'
    $memberBox.SetFocus()
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.SendKeys]::SendWait('{HOME}{ENTER}')
    Expect (Read-Page) '0 of 3 loans used'
    Search 'Copy barcode' 'UL-00000001'
    Click-Button 'Look up barcode'
    Click-Button 'Confirm loan'
    if ((Find-Control 'Confirm loan' 'Button').Current.IsEnabled) { throw ('Checkout still enabled: ' + (Read-Page)) }
    Expect (Read-Page) '[Email]'
    $scan = Run-Menu @('19','ul-00000001','n','0')
    Expect $scan 'Maya Silva'
    Expect $scan 'On loan'
    $check = Run-Menu @('7','8','0')
    Expect $check 'River Systems by A. Reed | On loan'
    Expect $check 'Active'
    # Keep the active loan selected while a second session returns it.
    Search 'Copy barcode' 'UL-00000001'
    Click-Button 'Look up barcode'
    if (!(Find-Control 'Record return' 'Button').Current.IsEnabled) { throw 'Expected the scanned loan to be selected.' }
    $check = Run-Menu @('5','1','2','0')
    Expect $check 'SMS | Loan #1'
    Click-Button 'Refresh'
    Click-Button 'Refresh'
    if ((Find-Control 'Record return' 'Button').Current.IsEnabled) { throw 'A returned loan remained selected after refresh.' }
    Select-Page 'Catalogue'
    Search 'Title, creator or barcode' 'River Systems'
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
    Expect $rules 'Maximum active loans per member: 3'
    'PASS: Duplicate return, unavailable item, fourth loan, email and SMS notifications.'
    Select-Page 'Catalogue'
    Click-Button 'Register another copy'
    Expect (Read-Page) 'UL-00000005'
    Expect (Run-Menu @('7','0')) '1 of 2 available'
    Select-Page 'Borrow and Return'
    Search 'Copy barcode' 'UL-00000003'
    Click-Button 'Look up barcode'
    Expect (Read-Page) 'UL-00000003'
    if (!(Find-Control 'Renew loan' 'Button').Current.IsEnabled) { throw (Read-Page) }
    Click-Button 'Renew loan'
    Expect (Read-Page) 'renewed for Maya Silva'
    Expect (Run-Menu @('8','0')) 'Renewals: 1'
    $setup = Run-Menu @('1','Alex Reed','alex@example.edu','0771112222','1','Devi Rao','devi@example.edu','0773334444','4','3','5','1','14','2','1','0')
    Expect $setup 'Reservation #1 recorded'
    Search 'Copy barcode' 'UL-00000005'
    Click-Button 'Look up barcode'
    Expect (Read-Page) 'Devi Rao'
    Click-Button 'Record return'
    if ((Find-Control 'Record return' 'Button').Current.IsEnabled) { throw 'Double return possible.' }
    $pickup = Read-Page
    Expect $pickup 'Pickup notice for Alex Reed'
    Expect $pickup 'UL-00000005'
    Select-Page 'Reservations'
    Expect (Read-Page) 'Ready for pickup'
    $snapshot = [IO.Path]::ChangeExtension($env:UNIVERSITY_LIBRARY_DB,'.backup.db')
    Expect (Run-Menu @('21',$snapshot,'0')) 'Backup created and validated'
    Click-Button 'Cancel selected reservation'
    Expect (Read-Page) 'Reservation cancelled.'
    Expect (Run-Menu @('15','0')) 'No matching records'
    Select-Page 'Reservation History'
    Expect (Read-Page) 'Cancelled'
    Expect (Read-Page) 'Pickup assigned'
    Expect (Run-Menu @('20','0')) 'Alex Reed'
    Expect (Run-Menu @('22',$snapshot,'RESTORE','0')) 'Backup restored'
    Select-Page 'Reservations'
    Expect (Read-Page) 'Ready for pickup'
    Select-Page 'Database'
    Expect (Read-Page) 'Create backup'
    Expect (Read-Page) 'Restore backup'
    $csv = [IO.Path]::ChangeExtension($env:UNIVERSITY_LIBRARY_DB,'.csv')
    Expect (Run-Menu @('18','1','returned',$csv,'0')) 'Loan report exported.'
    $rows = @(Import-Csv -LiteralPath $csv)
    if ($rows.Count -ne 1 -or @($rows | Where-Object { $_.Status -ne 'Returned' -or $_.'Member ID' -ne '1' }).Count) {
        throw 'Exported report did not preserve its member and status filters.'
    }
    $setup = Run-Menu @('4','2','5','1','14','3','1','0')
    Expect $setup 'Reservation #2 recorded'
    Select-Page 'Borrow and Return'
    Search 'Copy barcode' 'UL-00000001'
    Click-Button 'Look up barcode'
    $condition = Find-Control 'Return condition' 'ComboBox'
    $condition.SetFocus()
    [System.Windows.Forms.SendKeys]::SendWait('d')
    Click-Button 'Record return'
    Expect (Run-Menu @('7','0')) 'River Systems by A. Reed | Damaged'
    $change = Run-Menu @('26','y','21','5','4','5','6','2','0')
    Expect $change 'Shared policy saved'
    Expect $change 'Pickup notice for Devi Rao'
    Select-Page 'Reservations'
    Expect (Read-Page) 'UL-00000005'
    Select-Page 'Settings'
    Expect (Read-Page) '21'
    Select-Page 'Reports'
    Expect (Read-Page) 'River Systems'
    $today = (Get-Date).ToString('yyyy-MM-dd')
    Expect (Run-Menu @('25',$today,$today,'0')) 'River Systems | 4 checkouts'
    $deadlineLoan = Run-Menu @('26','y','2','3','4','2','Deadline fixture','Campus Press','4','2','6','1','0')
    Expect $deadlineLoan 'borrowed Deadline fixture'
    Select-Page 'Dashboard'
    $dashboard = Read-Page
    Expect $dashboard 'Loan due'
    Expect $dashboard 'Deadline fixture'
    Expect $dashboard 'UL-00000006'
    Expect (Run-Menu @('29','0')) 'Deadline fixture'
    'PASS: Console checkout appears in the desktop and console upcoming deadline lists.'
    'PASS: Damaged GUI return, healthy-copy pickup, shared settings and collection reports.'
    'PASS: Desktop copy registration and renewal, console pickup notice, desktop reservation management and filtered CSV.'
}
finally {
    if ($gui -and !$gui.HasExited) {
        $null = $gui.CloseMainWindow()
        if (!$gui.WaitForExit(5000)) { $gui.Kill(); $gui.WaitForExit() }
    }
    $env:UNIVERSITY_LIBRARY_DB = $previousDb
    $env:UNIVERSITY_LIBRARY_LOAN_DAYS = $previousDays
}
