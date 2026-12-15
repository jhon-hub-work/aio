# One-line install. Downloads the source, builds AIO with the C# compiler in Windows, installs it.
#   irm https://raw.githubusercontent.com/jhon-hub-work/aio/main/install.ps1 | iex
# No administrator rights. Nothing else to install first. Remove it in Settings > Apps.
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue' # the progress bar makes downloads very slow in Windows PowerShell
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    if (Get-Process Aio -ErrorAction SilentlyContinue) { throw 'Close all AIO windows. Then run the command again.' }

    $temp = Join-Path ([IO.Path]::GetTempPath()) ('aio-install-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $temp | Out-Null
    try {
        Write-Host 'Downloading AIO...'
        Invoke-WebRequest 'https://github.com/jhon-hub-work/aio/archive/refs/heads/main.zip' -OutFile "$temp\aio.zip" -UseBasicParsing
        Expand-Archive -LiteralPath "$temp\aio.zip" -DestinationPath $temp
        Write-Host 'Building AIO...'
        powershell -NoProfile -ExecutionPolicy Bypass -File "$temp\aio-main\app\build.ps1"
        if ($LASTEXITCODE -ne 0) { throw 'AIO could not be built.' }
        Write-Host 'Installing AIO...'
        $done = Start-Process "$temp\aio-main\app\Aio.exe" -ArgumentList '--install' -Wait -PassThru
        if ($done.ExitCode -ne 0) { throw 'AIO could not be installed.' }
        Write-Host 'AIO is installed. Open it from the Start menu.'
    }
    finally {
        Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}
