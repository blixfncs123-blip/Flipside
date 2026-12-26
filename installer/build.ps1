# Packs dist\Flipside.exe into dist\Flipside-Setup.exe. It uses the C# compiler that comes with Windows, so there is nothing else to install.
$here = Split-Path $MyInvocation.MyCommand.Path; $root = Split-Path $here; $exe = "$root\dist\Flipside.exe"; $tmp = "$root\dist\setup"; $ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $tmp | Out-Null
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $version = (Get-Item $exe).VersionInfo.FileVersion
$in = [IO.File]::OpenRead($exe); $out = [IO.File]::Create("$tmp\flipside.gz"); $gz = New-Object IO.Compression.GZipStream $out, ([IO.Compression.CompressionLevel]::Optimal); $in.CopyTo($gz, 1MB); $gz.Dispose(); $out.Dispose(); $in.Dispose()
[IO.File]::WriteAllText("$tmp\flipside.txt", (Get-FileHash $exe -Algorithm SHA256).Hash.ToLower() + ' ' + (Get-Item $exe).Length)
[IO.File]::WriteAllText("$tmp\Info.cs", "using System.Reflection; [assembly: AssemblyVersion(`"$version`")] [assembly: AssemblyFileVersion(`"$version`")] [assembly: AssemblyProduct(`"Flipside`")] [assembly: AssemblyTitle(`"Flipside installer`")] [assembly: AssemblyCompany(`"Flipside Studios`")]")
$with = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', "/win32icon:$root\src\Flipside.ico", "/win32manifest:$here\Setup.manifest", "/resource:$root\src\Logo.png,logo.png", "/r:$net\WPF\PresentationFramework.dll", "/r:$net\WPF\PresentationCore.dll", "/r:$net\WPF\WindowsBase.dll", "/r:$net\System.Xaml.dll", "$here\Setup.cs", "$tmp\Info.cs")
& "$net\csc.exe" "/out:$tmp\Uninstall.exe" $with; if ($LASTEXITCODE) { throw 'The uninstaller did not build.' }
& "$net\csc.exe" "/out:$root\dist\Flipside-Setup.exe" "/resource:$tmp\flipside.gz,flipside.gz" "/resource:$tmp\flipside.txt,flipside.txt" "/resource:$tmp\Uninstall.exe,uninstall.exe" $with; if ($LASTEXITCODE) { throw 'The installer did not build.' }
Remove-Item $tmp -Recurse -Force; Get-Item "$root\dist\Flipside-Setup.exe" | Select-Object Name, Length
