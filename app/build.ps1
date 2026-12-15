# Builds Aio.exe with the C# compiler that ships with Windows. Nothing to install.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$meta = "$env:WINDIR\System32\WinMetadata" # Windows' own PDF renderer
$helper = Get-ChildItem "$PSScriptRoot\..\extension" -File | ForEach-Object { "/resource:$($_.FullName),helper.$($_.Name)" }
& $csc /nologo /target:winexe "/out:$PSScriptRoot\Aio.exe" "/win32icon:$PSScriptRoot\aio.ico" $helper `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.dll `
    "/r:$meta\Windows.Data.winmd" "/r:$meta\Windows.Foundation.winmd" "/r:$meta\Windows.Storage.winmd" `
    "$PSScriptRoot\Aio.cs" "$PSScriptRoot\Window.cs" "$PSScriptRoot\Preview.cs" "$PSScriptRoot\Program.cs"
exit $LASTEXITCODE
