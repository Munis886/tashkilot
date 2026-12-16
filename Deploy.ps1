param([version]$Version,[string]$Notes)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if (!$Version) {
    $current=[version]((Invoke-RestMethod 'https://f95023c31890.netlify.app/release.txt').Split('|')[0])
    $Version=[version]::new($current.Major,$current.Minor,($current.Build+1))
}
Write-Host "Building Tashkilotlar Plus $Version"
& .\Build.ps1 -Version $Version -Notes $Notes -Publish
