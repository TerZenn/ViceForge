# PowerShell 7 on the signing PC. Only the signed JSON belongs in the public repo.
param([Parameter(Mandatory)][string]$InputFile,[switch]$Initialize)
$ErrorActionPreference='Stop'
$keyPath=Join-Path $PSScriptRoot 'LauncherCatalog.key'
$signer=[Security.Cryptography.ECDsa]::Create()
$signer.KeySize=256
try {
 if($Initialize){
  $stream=[IO.File]::Open($keyPath,[IO.FileMode]::CreateNew)
  try {$stream.Write([Security.Cryptography.ProtectedData]::Protect($signer.ExportPkcs8PrivateKey(),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser))} finally {$stream.Dispose()}
 }
 $raw=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
 $n=0
 $signer.ImportPkcs8PrivateKey($raw,[ref]$n)
 $public=[Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
 $payload=Get-Content -Raw -LiteralPath $InputFile|ConvertFrom-Json -AsHashtable|ConvertTo-Json -Depth 12 -Compress
 $signature=[Convert]::ToBase64String($signer.SignData([Text.Encoding]::UTF8.GetBytes($payload),[Security.Cryptography.HashAlgorithmName]::SHA256))
 $json='{"payload":'+$payload+',"signature":"'+$signature+'"}'
 [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'obj'))|Out-Null
 [IO.File]::WriteAllText((Join-Path $PSScriptRoot 'obj/launchers.json'),$json)
 Write-Output $public
} finally {$signer.Dispose()}
