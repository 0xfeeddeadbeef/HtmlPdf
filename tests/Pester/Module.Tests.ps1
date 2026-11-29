BeforeDiscovery {
    $IsCore = $PSVersionTable.PSEdition -eq 'Core'
}

Describe 'HtmlPdf module' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Common.ps1')
    }

    AfterAll {
        Remove-TestEnvironment
    }

    It 'does not ship PowerShell itself (M7)' {
        # Windows PowerShell ignores -Include together with -LiteralPath, so filter explicitly.
        Get-ChildItem -LiteralPath $ModuleDirectory -Recurse -File |
            Where-Object { $_.Name -in 'System.Management.Automation.dll', 'pwrshplugin.dll' -or $_.Name -like 'Microsoft.PowerShell.*.dll' } |
            Should -BeNullOrEmpty
    }

    It 'declares Out-Pdf as a cmdlet in the manifest (L8)' {
        $manifest = Test-ModuleManifest -Path (Join-Path $ModuleDirectory 'HtmlPdf.psd1')
        $manifest.ExportedCmdlets.Keys | Should -Contain 'Out-Pdf'
        $manifest.ExportedFunctions.Keys | Should -BeNullOrEmpty
    }

    It 'loads its dependencies into a private load context (L7)' -Skip:(-not $IsCore) {
        Out-Pdf -Path (New-OutputPath) -Page wide.png

        $kernel = @([AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq 'itext.kernel' })
        $kernel | Should -Not -BeNullOrEmpty
        foreach ($assembly in $kernel) {
            [System.Runtime.Loader.AssemblyLoadContext]::GetLoadContext($assembly) |
                Should -Not -Be ([System.Runtime.Loader.AssemblyLoadContext]::Default)
        }
    }

    Context 'Assembly resolution on Windows PowerShell (M9)' -Skip:$IsCore {
        BeforeAll {
            Out-Pdf -Path (New-OutputPath) -Page wide.png
        }

        It 'does not hand its dependencies to other components' {
            # The whole suite passing on Windows PowerShell shows the module's own references still resolve.
            $dll = Get-ChildItem -LiteralPath $ModuleDirectory -Recurse -Filter 'BouncyCastle.Cryptography.dll' | Select-Object -First 1
            $shipped = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName)
            { [Reflection.Assembly]::Load($shipped.FullName) } | Should -Throw
        }
    }
}
