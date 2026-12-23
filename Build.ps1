param([Parameter(Mandatory=$true)][version]$Version,[switch]$Publish,[string]$Notes)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$site='https://tashkilot.vercel.app/'
if($Publish){
 $current=(Invoke-RestMethod ($site+'release.txt') -ErrorAction Stop).Split('|')[0]
 if($Version -le [version]$current){throw 'Increase the version number'}
}
$existing=@(Get-Content Yangiliklar.txt -Encoding UTF8 | Where-Object { $_.StartsWith("$Version|") })
if(!$existing.Count -and [string]::IsNullOrWhiteSpace($Notes)){
 $Notes=Read-Host "What changed in $Version? Enter a user-facing description"
}
if(![string]::IsNullOrWhiteSpace($Notes)){
 $lines=@(Get-Content Yangiliklar.txt -Encoding UTF8 | Where-Object { $_ -and !$_.StartsWith("$Version|") })
 $lines+="$Version|"+($Notes.Trim() -replace '[\r\n]+',' / ')
 Set-Content Yangiliklar.txt -Value $lines -Encoding UTF8
}elseif(!$existing.Count){throw 'Release notes are empty'}
$rsa=[Security.Cryptography.RSACryptoServiceProvider]::new()
$rsa.PersistKeyInCsp=$false
$rsa.FromXmlString((Get-Content private/sign.xml -Raw))
$sha=[Security.Cryptography.SHA256]::Create()
$key=$sha.ComputeHash([Text.Encoding]::UTF8.GetBytes((Get-Content Yuklab-olish-kaliti.txt -Raw).Trim()))
$adminKey=(Get-Content private/Administrator-kaliti.txt -Raw).Trim()
if([string]::IsNullOrWhiteSpace($adminKey)){throw 'Administrator key is missing'}
$adminHash=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes("Bearer "+$adminKey))).Replace('-','').ToLowerInvariant()
$source='static class Release { public const string Number="'+$Version+'", PublicKey="'+$rsa.ToXmlString($false)+'", Key="'+[Convert]::ToBase64String($key)+'", AdminHash="'+$adminHash+'"; }'
Set-Content private/Release.cs $source -Encoding ASCII
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001 /target:winexe /win32icon:assets\logo.ico /out:BuildCandidate.exe /resource:Yangiliklar.txt,notes /resource:Asos.xlsx,data /resource:mahalla.xml,mahalla /resource:public\index.html,web-index.html /resource:public\app.js,web-app.js /r:System.Web.dll /r:System.Web.Extensions.dll /r:System.Security.dll /r:System.Xml.Linq.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll App.cs Sync.cs Roles.cs Notices.cs ReportImport.cs LanServer.cs ServerApp.cs private\Release.cs
if($LASTEXITCODE){throw 'Build failed'}
function Test-Program($arg){
 $p=Start-Process .\BuildCandidate.exe -ArgumentList $arg -WindowStyle Hidden -Wait -PassThru
 if($p.ExitCode){throw "Test failed $arg"}
}
Test-Program '/test'
Copy-Item .\BuildCandidate.exe .\Tashkilotlar-Server.exe -Force
$bytes=[IO.File]::ReadAllBytes("$pwd\BuildCandidate.exe")
$aes=[Security.Cryptography.Aes]::Create()
$aes.Key=$key
[byte[]]$packed=$aes.IV+$aes.CreateEncryptor().TransformFinalBlock($bytes,0,$bytes.Length)
[IO.File]::WriteAllBytes("$pwd\public\package.bin",$packed)
function Get-Digest($bytes){[BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')}
$msg="$Version|$(Get-Digest $packed)|$(Get-Digest $bytes)"
$sig=$rsa.SignData([Text.Encoding]::UTF8.GetBytes($msg),'SHA256')
[IO.File]::WriteAllText("$pwd\public\release.txt",$msg+'|'+[Convert]::ToBase64String($sig))
Test-Program '/verify-package'
[IO.File]::Replace("$pwd\BuildCandidate.exe","$pwd\Tashkilotlar-Plus.exe","$pwd\private\previous.exe")
if($Publish){
 & ./Publish.ps1
}
