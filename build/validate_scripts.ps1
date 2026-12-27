$ErrorActionPreference = "Stop"
$failed = 0
Get-ChildItem -Path $PSScriptRoot -Filter "*.ps1" | ForEach-Object {
    $errors = $null
    [System.Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$null, [ref]$errors) | Out-Null
    if ($errors -and $errors.Count -gt 0) {
        $failed++
        Write-Host ("SYNTAX ERROR in " + $_.Name)
        $errors | ForEach-Object { Write-Host ("  " + $_.Message + " (line " + $_.Extent.StartLineNumber + ")") }
    } else {
        Write-Host ("OK " + $_.Name)
    }
}
if ($failed -gt 0) { exit 1 }
