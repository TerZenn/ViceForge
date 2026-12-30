$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$version=([xml](Get-Content -Raw ViceForge.csproj)).Project.PropertyGroup.Version
$feed=@()
if(Test-Path obj/feed){$feed=@('--source','obj/feed')}
dotnet publish ViceForge.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.14 -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:EnableSingleFileAnalyzer=false -p:UseSharedCompilation=false -p:DebugType=None "-p:RestorePackagesPath=$PSScriptRoot\obj\packages" -o Builds/$version @feed
if($LASTEXITCODE){throw 'Publish failed'}
Move-Item -LiteralPath "Builds/$version/ViceForge.exe" -Destination "Builds/$version/Vice Forge Launcher.exe" -Force
