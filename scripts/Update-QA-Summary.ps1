[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $WorkbookPath,

    [string] $OutputWorkbookPath,
    [string] $ResultsDirectory,
    [string] $UnitTrxPath,
    [string] $IntegrationTrxPath,
    [string] $UiTrxPath,

    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [string] $Target = 'Local isolated app at 127.0.0.1:5089',
    [switch] $AllowMissing
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$script:SpreadsheetNamespace = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
$script:SpreadsheetRelationshipNamespace = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
$script:PackageRelationshipNamespace = 'http://schemas.openxmlformats.org/package/2006/relationships'
$script:TrxNamespace = 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'

function Resolve-TrxPath {
    param(
        [string] $ProvidedPath,
        [string[]] $Candidates,
        [string] $SuiteName
    )

    if (-not [string]::IsNullOrWhiteSpace($ProvidedPath)) {
        if (Test-Path -LiteralPath $ProvidedPath -PathType Leaf) {
            return (Resolve-Path -LiteralPath $ProvidedPath).Path
        }
        if ($AllowMissing) { return $null }
        throw "$SuiteName TRX file was not found: $ProvidedPath"
    }

    if (-not [string]::IsNullOrWhiteSpace($ResultsDirectory)) {
        foreach ($candidate in $Candidates) {
            $path = Join-Path $ResultsDirectory $candidate
            if (Test-Path -LiteralPath $path -PathType Leaf) {
                return (Resolve-Path -LiteralPath $path).Path
            }
        }
    }

    if ($AllowMissing) { return $null }
    throw "Could not locate the $SuiteName TRX file. Pass its path or a ResultsDirectory containing it."
}

function Convert-Outcome {
    param([string] $Outcome)

    switch -Regex ($Outcome) {
        '^Passed$' { return 'Passed' }
        '^(NotExecuted|NotRunnable|Inconclusive|Disconnected|Skipped)$' { return 'Skipped' }
        default { return 'Failed' }
    }
}

function Read-TrxRun {
    param(
        [string] $Path,
        [string] $Name
    )

    if ([string]::IsNullOrWhiteSpace($Path)) {
        return [pscustomobject]@{
            Name = $Name; Path = $null; Total = 0; Passed = 0; Failed = 0; Skipped = 0
            Finished = $null; Tests = @()
        }
    }

    $document = [System.Xml.XmlDocument]::new()
    $document.Load($Path)
    $namespaces = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $namespaces.AddNamespace('t', $script:TrxNamespace)

    $resultNodes = $document.SelectNodes('/t:TestRun/t:Results/t:UnitTestResult', $namespaces)
    $tests = foreach ($node in $resultNodes) {
        $duration = [TimeSpan]::Zero
        $durationText = $node.GetAttribute('duration')
        if (-not [string]::IsNullOrWhiteSpace($durationText)) {
            try { $duration = [TimeSpan]::Parse($durationText, [Globalization.CultureInfo]::InvariantCulture) }
            catch { Write-Warning "Could not parse duration '$durationText' for $($node.GetAttribute('testName'))." }
        }

        $errorNode = $node.SelectSingleNode("*[local-name()='Output']/*[local-name()='ErrorInfo']/*[local-name()='Message']")
        $errorText = if ($null -ne $errorNode) { $errorNode.InnerText.Trim() } else { '' }

        [pscustomobject]@{
            Name = $node.GetAttribute('testName')
            Outcome = Convert-Outcome $node.GetAttribute('outcome')
            DurationSeconds = [Math]::Round($duration.TotalSeconds, 3)
            Error = $errorText
        }
    }

    $counterNode = $document.SelectSingleNode('/t:TestRun/t:ResultSummary/t:Counters', $namespaces)
    $passed = 0
    $failed = 0
    $skipped = 0
    $total = @($tests).Count
    if ($null -ne $counterNode) {
        $parsed = 0
        if ([int]::TryParse($counterNode.GetAttribute('passed'), [ref] $parsed)) { $passed = $parsed }
        $parsed = 0
        if ([int]::TryParse($counterNode.GetAttribute('failed'), [ref] $parsed)) { $failed = $parsed }
        $parsed = 0
        if ([int]::TryParse($counterNode.GetAttribute('total'), [ref] $parsed)) { $total = $parsed }
        $skipped = [Math]::Max(0, $total - $passed - $failed)
    }
    else {
        $passed = @($tests | Where-Object Outcome -eq 'Passed').Count
        $failed = @($tests | Where-Object Outcome -eq 'Failed').Count
        $skipped = @($tests | Where-Object Outcome -eq 'Skipped').Count
    }

    $timesNode = $document.SelectSingleNode('/t:TestRun/t:Times', $namespaces)
    $finished = $null
    if ($null -ne $timesNode -and -not [string]::IsNullOrWhiteSpace($timesNode.GetAttribute('finish'))) {
        $finished = [DateTimeOffset]::Parse($timesNode.GetAttribute('finish'), [Globalization.CultureInfo]::InvariantCulture).ToLocalTime()
    }

    [pscustomobject]@{
        Name = $Name; Path = $Path; Total = $total; Passed = $passed; Failed = $failed; Skipped = $skipped
        Finished = $finished; Tests = @($tests)
    }
}

function Get-ZipEntryText {
    param([System.IO.Compression.ZipArchive] $Archive, [string] $EntryName)

    $entry = $Archive.GetEntry($EntryName)
    if ($null -eq $entry) { throw "Workbook entry is missing: $EntryName" }
    $stream = $entry.Open()
    try {
        $reader = [System.IO.StreamReader]::new($stream, [Text.Encoding]::UTF8, $true)
        try { return $reader.ReadToEnd() }
        finally { $reader.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Set-ZipEntryText {
    param([System.IO.Compression.ZipArchive] $Archive, [string] $EntryName, [string] $Text)

    $oldEntry = $Archive.GetEntry($EntryName)
    if ($null -ne $oldEntry) { $oldEntry.Delete() }
    $entry = $Archive.CreateEntry($EntryName, [System.IO.Compression.CompressionLevel]::Optimal)
    $stream = $entry.Open()
    try {
        $writer = [System.IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
        try { $writer.Write($Text) }
        finally { $writer.Dispose() }
    }
    finally { $stream.Dispose() }
}

function New-XmlDocument {
    param([string] $Text)
    $document = [System.Xml.XmlDocument]::new()
    $document.PreserveWhitespace = $true
    $document.LoadXml($Text)
    return $document
}

function Get-WorksheetEntryMap {
    param([System.IO.Compression.ZipArchive] $Archive)

    $workbook = New-XmlDocument (Get-ZipEntryText $Archive 'xl/workbook.xml')
    $relationships = New-XmlDocument (Get-ZipEntryText $Archive 'xl/_rels/workbook.xml.rels')
    $bookNamespaces = [System.Xml.XmlNamespaceManager]::new($workbook.NameTable)
    $bookNamespaces.AddNamespace('x', $script:SpreadsheetNamespace)
    $bookNamespaces.AddNamespace('r', $script:SpreadsheetRelationshipNamespace)
    $relationshipNamespaces = [System.Xml.XmlNamespaceManager]::new($relationships.NameTable)
    $relationshipNamespaces.AddNamespace('p', $script:PackageRelationshipNamespace)

    $map = @{}
    foreach ($sheet in $workbook.SelectNodes('/x:workbook/x:sheets/x:sheet', $bookNamespaces)) {
        $relationshipId = $sheet.GetAttribute('id', $script:SpreadsheetRelationshipNamespace)
        $relationship = $relationships.SelectSingleNode("/p:Relationships/p:Relationship[@Id='$relationshipId']", $relationshipNamespaces)
        if ($null -eq $relationship) { throw "Could not resolve worksheet relationship: $relationshipId" }
        $target = $relationship.GetAttribute('Target').Replace('\', '/')
        $entryName = if ($target.StartsWith('/')) { $target.TrimStart('/') } elseif ($target.StartsWith('xl/')) { $target } else { "xl/$target" }
        $map[$sheet.GetAttribute('name')] = $entryName
    }
    return [pscustomobject]@{ Map = $map; Workbook = $workbook }
}

function Get-SharedStrings {
    param([System.IO.Compression.ZipArchive] $Archive)

    $entry = $Archive.GetEntry('xl/sharedStrings.xml')
    if ($null -eq $entry) { return @() }
    $document = New-XmlDocument (Get-ZipEntryText $Archive 'xl/sharedStrings.xml')
    $namespaces = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $namespaces.AddNamespace('x', $script:SpreadsheetNamespace)
    return @($document.SelectNodes('/x:sst/x:si', $namespaces) | ForEach-Object { $_.InnerText })
}

function Get-CellValue {
    param([System.Xml.XmlElement] $Cell, [System.Xml.XmlNamespaceManager] $Namespaces, [string[]] $SharedStrings)

    if ($null -eq $Cell) { return '' }
    if ($Cell.GetAttribute('t') -eq 'inlineStr') {
        $inline = $Cell.SelectSingleNode('x:is', $Namespaces)
        return if ($null -eq $inline) { '' } else { $inline.InnerText }
    }
    $value = $Cell.SelectSingleNode('x:v', $Namespaces)
    if ($null -eq $value) { return '' }
    if ($Cell.GetAttribute('t') -eq 's') { return $SharedStrings[[int]$value.InnerText] }
    return $value.InnerText
}

function Get-ColumnName {
    param([string] $CellReference)
    return [Regex]::Replace($CellReference, '\d', '')
}

function Get-Cell {
    param([System.Xml.XmlDocument] $Document, [System.Xml.XmlNamespaceManager] $Namespaces, [string] $Reference)

    return $Document.SelectSingleNode("/x:worksheet/x:sheetData/x:row/x:c[@r='$Reference']", $Namespaces)
}

function Set-CellString {
    param(
        [System.Xml.XmlDocument] $Document,
        [System.Xml.XmlNamespaceManager] $Namespaces,
        [string] $Reference,
        [string] $Value
    )

    $cell = Get-Cell $Document $Namespaces $Reference
    if ($null -eq $cell) { throw "Workbook cell is missing: $Reference" }
    foreach ($child in @($cell.ChildNodes)) {
        if ($child.LocalName -in @('f', 'v', 'is')) { [void]$cell.RemoveChild($child) }
    }
    $cell.SetAttribute('t', 'inlineStr')
    $inline = $Document.CreateElement('is', $script:SpreadsheetNamespace)
    $textNode = $Document.CreateElement('t', $script:SpreadsheetNamespace)
    if ($Value.Length -gt 0 -and ($Value[0] -eq ' ' -or $Value[$Value.Length - 1] -eq ' ')) {
        $space = $Document.CreateAttribute('xml', 'space', 'http://www.w3.org/XML/1998/namespace')
        $space.Value = 'preserve'
        [void]$textNode.Attributes.Append($space)
    }
    $textNode.InnerText = $Value
    [void]$inline.AppendChild($textNode)
    [void]$cell.AppendChild($inline)
}

function Set-CellNumber {
    param(
        [System.Xml.XmlDocument] $Document,
        [System.Xml.XmlNamespaceManager] $Namespaces,
        [string] $Reference,
        [double] $Value
    )

    $cell = Get-Cell $Document $Namespaces $Reference
    if ($null -eq $cell) { throw "Workbook cell is missing: $Reference" }
    foreach ($child in @($cell.ChildNodes)) {
        if ($child.LocalName -in @('f', 'v', 'is')) { [void]$cell.RemoveChild($child) }
    }
    $cell.RemoveAttribute('t')
    $valueNode = $Document.CreateElement('v', $script:SpreadsheetNamespace)
    $valueNode.InnerText = $Value.ToString('0.##########', [Globalization.CultureInfo]::InvariantCulture)
    [void]$cell.AppendChild($valueNode)
}

function Normalize-TestName {
    param([string] $Text)
    if ($null -eq $Text) { $Text = '' }
    return [Regex]::Replace($Text.ToLowerInvariant(), '[^a-z0-9]', '')
}

function Get-TestKey {
    param([string] $Source, [string] $CaseId)

    $integrationMethods = @{
        'IT-001' = 'HealthEndpoint_ReturnsOkStatus'
        'IT-002' = 'GuestRequestingWriterPage_IsRedirectedToSignIn'
        'IT-003' = 'InvalidPassword_IsRejectedWithoutCreatingWriterSession'
        'IT-004' = 'PublishWorkflow_PersistsStoryAndServesItPublicly'
        'IT-005' = 'DraftWorkflow_SavesPrivatelyAndReturnsNotFoundToGuest'
        'IT-006' = 'SaveWithoutValidAntiforgeryToken_IsRejected'
        'IT-007' = 'MissingRequiredFields_AreRejectedAndNotPersisted'
    }
    if ($integrationMethods.ContainsKey($CaseId)) { return $integrationMethods[$CaseId] }

    $key = $Source
    $separator = $key.LastIndexOf([char]0x00B7)
    if ($separator -ge 0) { $key = $key.Substring($separator + 1) }
    $separator = $key.LastIndexOf([char]0x2014)
    if ($separator -lt 0) { $separator = $key.LastIndexOf([char]0x2013) }
    if ($separator -ge 0) { $key = $key.Substring($separator + 1) }
    return $key.Trim()
}

function Get-TestCaseMatches {
    param([string] $Source, [string] $CaseId, [object[]] $Tests)
    $key = Normalize-TestName (Get-TestKey $Source $CaseId)
    if ([string]::IsNullOrWhiteSpace($key)) { return @() }
    return @($Tests | Where-Object {
        $candidate = Normalize-TestName $_.Name
        $candidate -eq $key -or $candidate.Contains($key) -or $key.Contains($candidate)
    })
}

function Set-CaseSheetResults {
    param(
        [System.Xml.XmlDocument] $Document,
        [System.Xml.XmlNamespaceManager] $Namespaces,
        [string[]] $SharedStrings,
        [string] $SourceHeader,
        [scriptblock] $SuiteSelector,
        [string] $SheetName
    )

    $headerRow = $Document.SelectSingleNode('/x:worksheet/x:sheetData/x:row[@r="4"]', $Namespaces)
    if ($null -eq $headerRow) { throw "Header row missing on worksheet $SheetName." }
    $columns = @{}
    foreach ($cell in $headerRow.SelectNodes('x:c', $Namespaces)) {
        $columns[(Get-CellValue $cell $Namespaces $SharedStrings)] = Get-ColumnName $cell.GetAttribute('r')
    }
    foreach ($required in @('Test Case ID', $SourceHeader, 'Result', 'Duration (s)', 'Failure details')) {
        if (-not $columns.ContainsKey($required)) { throw "Column '$required' missing on worksheet $SheetName." }
    }

    $mapped = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $Document.SelectNodes('/x:worksheet/x:sheetData/x:row', $Namespaces)) {
        if ([int]$row.GetAttribute('r') -le 4) { continue }
        $rowNumber = $row.GetAttribute('r')
        $idCell = Get-Cell $Document $Namespaces "$($columns['Test Case ID'])$rowNumber"
        $sourceCell = Get-Cell $Document $Namespaces "$($columns[$SourceHeader])$rowNumber"
        $caseId = Get-CellValue $idCell $Namespaces $SharedStrings
        $source = Get-CellValue $sourceCell $Namespaces $SharedStrings
        if ([string]::IsNullOrWhiteSpace($caseId) -or [string]::IsNullOrWhiteSpace($source)) { continue }

        $suite = & $SuiteSelector $caseId
        $matches = @(Get-TestCaseMatches $source $caseId $suite.Tests)
        $status = 'Not Run'
        $duration = $null
        $failure = ''
        if ($matches.Count -gt 0) {
            foreach ($match in $matches) { [void]$mapped.Add($match.Name) }
            if (@($matches | Where-Object Outcome -eq 'Failed').Count -gt 0) { $status = 'Failed' }
            elseif (@($matches | Where-Object Outcome -eq 'Skipped').Count -gt 0) { $status = 'Skipped' }
            else { $status = 'Passed' }
            $duration = [Math]::Round((@($matches | Measure-Object -Property DurationSeconds -Sum).Sum), 3)
            $failure = (@($matches | Where-Object { $_.Outcome -eq 'Failed' -and -not [string]::IsNullOrWhiteSpace($_.Error) } | ForEach-Object Error) -join "`n").Trim()
            if ($failure.Length -gt 30000) { $failure = $failure.Substring(0, 30000) }
        }
        else {
            Write-Warning "No $($suite.Name) TRX result matched test case $caseId ('$source'). Marked Not Run."
        }

        Set-CellString $Document $Namespaces "$($columns['Result'])$rowNumber" $status
        if ($null -eq $duration) {
            Set-CellString $Document $Namespaces "$($columns['Duration (s)'])$rowNumber" ''
        }
        else {
            Set-CellNumber $Document $Namespaces "$($columns['Duration (s)'])$rowNumber" $duration
        }
        Set-CellString $Document $Namespaces "$($columns['Failure details'])$rowNumber" $failure
    }

    $unmapped = @($suite.Tests | Where-Object { -not $mapped.Contains($_.Name) })
    if ($unmapped.Count -gt 0) {
        Write-Warning "$($unmapped.Count) $($suite.Name) test result(s) did not map to an existing test-case row. Summary totals still include them."
    }
}

$rootPath = (Resolve-Path -LiteralPath $WorkbookPath).Path
$destinationPath = if ([string]::IsNullOrWhiteSpace($OutputWorkbookPath)) { $rootPath } else { [IO.Path]::GetFullPath($OutputWorkbookPath) }
$unitPath = Resolve-TrxPath $UnitTrxPath @('Unit/unit-tests.trx', 'unit-tests.trx', 'tests.trx') 'unit'
$integrationPath = Resolve-TrxPath $IntegrationTrxPath @('Integration/integration-tests.trx', 'integration-tests.trx') 'integration'
$uiPath = Resolve-TrxPath $UiTrxPath @('Ui/ui-tests.trx', 'UI/ui-tests.trx', 'ui-tests.trx') 'UI'

$runs = @(
    (Read-TrxRun $unitPath 'Unit'),
    (Read-TrxRun $integrationPath 'Integration'),
    (Read-TrxRun $uiPath 'Browser')
)
if (@($runs | Where-Object { $null -ne $_.Path }).Count -eq 0) { throw 'No TRX files were found; the summary was not changed.' }

if ($destinationPath -ne $rootPath) {
    $destinationDirectory = Split-Path -Parent $destinationPath
    New-Item -ItemType Directory -Force -Path $destinationDirectory | Out-Null
    Copy-Item -LiteralPath $rootPath -Destination $destinationPath -Force
}

$archive = [System.IO.Compression.ZipFile]::Open($destinationPath, [System.IO.Compression.ZipArchiveMode]::Update)
try {
    $sheetMap = (Get-WorksheetEntryMap $archive).Map
    foreach ($requiredSheet in @('Run Summary', 'Execution Results', 'Unit and Integration Results')) {
        if (-not $sheetMap.ContainsKey($requiredSheet)) { throw "Required worksheet is missing: $requiredSheet" }
    }
    $sharedStrings = @(Get-SharedStrings $archive)

    $summaryDocument = New-XmlDocument (Get-ZipEntryText $archive $sheetMap['Run Summary'])
    $summaryNamespaces = [System.Xml.XmlNamespaceManager]::new($summaryDocument.NameTable)
    $summaryNamespaces.AddNamespace('x', $script:SpreadsheetNamespace)
    $uiDocument = New-XmlDocument (Get-ZipEntryText $archive $sheetMap['Execution Results'])
    $uiNamespaces = [System.Xml.XmlNamespaceManager]::new($uiDocument.NameTable)
    $uiNamespaces.AddNamespace('x', $script:SpreadsheetNamespace)
    $unitIntegrationDocument = New-XmlDocument (Get-ZipEntryText $archive $sheetMap['Unit and Integration Results'])
    $unitIntegrationNamespaces = [System.Xml.XmlNamespaceManager]::new($unitIntegrationDocument.NameTable)
    $unitIntegrationNamespaces.AddNamespace('x', $script:SpreadsheetNamespace)

    $runByName = @{}; foreach ($run in $runs) { $runByName[$run.Name] = $run }
    Set-CaseSheetResults $uiDocument $uiNamespaces $sharedStrings 'Automation source' { param($caseId) $runByName['Browser'] } 'Execution Results'
    Set-CaseSheetResults $unitIntegrationDocument $unitIntegrationNamespaces $sharedStrings 'Test / scenario' {
        param($caseId)
        if ($caseId.StartsWith('UT-', [StringComparison]::OrdinalIgnoreCase)) { $runByName['Unit'] }
        else { $runByName['Integration'] }
    } 'Unit and Integration Results'

    $finishedRuns = @($runs | Where-Object { $null -ne $_.Finished } | Sort-Object Finished)
    $executionDate = $finishedRuns[-1].Finished.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture) + ' (local)'
    $availableNames = @($runs | Where-Object { $null -ne $_.Path } | ForEach-Object Name)
    $allResults = @($runs | Where-Object { $null -ne $_.Path })
    $total = [int](($allResults | Measure-Object -Property Total -Sum).Sum)
    $passed = [int](($allResults | Measure-Object -Property Passed -Sum).Sum)
    $failed = [int](($allResults | Measure-Object -Property Failed -Sum).Sum)
    $skipped = [int](($allResults | Measure-Object -Property Skipped -Sum).Sum)
    $executed = $passed + $failed
    $passRate = if ($executed -eq 0) { 0.0 } else { $passed / [double]$executed }
    $summaryText = "Automated results: $($runByName['Unit'].Total) unit + $($runByName['Integration'].Total) integration + $($runByName['Browser'].Total) browser checks = $total total, $passed passed, $failed failed, $skipped skipped."

    Set-CellString $summaryDocument $summaryNamespaces 'B5' $executionDate
    Set-CellString $summaryDocument $summaryNamespaces 'B6' $Configuration
    Set-CellString $summaryDocument $summaryNamespaces 'B7' 'Unit, Integration, and UiTests'
    Set-CellString $summaryDocument $summaryNamespaces 'B8' $Target
    Set-CellString $summaryDocument $summaryNamespaces 'B9' 'Playwright Chromium'
    $sourceText = @(
        if ($null -ne $runByName['Unit'].Path) { "Unit: $([IO.Path]::GetFileName($runByName['Unit'].Path))" } else { 'Unit: Not run' }
        if ($null -ne $runByName['Integration'].Path) { "Integration: $([IO.Path]::GetFileName($runByName['Integration'].Path))" } else { 'Integration: Not run' }
        if ($null -ne $runByName['Browser'].Path) { "Browser: $([IO.Path]::GetFileName($runByName['Browser'].Path))" } else { 'Browser: Not run' }
    ) -join '; '
    Set-CellString $summaryDocument $summaryNamespaces 'B10' "TRX results ($sourceText)"
    Set-CellString $summaryDocument $summaryNamespaces 'A12' $summaryText
    Set-CellNumber $summaryDocument $summaryNamespaces 'E5' $total
    Set-CellNumber $summaryDocument $summaryNamespaces 'E6' $passed
    Set-CellNumber $summaryDocument $summaryNamespaces 'E7' $failed
    Set-CellNumber $summaryDocument $summaryNamespaces 'E8' $skipped
    Set-CellNumber $summaryDocument $summaryNamespaces 'E9' $passRate

    $workbookDocument = New-XmlDocument (Get-ZipEntryText $archive 'xl/workbook.xml')
    $workbookNamespaces = [System.Xml.XmlNamespaceManager]::new($workbookDocument.NameTable)
    $workbookNamespaces.AddNamespace('x', $script:SpreadsheetNamespace)
    $calculation = $workbookDocument.SelectSingleNode('/x:workbook/x:calcPr', $workbookNamespaces)
    if ($null -eq $calculation) {
        $calculation = $workbookDocument.CreateElement('calcPr', $script:SpreadsheetNamespace)
        [void]$workbookDocument.DocumentElement.AppendChild($calculation)
    }
    $calculation.SetAttribute('calcMode', 'auto')
    $calculation.SetAttribute('fullCalcOnLoad', '1')
    $calculation.SetAttribute('forceFullCalc', '1')

    Set-ZipEntryText $archive $sheetMap['Run Summary'] $summaryDocument.OuterXml
    Set-ZipEntryText $archive $sheetMap['Execution Results'] $uiDocument.OuterXml
    Set-ZipEntryText $archive $sheetMap['Unit and Integration Results'] $unitIntegrationDocument.OuterXml
    Set-ZipEntryText $archive 'xl/workbook.xml' $workbookDocument.OuterXml
}
finally {
    $archive.Dispose()
}

Write-Host "Updated QA workbook: $destinationPath"
Write-Host "Execution date: $executionDate | Total: $total | Passed: $passed | Failed: $failed | Skipped: $skipped | Pass rate (executed only): $([Math]::Round($passRate * 100, 1))%"
