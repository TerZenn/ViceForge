# Run on the signing PC after the final build. Add only the output comment to the release body.
$ErrorActionPreference='Stop'
$version=([xml](Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ViceForge.csproj'))).Project.PropertyGroup.Version
$file=Get-Item -LiteralPath (Join-Path $PSScriptRoot "Builds/$version/Vice Forge Launcher.exe")
if($file.VersionInfo.ProductVersion -ne $version -or $file.VersionInfo.ProductName -ne 'Vice Forge Launcher'){throw 'Wrong release executable'}
$hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$payload=[Text.Encoding]::UTF8.GetBytes("ViceForge/win-x64/v1`nv$version`nVice.Forge.Launcher.exe`n$($file.Length)`n$hash")
$key=[Security.Cryptography.ECDsa]::Create()
$raw=$null
try {
 $raw=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'LauncherCatalog.key')),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
 $n=0
 $key.ImportPkcs8PrivateKey($raw,[ref]$n)
 $public=[Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
 if(!(Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'LauncherCatalog.cs')).Contains($public)){throw 'Signing key mismatch'}
 $signature=$key.SignData($payload,[Security.Cryptography.HashAlgorithmName]::SHA256)
 if(!$key.VerifyData($payload,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256)){throw 'Signature verification failed'}
 "<!-- ViceForge-Signature: $([Convert]::ToBase64String($signature)) -->"
}finally{
 if($raw){[Array]::Clear($raw,0,$raw.Length)}
 $key.Dispose()
}
