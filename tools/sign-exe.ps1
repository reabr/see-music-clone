param(
    [Parameter(Mandatory = $true)]
    [string]$Path
)

# Signs an executable with Authenticode using the code-signing certificate passed in the
# SIGN_PFX_BASE64 (a base64 .pfx including its private key) and SIGN_PFX_PASSWORD
# environment variables. Without SIGN_PFX_BASE64 the file is left unsigned, so local and
# fork builds keep working.

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Path)) {
    throw "File to sign not found: $Path"
}

if (-not $env:SIGN_PFX_BASE64) {
    Write-Host "No code-signing certificate configured (SIGN_PFX_BASE64); leaving $Path unsigned."
    exit 0
}

$signtool = Get-ChildItem -Path "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if (-not $signtool) {
    throw 'signtool.exe was not found; install the Windows SDK signing tools.'
}

$pfx = Join-Path ([IO.Path]::GetTempPath()) ("codesign-" + [Guid]::NewGuid().ToString('N') + '.pfx')
[IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:SIGN_PFX_BASE64))
try {
    $signArgs = @('sign', '/fd', 'SHA256', '/f', $pfx, '/tr', 'http://timestamp.digicert.com', '/td', 'SHA256')
    if ($env:SIGN_PFX_PASSWORD) {
        $signArgs += @('/p', $env:SIGN_PFX_PASSWORD)
    }
    $signArgs += $Path

    & $signtool.FullName @signArgs
    if ($LASTEXITCODE -ne 0) {
        throw "signtool sign failed with exit code $LASTEXITCODE"
    }
    Write-Host "Signed $Path"
}
finally {
    Remove-Item -LiteralPath $pfx -Force -ErrorAction SilentlyContinue
}
