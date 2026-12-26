# Builds dist\Flipside.exe: one file that runs on any 64-bit Windows 10 (2004 or newer) or Windows 11 PC, with nothing else to install.
# Not compressed on purpose: a compressed file uses more than twice the memory while it runs.
# Needs the .NET 10 SDK: https://dotnet.microsoft.com/download
$here = Split-Path $MyInvocation.MyCommand.Path
dotnet publish "$here\src\Flipside.csproj" -c Release -r win-x64 -o "$here\dist" --self-contained true `
  -p:SelfContained=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=false `
  -p:DebugType=none -p:DebugSymbols=false "-p:PathMap=$here=Flipside" -v q -nologo -clp:NoSummary
if ($LASTEXITCODE -eq 0) { Get-Item "$here\dist\Flipside.exe" | Select-Object Name, Length }

# The installer, with Flipside.exe packed inside
if ($LASTEXITCODE -eq 0) { & "$here\installer\build.ps1" }
