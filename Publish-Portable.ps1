$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$feed=@()
if(Test-Path obj/feed){$feed=@('--source','obj/feed')}
dotnet publish ViceForge.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.14 -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:EnableSingleFileAnalyzer=false -p:UseSharedCompilation=false -p:DebugType=None "-p:RestorePackagesPath=$PSScriptRoot\obj\packages" -o Portable/1.0.27 @feed
if($LASTEXITCODE){throw 'Publish failed'}
Move-Item -LiteralPath "Portable/1.0.27/ViceForge.exe" -Destination "Portable/1.0.27/Vice Forge Launcher.exe" -Force
