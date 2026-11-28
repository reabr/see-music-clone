<#
.SYNOPSIS
    Developer only: Python environment with the original Transkun, used to re-export the ONNX
    models with tools/export-transkun-onnx.py. The app itself needs no Python.

.DESCRIPTION
    Creates a private Python environment in %LOCALAPPDATA%\SeeMusicClone\transkun-env and installs
    PyTorch (CPU) and Transkun V2 (MIT licence) into it. The app's "Piano - best (Transkun)" mode
    uses this environment. About 1 GB on disk; needs Python 3.10-3.12 and internet access.

    Transkun's 'ncls' dependency is only used for its training/evaluation code and needs a C++
    compiler on Windows, so Transkun is installed without it.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\setup-transkun.ps1
#>
[CmdletBinding()]
param(
    # Python used to create the environment. Defaults to the 'py' launcher, then 'python'.
    [string]$Python,

    # Where to create the environment. The app looks in the default location; for another
    # location, point the app at <folder>\Scripts\python.exe when it asks.
    [string]$EnvironmentFolder = (Join-Path $env:LOCALAPPDATA 'SeeMusicClone\transkun-env')
)

$ErrorActionPreference = 'Stop'
$envDir = $EnvironmentFolder

# PyTorch contains very deep file paths. Without Windows long-path support, a long environment
# path pushes them past the 260-character limit and pip fails with "No such file or directory".
$longPaths = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\FileSystem' -ErrorAction SilentlyContinue).LongPathsEnabled
if ($longPaths -ne 1 -and $envDir.Length -gt 80) {
    Write-Warning "The environment path is $($envDir.Length) characters and Windows long paths are off; PyTorch may fail to install. Use -EnvironmentFolder with a shorter path, e.g. C:\tk-env."
}

if (-not $Python) {
    if (Get-Command py -ErrorAction SilentlyContinue) { $Python = 'py'; $pyArgs = @('-3') }
    elseif (Get-Command python -ErrorAction SilentlyContinue) { $Python = 'python'; $pyArgs = @() }
    else { throw 'Python 3.10-3.12 was not found. Install it from https://www.python.org and run this script again.' }
} else { $pyArgs = @() }

Write-Host "Creating Python environment in $envDir ..."
& $Python @pyArgs -m venv $envDir
if ($LASTEXITCODE -ne 0) { throw 'Could not create the Python environment.' }

$venvPython = Join-Path $envDir 'Scripts\python.exe'

# truststore makes pip use the Windows certificate store, which helps on networks that inspect HTTPS.
Write-Host 'Upgrading pip ...'
& $venvPython -m pip install --upgrade pip truststore
if ($LASTEXITCODE -ne 0) { throw 'pip upgrade failed. Check your internet connection.' }

Write-Host 'Installing PyTorch (CPU) and Transkun runtime dependencies ... (several minutes)'
& $venvPython -m pip install torch torchaudio numpy scipy soxr moduleconf pretty-midi mir-eval "setuptools<81"
if ($LASTEXITCODE -ne 0) { throw 'Installing PyTorch or dependencies failed.' }

Write-Host 'Installing Transkun ...'
& $venvPython -m pip install --no-deps transkun
if ($LASTEXITCODE -ne 0) { throw 'Installing Transkun failed.' }

Write-Host 'Checking the installation ...'
& $venvPython -c "import torch, torchaudio, transkun, moduleconf, scipy, soxr; print('Transkun ready, torch', torch.__version__)"
if ($LASTEXITCODE -ne 0) { throw 'The Transkun environment does not import correctly.' }

Write-Host ''
Write-Host "Done. Add 'pip install onnx onnxruntime onnxscript', then run tools\export-transkun-onnx.py."
