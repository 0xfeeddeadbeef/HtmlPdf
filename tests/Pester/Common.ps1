# Shared setup for the Out-Pdf Pester suite. Dot-source it from a BeforeAll block:
#
#   BeforeAll { . (Join-Path $PSScriptRoot 'Common.ps1') }
#   AfterAll  { Remove-TestEnvironment }
#
# HTMLPDF_MODULE_PATH (module directory) and HTMLPDF_PROBE_PATH (PdfProbe executable) must be set;
# tests/Invoke-PesterTests.ps1 sets both.

if (-not $env:HTMLPDF_MODULE_PATH -or -not $env:HTMLPDF_PROBE_PATH) {
    throw 'HTMLPDF_MODULE_PATH and HTMLPDF_PROBE_PATH must be set. Run the suite with tests/Invoke-PesterTests.ps1.'
}

$ModuleDirectory = $env:HTMLPDF_MODULE_PATH
$Probe = $env:HTMLPDF_PROBE_PATH
Import-Module (Join-Path $ModuleDirectory 'HtmlPdf.psd1') -ErrorAction Stop

$Root = Join-Path ([IO.Path]::GetTempPath()) ('HtmlPdfTests-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $Root

# Every image has a distinct pixel size, so tests can tell from the PDF which file was embedded.
$imageSizes = [ordered]@{
    'wide.png'     = 400, 200
    'tall.png'     = 400, 2000
    'banner.png'   = 3000, 300
    'portrait.png' = 300, 400
    'phone.png'    = 1170, 2532   # phone screenshot
    'scan.png'     = 1240, 1754   # A4 page scanned at 150 dpi
    '1.png'        = 100, 100
    '[1].png'      = 120, 80
    'g%41h.png'    = 140, 70
    'a b.png'      = 101, 51
    'e#f.png'      = 102, 52
    'x;y.png'      = 104, 54
    'c%20d.png'    = 105, 55
    '50%.png'      = 106, 56
}
$imageSizes["$([char]0xF6).png"] = 103, 53

$probeArguments = @('png')
foreach ($name in $imageSizes.Keys) {
    $probeArguments += (Join-Path $Root $name), $imageSizes[$name][0], $imageSizes[$name][1]
}

& $Probe @probeArguments
if ($LASTEXITCODE -ne 0) {
    throw 'PdfProbe failed to create the test images.'
}

[IO.File]::WriteAllText((Join-Path $Root 'fake.png'), 'This is a text file, not an image.')
[IO.File]::WriteAllBytes((Join-Path $Root 'badhdr.png'), [byte[]]((0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A) + [Text.Encoding]::ASCII.GetBytes('not a valid PNG')))
[IO.File]::WriteAllBytes((Join-Path $Root 'fake.jpg'), [byte[]]((0xFF, 0xD8, 0xFF, 0xE0) + [Text.Encoding]::ASCII.GetBytes('not a valid JPEG')))
$null = New-Item -ItemType Directory -Path (Join-Path $Root 'wdir')

Push-Location -LiteralPath $Root

function Remove-TestEnvironment {
    Pop-Location
    Remove-Item -LiteralPath $Root -Recurse -Force -ErrorAction SilentlyContinue
}

# Returns a path for a new PDF in an empty directory of its own.
function New-OutputPath {
    param([string] $Name = 'out.pdf')

    $directory = Join-Path $Root ('out-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $directory
    Join-Path $directory $Name
}

# Page count, title, page sizes and image placement (in points) of a PDF.
function Get-PdfInfo {
    param([Parameter(Mandatory)] [string] $Path)

    $json = & $Probe inspect $Path
    if ($LASTEXITCODE -ne 0) {
        throw "PdfProbe could not inspect '$Path'."
    }

    $json | ConvertFrom-Json
}

function Test-ImageInsidePage {
    param($Page, $Image, [double] $Tolerance = 0.5)

    $Image.Width -gt 0 -and $Image.Height -gt 0 -and
    $Image.X -ge -$Tolerance -and $Image.Y -ge -$Tolerance -and
    ($Image.X + $Image.Width) -le ($Page.Width + $Tolerance) -and
    ($Image.Y + $Image.Height) -le ($Page.Height + $Tolerance)
}

# Runs Out-Pdf and captures its output, all error records, and the terminating error (if any).
function Invoke-OutPdf {
    param(
        [Parameter(Mandatory)] [hashtable] $Parameters,
        [object[]] $InputObject
    )

    $captured = $null
    $result = [pscustomobject]@{ Output = $null; Errors = @(); Terminating = $null }
    try {
        if ($PSBoundParameters.ContainsKey('InputObject')) {
            $result.Output = $InputObject | Out-Pdf @Parameters -ErrorAction SilentlyContinue -ErrorVariable captured
        }
        else {
            $result.Output = Out-Pdf @Parameters -ErrorAction SilentlyContinue -ErrorVariable captured
        }
    }
    catch {
        $result.Terminating = $_
    }

    $result.Errors = @($captured | Where-Object { $_ -is [System.Management.Automation.ErrorRecord] })
    $result
}
