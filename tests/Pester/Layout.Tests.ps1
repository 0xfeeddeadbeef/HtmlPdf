BeforeDiscovery {
    $pageSizes = [ordered]@{
        A5     = 420, 595
        A4     = 595, 842
        A3     = 842, 1191
        B5     = 499, 708
        B4     = 709, 1001
        JISB5  = 516, 729
        JISB4  = 729, 1032
        Letter = 612, 792
        Legal  = 612, 1008
        Ledger = 792, 1224
    }

    $PageSizeCases = foreach ($size in $pageSizes.Keys) {
        $width, $height = $pageSizes[$size]
        @{ Size = $size; Orientation = 'Portrait'; Width = $width; Height = $height }
        @{ Size = $size; Orientation = 'Landscape'; Width = $height; Height = $width }
    }
}

Describe 'Out-Pdf page layout' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Common.ps1')
    }

    AfterAll {
        Remove-TestEnvironment
    }

    Context 'One image per page (H2)' {
        It 'puts each small image on a page of its own' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png, wide.png, wide.png

            $info = Get-PdfInfo $out
            $info.PageCount | Should -Be 3
            foreach ($page in $info.Pages) {
                $page.Images.Count | Should -Be 1
            }
        }

        It 'puts the image after a tall image on a page of its own' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page tall.png, wide.png

            $info = Get-PdfInfo $out
            $info.PageCount | Should -Be 2
            foreach ($page in $info.Pages) {
                $page.Images.Count | Should -Be 1
                Test-ImageInsidePage $page $page.Images[0] | Should -BeTrue
            }
        }

        It 'creates six pages from six portrait images' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page (, 'portrait.png' * 6)
            (Get-PdfInfo $out).PageCount | Should -Be 6
        }
    }

    Context 'Images fit on the page (H2)' {
        It '<Image> is fully visible on <Size> <Orientation>' -TestCases @(
            @{ Image = 'tall.png'; Size = 'A4'; Orientation = 'Portrait' }
            @{ Image = 'phone.png'; Size = 'A4'; Orientation = 'Portrait' }
            @{ Image = 'scan.png'; Size = 'Letter'; Orientation = 'Portrait' }
            @{ Image = 'scan.png'; Size = 'A4'; Orientation = 'Landscape' }
            @{ Image = 'banner.png'; Size = 'A4'; Orientation = 'Portrait' }
        ) {
            param($Image, $Size, $Orientation)

            $out = New-OutputPath
            Out-Pdf -Path $out -Page $Image -Size $Size -Orientation $Orientation

            $info = Get-PdfInfo $out
            $info.PageCount | Should -Be 1
            $page = $info.Pages[0]
            $page.Images.Count | Should -Be 1
            $placed = $page.Images[0]
            Test-ImageInsidePage $page $placed | Should -BeTrue
            [math]::Abs(($placed.Width / $placed.Height) - ($placed.PixelWidth / $placed.PixelHeight)) | Should -BeLessThan 0.01
        }

        It 'does not enlarge images smaller than the page' {
            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png

            # 400 x 200 px at 0.75 pt per px, as pdfHTML rendered it.
            $placed = (Get-PdfInfo $out).Pages[0].Images[0]
            [math]::Round($placed.Width, 2) | Should -Be 300
            [math]::Round($placed.Height, 2) | Should -Be 150
        }
    }

    Context 'Page size (M2)' {
        It 'creates <Size> <Orientation> pages of <Width> x <Height> pt' -TestCases $PageSizeCases {
            param($Size, $Orientation, $Width, $Height)

            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png -Size $Size -Orientation $Orientation

            $page = (Get-PdfInfo $out).Pages[0]
            [math]::Abs($page.Width - $Width) | Should -BeLessOrEqual 1
            [math]::Abs($page.Height - $Height) | Should -BeLessOrEqual 1
        }
    }

    Context 'Title (M1)' {
        It 'stores the title verbatim' {
            $title = 'A & B </title><img src="http://example.invalid/x.png"/> %%SIZE%% %%ORIENTATION%%'
            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png -Title $title
            (Get-PdfInfo $out).Title | Should -BeExactly $title
        }

        It 'does not interpret the title as markup' {
            $tallUri = ([uri](Join-Path $Root 'tall.png')).AbsoluteUri
            $title = "</title><img src=""$tallUri""/><title>"
            $out = New-OutputPath
            Out-Pdf -Path $out -Page wide.png -Title $title

            $info = Get-PdfInfo $out
            ($info.Pages | ForEach-Object { $_.Images.Count } | Measure-Object -Sum).Sum | Should -Be 1
            $info.Pages[0].Images[0].PixelHeight | Should -Be 200
        }
    }
}
