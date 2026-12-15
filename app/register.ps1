# Tells Windows what a .aio is (your user only): type name, icon, the app that opens it,
# an entry under Default apps, and AIO in Start search. -Remove undoes it.
param([switch]$Remove)
$classes = 'HKCU:\Software\Classes'
$exe = "$PSScriptRoot\Aio.exe"
$shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\AIO.lnk"

function Set-Value($key, $name, $value) {
    if (-not (Test-Path $key)) { New-Item $key -Force | Out-Null } # -Force on an existing key would empty it
    Set-ItemProperty -LiteralPath $key -Name $name -Value $value
}

if ($Remove) {
    Remove-Item "$classes\.aio", "$classes\Aio.File", 'HKCU:\Software\AIO' -Recurse -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\RegisteredApplications' -Name AIO -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $shortcut -ErrorAction SilentlyContinue
} else {
    if (-not (Test-Path $exe)) { throw "Build first: $PSScriptRoot\build.ps1" }
    Set-Value "$classes\.aio" '(default)' 'Aio.File'
    Set-Value "$classes\.aio" 'Content Type' 'application/x-aio'
    Set-Value "$classes\.aio\OpenWithProgids" 'Aio.File' ''
    Set-Value "$classes\Aio.File" '(default)' 'AIO file'
    Set-Value "$classes\Aio.File\DefaultIcon" '(default)' "`"$exe`",0"
    Set-Value "$classes\Aio.File\shell\open\command" '(default)' "`"$exe`" `"%1`""
    Set-Value 'HKCU:\Software\AIO\Capabilities' 'ApplicationName' 'AIO'
    Set-Value 'HKCU:\Software\AIO\Capabilities' 'ApplicationDescription' 'One file, the right format for every upload box'
    Set-Value 'HKCU:\Software\AIO\Capabilities\FileAssociations' '.aio' 'Aio.File'
    Set-Value 'HKCU:\Software\RegisteredApplications' 'AIO' 'Software\AIO\Capabilities'
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    $link.TargetPath = $exe
    $link.Save()
}

# tell Explorer to redraw icons and file types now
Add-Type -Namespace Aio -Name Shell -MemberDefinition '[DllImport("shell32.dll")] public static extern void SHChangeNotify(int e, int f, System.IntPtr a, System.IntPtr b);'
[Aio.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
"Done."
