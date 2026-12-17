param([switch]$SiteOnly)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
function Invoke-ReleaseGit {
    $result = & git @args
    if ($LASTEXITCODE -ne 0) {throw "Git failed: $($args[0])"}
    $result
}
if ((Invoke-ReleaseGit branch --show-current) -ne 'main') {throw 'Open main before publishing'}
$expected='https://github.com/Munis886/tashkilot.git'
if ((Invoke-ReleaseGit remote get-url --push origin) -ne $expected -or
    (Invoke-ReleaseGit remote get-url origin) -ne $expected) {throw 'Unexpected origin'}
if (Invoke-ReleaseGit diff --cached --name-only) {throw 'Review staged changes first'}
Invoke-ReleaseGit fetch origin main
if ((Invoke-ReleaseGit rev-parse HEAD) -ne (Invoke-ReleaseGit rev-parse origin/main)) {throw 'Review local and remote commits before publishing'}
$files=@('.gitattributes','.github/workflows/sync.yml','.gitignore','.vscode/tasks.json','netlify.toml','App.cs','Sync.cs','Roles.cs','Notices.cs','Yangiliklar.txt','Build.ps1','Publish.ps1','Deploy.ps1','Qollanma.md','public/index.html','public/app.js','public/_headers','public/release.txt','public/package.bin','sync-site/bundle/records.mjs','sync-site/functions/records.mjs','sync-site/github.mjs','sync-site/github.test.mjs')
$unexpected=Invoke-ReleaseGit ls-files | Where-Object {$_ -cnotin $files}
if ($unexpected) {throw "Unexpected tracked files: $unexpected"}
if (Invoke-ReleaseGit diff --name-only HEAD -- sync-site/functions/records.mjs sync-site/github.mjs) {
    $tool=Get-ChildItem "$env:LOCALAPPDATA\npm-cache\_npx\*\node_modules\.bin\esbuild.cmd" | Where-Object {Test-Path (Join-Path $_.Directory.Parent.FullName '@netlify/blobs')} | Select-Object -First 1
    if (!$tool) {throw 'esbuild and @netlify/blobs required to update the function'}
    $env:NODE_PATH=$tool.Directory.Parent.FullName
    & $tool.FullName sync-site/functions/records.mjs --bundle --platform=node --format=esm --target=node20 --minify --outfile=sync-site/bundle/records.mjs
    if ($LASTEXITCODE) {throw 'Bundle failed'}
}
node sync-site/github.test.mjs
if ($LASTEXITCODE) {throw 'Sync tests failed'}
node --check public/app.js
if ($LASTEXITCODE) {throw 'Website validation failed'}
$release=(Get-Content public/release.txt -Raw).Trim().Split('|')
if ($release.Length -ne 4 -or $release[1] -ne (Get-FileHash public/package.bin).Hash -or $release[2] -ne (Get-FileHash Tashkilotlar-Plus.exe).Hash) {throw 'Release mismatch'}
$check=Start-Process .\Tashkilotlar-Plus.exe -ArgumentList '/verify-package' -WindowStyle Hidden -Wait -PassThru
if ($check.ExitCode) {throw 'Package verification failed'}
if ($SiteOnly) {
    $siteFiles=@('.vscode/tasks.json','Publish.ps1','Deploy.ps1','Qollanma.md','public/index.html','public/app.js','public/_headers','netlify.toml')
    if (Invoke-ReleaseGit diff --name-only HEAD -- public/package.bin public/release.txt) {throw 'Publish the new application package first'}
    Invoke-ReleaseGit add -- $siteFiles
} else {
    Invoke-ReleaseGit add -f -- $files
}
if (Compare-Object ($files|Sort-Object) (Invoke-ReleaseGit ls-files|Sort-Object)) {throw 'Unexpected staged files'}
$message=if($SiteOnly){'Update website and VS Code deployment tasks'}else{"Publish Tashkilotlar Plus $($release[0]) through GitHub"}
Invoke-ReleaseGit commit -m $message
Invoke-ReleaseGit push origin HEAD:main
$sha=Invoke-ReleaseGit rev-parse HEAD
Write-Host "GitHub main $sha"
Write-Host 'Waiting for automatic Netlify deployment...'
$url='https://f95023c31890.netlify.app/'
$web=New-Object Net.WebClient
function Get-DeployError([string]$commit) {
    # Optional diagnostic only. Publishing always goes through GitHub.
    try {
        $config=Get-Content (Join-Path $env:APPDATA 'netlify\Config\config.json') -Raw | ConvertFrom-Json
        $token=$config.users.($config.userId).auth.token
        if (!$token) {return}
        $headers=@{Authorization="Bearer $token"}
        $deploys=Invoke-RestMethod 'https://api.netlify.com/api/v1/sites/22b0e5d7-e7c4-4885-bc60-f95023c31890/deploys?per_page=5' -Headers $headers -TimeoutSec 8
        $latest=$deploys | Where-Object commit_ref -eq $commit | Select-Object -First 1
        if ($latest.state -eq 'error') {return "Netlify: $($latest.error_message)"}
    } catch {return}
}
for ($i=0;$i -lt 48;$i++) {
    Start-Sleep -Seconds 5
    if ($i % 4 -eq 0) {
        $failure=Get-DeployError $sha
        if ($failure) {throw "GitHub push succeeded ($sha). $failure. Check https://app.netlify.com/projects/f95023c31890/deploys"}
    }
    try {
        if ($web.DownloadString($url+'deploy.txt?t='+[DateTime]::UtcNow.Ticks).Trim() -ne $sha) {continue}
        if ($web.DownloadString($url+'release.txt').Trim() -ne ($release -join '|')) {continue}
        $data=$web.DownloadData($url+'package.bin?v='+$release[0])
        if ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($data)).Replace('-','') -eq $release[1]) {
            Write-Host "Netlify verified: $url v$($release[0])"
            return
        }
    } catch [Net.WebException] {continue}
}
throw "GitHub push succeeded. Netlify verification timed out for $sha"
