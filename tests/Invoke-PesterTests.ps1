#Requires -Version 5.1
<#
.SYNOPSIS
    Runs the Pester suite against the built HtmlPdf module.

.DESCRIPTION
    Builds the solution (unless -NoBuild is given), then runs the tests in tests/Pester in a new,
    non-interactive PowerShell process, so the module's assemblies are never loaded into the calling
    session and never lock the build output.

.EXAMPLE
    ./tests/Invoke-PesterTests.ps1                      # PowerShell 7, Release build

.EXAMPLE
    ./tests/Invoke-PesterTests.ps1 -Edition Desktop     # Windows PowerShell 5.1, net472 build
#>
[CmdletBinding()]
param(
    # Which PowerShell runs the tests: 'Core' (pwsh) or 'Desktop' (Windows PowerShell 5.1).
    [ValidateSet('Core', 'Desktop')]
    [string] $Edition = 'Core',

    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    # Module directory to test. Defaults to the build output that matches the PowerShell version.
    [string] $ModulePath,

    # Test files or directories to run. Defaults to all tests in tests/Pester.
    [string[]] $TestPath = (Join-Path $PSScriptRoot 'Pester'),

    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path $PSScriptRoot -Parent
$powershell = if ($Edition -eq 'Core') { 'pwsh' } else { 'powershell' }

function Invoke-PowerShell([string] $Script) {
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Script))
    & $powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand $encoded
}

if (-not $NoBuild) {
    dotnet build (Join-Path $repositoryRoot 'HtmlPdf.slnx') --configuration $Configuration
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed with exit code $LASTEXITCODE."
    }
}

if (-not $ModulePath) {
    $targetFramework = 'net472'
    if ($Edition -eq 'Core') {
        $version = Invoke-PowerShell '$v = $PSVersionTable.PSVersion; "$($v.Major).$($v.Minor)"'
        $targetFramework = switch ($version) {
            '7.4' { 'net8.0' }
            '7.5' { 'net9.0' }
            '7.6' { 'net10.0' }
            '7.7' { 'net11.0' }
            default { throw "PowerShell $version is not supported." }
        }
    }

    $ModulePath = Join-Path $repositoryRoot "HtmlPdf/bin/$Configuration/$targetFramework"
}

$probeName = if ([IO.Path]::DirectorySeparatorChar -eq '\') { 'PdfProbe.exe' } else { 'PdfProbe' }
$probe = Join-Path $repositoryRoot "tests/PdfProbe/bin/$Configuration/net10.0/$probeName"
foreach ($required in (Join-Path $ModulePath 'HtmlPdf.psd1'), $probe) {
    if (-not (Test-Path -LiteralPath $required)) {
        throw "'$required' does not exist. Build the solution first."
    }
}

$env:HTMLPDF_MODULE_PATH = (Resolve-Path -LiteralPath $ModulePath).ProviderPath
$env:HTMLPDF_PROBE_PATH = $probe
$env:HTMLPDF_TEST_PATH = ($TestPath | ForEach-Object { (Resolve-Path -LiteralPath $_).ProviderPath }) -join [IO.Path]::PathSeparator

Write-Host "Testing $env:HTMLPDF_MODULE_PATH with $powershell"
Invoke-PowerShell @'
$ErrorActionPreference = 'Stop'
Import-Module Pester -MinimumVersion 5.5.0
$configuration = New-PesterConfiguration
$configuration.Run.Path = $env:HTMLPDF_TEST_PATH -split [IO.Path]::PathSeparator
$configuration.Run.Exit = $true
$configuration.Output.Verbosity = 'Detailed'
Invoke-Pester -Configuration $configuration
'@
exit $LASTEXITCODE
