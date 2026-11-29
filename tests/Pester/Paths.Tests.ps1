Describe 'Out-Pdf path handling' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Common.ps1')
    }

    AfterAll {
        Remove-TestEnvironment
    }

    Context 'Output path (M3)' {
        It 'creates a new file whose name contains wildcard characters' {
            $directory = Split-Path (New-OutputPath) -Parent
            Out-Pdf -Path (Join-Path $directory 'r[1].pdf') -Page wide.png
            Test-Path -LiteralPath (Join-Path $directory 'r[1].pdf') | Should -BeTrue
        }

        It 'unescapes escaped wildcard characters' {
            $directory = Split-Path (New-OutputPath) -Parent
            Out-Pdf -Path (Join-Path $directory 'r`[2`].pdf') -Page wide.png
            (Get-ChildItem -LiteralPath $directory).Name | Should -Be 'r[2].pdf'
        }

        It 'creates the file named by -LiteralPath' {
            $directory = Split-Path (New-OutputPath) -Parent
            Out-Pdf -LiteralPath (Join-Path $directory 'r[3].pdf') -Page wide.png
            (Get-ChildItem -LiteralPath $directory).Name | Should -Be 'r[3].pdf'
        }

        It 'rejects a wildcard path that matches several files' {
            $directory = Split-Path (New-OutputPath) -Parent
            $null = New-Item -ItemType File -Path (Join-Path $directory 'a1.pdf'), (Join-Path $directory 'a2.pdf')
            $r = Invoke-OutPdf @{ Path = (Join-Path $directory 'a?.pdf'); Page = 'wide.png' }
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'OutputPathAmbiguous,HtmlPdf.OutPdfCommand'
            $r.Terminating.CategoryInfo.Category | Should -Be 'InvalidArgument'
        }

        It 'rejects an output path outside the file system' {
            # A provider-relative path must not end up relative to the process working directory.
            $directory = Split-Path (New-OutputPath) -Parent
            $saved = [Environment]::CurrentDirectory
            [Environment]::CurrentDirectory = $directory
            try {
                $r = Invoke-OutPdf @{ Path = 'Variable:\HtmlPdfTest.pdf'; Page = 'wide.png' }
            }
            finally {
                [Environment]::CurrentDirectory = $saved
            }

            $r.Terminating.FullyQualifiedErrorId | Should -Be 'OutputNotFileSystemPath,HtmlPdf.OutPdfCommand'
            $r.Terminating.CategoryInfo.Category | Should -Be 'InvalidArgument'
            Get-ChildItem -LiteralPath $directory | Should -BeNullOrEmpty
        }

        It 'reports a missing output directory' {
            $r = Invoke-OutPdf @{ Path = (Join-Path $Root 'missing\out.pdf'); Page = 'wide.png' }
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'OutputDirectoryNotFound,HtmlPdf.OutPdfCommand'
            $r.Terminating.CategoryInfo.Category | Should -Be 'ObjectNotFound'
        }

        It 'resolves a relative output path against the PowerShell location' {
            $directory = Split-Path (New-OutputPath) -Parent
            $saved = [Environment]::CurrentDirectory
            [Environment]::CurrentDirectory = [IO.Path]::GetTempPath()
            Push-Location -LiteralPath $directory
            try {
                Out-Pdf -Path relative.pdf -Page (Join-Path $Root 'wide.png')
            }
            finally {
                Pop-Location
                [Environment]::CurrentDirectory = $saved
            }

            Test-Path -LiteralPath (Join-Path $directory 'relative.pdf') | Should -BeTrue
        }
    }

    Context 'Existing output file (M6)' {
        It 'does not overwrite an existing file' {
            $out = New-OutputPath
            Set-Content -LiteralPath $out -Value 'original'
            $r = Invoke-OutPdf @{ Path = $out; Page = 'wide.png' }
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'OutputFileExists,HtmlPdf.OutPdfCommand'
            $r.Terminating.CategoryInfo.Category | Should -Be 'ResourceExists'
            Get-Content -LiteralPath $out | Should -Be 'original'
        }

        It 'overwrites an existing file with -Force' {
            $out = New-OutputPath
            Set-Content -LiteralPath $out -Value 'original'
            Out-Pdf -Path $out -Page wide.png -Force
            (Get-PdfInfo $out).PageCount | Should -Be 1
        }

        It 'never overwrites one of its input pages' {
            $page = New-OutputPath -Name 'page.png'
            Copy-Item -LiteralPath (Join-Path $Root 'wide.png') -Destination $page
            $hash = (Get-FileHash -LiteralPath $page).Hash
            $r = Invoke-OutPdf @{ Path = $page; Page = $page; Force = $true }
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'OutputIsInput,HtmlPdf.OutPdfCommand'
            (Get-FileHash -LiteralPath $page).Hash | Should -Be $hash
        }
    }

    Context 'Input pages (M4)' {
        It 'treats -LiteralPage values literally' {
            $out = New-OutputPath
            Out-Pdf -Path $out -LiteralPage '[1].png'
            (Get-PdfInfo $out).Pages[0].Images[0].PixelWidth | Should -Be 120
        }

        It 'treats -Page values as wildcard patterns' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page '[1].png'
            (Get-PdfInfo $out).Pages[0].Images[0].PixelWidth | Should -Be 100
        }

        It 'accepts escaped wildcard characters in -Page' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page '`[1`].png'
            (Get-PdfInfo $out).Pages[0].Images[0].PixelWidth | Should -Be 120
        }

        It 'skips directories matched by a wildcard' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page 'w*'
            $info = Get-PdfInfo $out
            $info.PageCount | Should -Be 1
            $info.Pages[0].Images[0].PixelHeight | Should -Be 200
        }

        It 'reports a wildcard that matches no files' {
            $out = New-OutputPath
            $r = Invoke-OutPdf @{ Path = $out; Page = 'nomatch*.png' }
            @($r.Errors.FullyQualifiedErrorId) | Should -Contain 'PageNotFound,HtmlPdf.OutPdfCommand'
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'PageResolutionFailed,HtmlPdf.OutPdfCommand'
            Test-Path -LiteralPath $out | Should -BeFalse
        }

        It 'reports every missing page' {
            $out = New-OutputPath
            $r = Invoke-OutPdf @{ Path = $out; Page = 'missing1.png', 'wide.png', 'missing2.png' }
            $notFound = @($r.Errors | Where-Object { $_.FullyQualifiedErrorId -eq 'PageNotFound,HtmlPdf.OutPdfCommand' })
            $notFound.TargetObject | Should -Be @('missing1.png', 'missing2.png')
            $notFound[0].CategoryInfo.Category | Should -Be 'ObjectNotFound'
            $r.Terminating.FullyQualifiedErrorId | Should -Be 'PageResolutionFailed,HtmlPdf.OutPdfCommand'
            Test-Path -LiteralPath $out | Should -BeFalse
        }

        It 'rejects a directory given as a literal page' {
            $r = Invoke-OutPdf @{ Path = (New-OutputPath); LiteralPage = 'wdir' }
            @($r.Errors.FullyQualifiedErrorId) | Should -Contain 'PageIsDirectory,HtmlPdf.OutPdfCommand'
        }

        It 'rejects pages outside the file system' {
            $r = Invoke-OutPdf @{ Path = (New-OutputPath); Page = 'Variable:\PSHOME' }
            @($r.Errors.FullyQualifiedErrorId) | Should -Contain 'PageNotFileSystemPath,HtmlPdf.OutPdfCommand'
        }

        It 'embeds a file whose name looks percent-encoded (M5)' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page 'g%41h.png'
            $info = Get-PdfInfo $out
            $info.PageCount | Should -Be 1
            $info.Pages[0].Images[0].PixelWidth | Should -Be 140
        }

        It 'embeds files with unusual names' {
            $names = 'a b.png', 'e#f.png', "$([char]0xF6).png", 'x;y.png', 'c%20d.png', '50%.png'
            $out = New-OutputPath
            Out-Pdf -Path $out -Page $names

            $info = Get-PdfInfo $out
            ($info.Pages | ForEach-Object { $_.Images[0].PixelWidth }) -join ',' | Should -Be '101,102,103,104,105,106'
        }
    }
}
