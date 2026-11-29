Describe 'Out-Pdf error handling' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Common.ps1')
    }

    AfterAll {
        Remove-TestEnvironment
    }

    Context 'Unreadable images (H3)' {
        It 'rejects <Page> and creates no PDF' -TestCases @(
            @{ Page = 'fake.png' }    # a text file
            @{ Page = 'badhdr.png' }  # PNG signature followed by garbage
            @{ Page = 'fake.jpg' }    # JPEG marker followed by garbage
        ) {
            param($Page)

            $out = New-OutputPath
            $r = Invoke-OutPdf @{ Path = $out; Page = 'wide.png', $Page, '1.png' }

            $invalid = @($r.Errors | Where-Object { $_.FullyQualifiedErrorId -eq 'InvalidImage,HtmlPdf.OutPdfCommand' })
            $invalid.Count | Should -Be 1
            $invalid[0].CategoryInfo.Category | Should -Be 'InvalidData'
            $invalid[0].TargetObject | Should -Be (Join-Path $Root $Page)
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'ConversionFailed,HtmlPdf.OutPdfCommand'
            Test-Path -LiteralPath $out | Should -BeFalse
        }

        It 'leaves no partial or temporary files behind (M6)' {
            $out = New-OutputPath
            $null = Invoke-OutPdf @{ Path = $out; Page = 'wide.png', 'fake.png' }
            Get-ChildItem -LiteralPath (Split-Path $out -Parent) -Force | Should -BeNullOrEmpty
        }
    }

    Context 'Missing input (L1)' {
        It 'reports that no pages were given' {
            $r = Invoke-OutPdf @{ Path = (New-OutputPath) }
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'NoPagesSpecified,HtmlPdf.OutPdfCommand'
            $r.Terminating.CategoryInfo.Category | Should -Be 'InvalidArgument'
        }
    }

    Context '-WhatIf' {
        It 'does not create the file' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png -WhatIf
            Test-Path -LiteralPath $out | Should -BeFalse
        }
    }
}
