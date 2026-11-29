BeforeDiscovery {
    # Missing mandatory parameters can only be tested without prompting, i.e. in a -NonInteractive session.
    $NonInteractive = [bool]([Environment]::GetCommandLineArgs() -match '^-noni')
}

Describe 'Out-Pdf parameter binding' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Common.ps1')
    }

    AfterAll {
        Remove-TestEnvironment
    }

    Context 'Output path (H1)' {
        It 'accepts the output path positionally' {
            $out = New-OutputPath
            Out-Pdf $out -Page wide.png
            (Get-PdfInfo $out).PageCount | Should -Be 1
        }

        It 'accepts the output path positionally with pipeline input' {
            $out = New-OutputPath
            Get-Item -LiteralPath (Join-Path $Root 'wide.png') | Out-Pdf $out
            (Get-PdfInfo $out).PageCount | Should -Be 1
        }

        It 'requires an output path' -Skip:(-not $NonInteractive) {
            $r = Invoke-OutPdf @{ Page = 'wide.png' }
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'MissingMandatoryParameter,HtmlPdf.OutPdfCommand'
        }
    }

    Context 'Pipeline input (H4)' {
        It 'never takes the output path from pipeline objects' -Skip:(-not $NonInteractive) {
            $hash = (Get-FileHash -LiteralPath (Join-Path $Root '1.png')).Hash
            $r = Invoke-OutPdf @{ Title = 'x' } -InputObject (Resolve-Path wide.png, 1.png)
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'MissingMandatoryParameter,HtmlPdf.OutPdfCommand'
            (Get-FileHash -LiteralPath (Join-Path $Root '1.png')).Hash | Should -Be $hash
        }

        It 'does not take title, size or orientation from pipeline objects' {
            $out = New-OutputPath
            [pscustomobject]@{
                PSPath      = Join-Path $Root 'wide.png'
                Title       = 'From pipeline'
                Size        = 'A3'
                Orientation = 'Landscape'
            } | Out-Pdf -Path $out

            $info = Get-PdfInfo $out
            $info.Title | Should -BeNullOrEmpty
            [math]::Round($info.Pages[0].Width) | Should -Be 595
            [math]::Round($info.Pages[0].Height) | Should -Be 842
        }

        It 'binds files piped from Get-ChildItem by full path' {
            # Windows PowerShell 5.1 turns directory-enumerated FileInfo objects into bare file names.
            $out = New-OutputPath
            Push-Location -LiteralPath ([IO.Path]::GetTempPath())
            try {
                Get-ChildItem -LiteralPath $Root -Filter 'wide.png' | Out-Pdf -Path $out
            }
            finally {
                Pop-Location
            }

            (Get-PdfInfo $out).PageCount | Should -Be 1
        }

        It 'binds piped files literally' {
            $out = New-OutputPath
            Get-Item -LiteralPath (Join-Path $Root '[1].png') | Out-Pdf -Path $out
            (Get-PdfInfo $out).Pages[0].Images[0].PixelWidth | Should -Be 120
        }

        It 'accepts strings and files mixed in the pipeline' {
            $out = New-OutputPath
            @('wide.png', (Get-Item -LiteralPath (Join-Path $Root 'tall.png')), 'portrait.png') | Out-Pdf $out

            $info = Get-PdfInfo $out
            ($info.Pages | ForEach-Object { $_.Images[0].PixelHeight }) -join ',' | Should -Be '200,2000,400'
        }

        It 'rejects pages given both on the command line and through the pipeline' {
            $out = New-OutputPath
            $r = Invoke-OutPdf @{ Path = $out; Page = 'wide.png' } -InputObject (Get-Item -LiteralPath (Join-Path $Root 'tall.png'))
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'PagesFromCommandLineAndPipeline,HtmlPdf.OutPdfCommand'
            Test-Path -LiteralPath $out | Should -BeFalse
        }
    }

    Context '-PassThru (L3)' {
        It 'returns the created file with -PassThru' {
            $out = New-OutputPath
            $result = Out-Pdf -Path $out -Page wide.png -PassThru
            $result | Should -BeOfType System.IO.FileInfo
            $result.FullName | Should -Be $out
        }

        It 'writes nothing to the pipeline without -PassThru' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png | Should -BeNullOrEmpty
        }
    }
}
