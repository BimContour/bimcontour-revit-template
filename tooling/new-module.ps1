[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z_][A-Za-z0-9_]*$')]
    [string]$Name,

    [string]$PlatformName
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $hostProject = Get-ChildItem -Path src -Recurse -File -Filter '*Host.csproj' |
        Where-Object { $_.Name.EndsWith('.Revit.Host.csproj', [StringComparison]::OrdinalIgnoreCase) } |
        Select-Object -First 1
    if (-not $hostProject) { throw 'Cannot find src/*.Revit.Host.csproj. Run this script from a generated BimContour Revit template.' }

    if (-not $PlatformName) { $PlatformName = $hostProject.BaseName -replace '\.Revit\.Host$', '' }
    $projectName = "$PlatformName.Revit.$Name"
    $directory = Join-Path 'src' $projectName
    $projectPath = Join-Path $directory "$projectName.csproj"
    if (Test-Path $projectPath) { throw "$projectPath already exists." }

    & dotnet new bim-revit-module -n $Name --PlatformName $PlatformName -o $directory
    if ($LASTEXITCODE -ne 0) { throw 'dotnet new bim-revit-module failed. Install the templates with dotnet new install <template-repository>.' }

    $solution = Get-ChildItem -Path $root -Filter '*.slnx' -File | Select-Object -First 1
    if (-not $solution) { throw 'Cannot find the .slnx solution in the repository root.' }
    & dotnet sln $solution.FullName add $projectPath
    if ($LASTEXITCODE -ne 0) { throw 'dotnet sln add failed.' }

    # The host copies every referenced module next to its own DLL and discovers it at runtime.
    # Add the project reference once, preserving the existing manifest import and documentation items.
    $text = [IO.File]::ReadAllText($hostProject.FullName)
    $reference = '        <ProjectReference Include="..\' + $projectName + '\' + $projectName + '.csproj" />'
    if ($text.IndexOf(($projectName + '.csproj'), [StringComparison]::OrdinalIgnoreCase) -lt 0) {
        $reference += @"

        <Content Include="..\$projectName\docs-for-user\**\*.md"
                 LinkBase="docs-for-user\$Name"
                 CopyToOutputDirectory="PreserveNewest"
                 CopyToPublishDirectory="PreserveNewest"
                 PublishDirectory="docs-for-user\$Name"/>
"@
        $anchor = '        <ProjectReference Include="..\' + $PlatformName + '.Revit.Sample\' + $PlatformName + '.Revit.Sample.csproj"/>'
        if ($text.Contains($anchor)) {
            $text = $text.Replace($anchor, $reference + "`r`n" + $anchor)
        }
        else {
            $anchor = '    </ItemGroup>'
            $index = $text.IndexOf($anchor, [StringComparison]::Ordinal)
            if ($index -lt 0) { throw "Cannot find the ProjectReference ItemGroup in $($hostProject.Name)." }
            $text = $text.Insert($index, $reference + "`r`n")
        }
        [IO.File]::WriteAllText($hostProject.FullName, $text, [Text.UTF8Encoding]::new($false))
    }

    Write-Host "Module $projectName created, added to $($solution.Name), and referenced by $($hostProject.Name)."
    Write-Host "Run: make deploy REVIT=24"
}
finally {
    Pop-Location
}
