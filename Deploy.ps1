param([version]$Version,[string]$Notes)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$current=[version]((Invoke-RestMethod ('https://f95023c31890.netlify.app/release.txt?t='+[DateTime]::UtcNow.Ticks)).Split('|')[0])
$published=[version](((git show HEAD:public/release.txt) -join '').Split('|')[0])
if ($LASTEXITCODE) {throw 'Cannot determine the Git release version'}
if ($published -gt $current) {$current=$published}
if (!$Version) {
    $Version=[version]::new($current.Major,$current.Minor,($current.Build+1))
}
if ($Version -le $current) {throw "Choose a version newer than $current"}
Write-Host "Building Tashkilotlar Plus $Version"
& .\Build.ps1 -Version $Version -Notes $Notes -Publish
