param([string]$OutputName = 'SerialAssistant-TX.exe')

$ErrorActionPreference = 'Stop'

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The .NET Framework 4.x C# compiler was not found.'
}

$sources = @('Program.cs', 'MainForm.cs', 'SerialConnection.cs', 'SerialProtocol.cs', 'SerialLogView.cs', 'ReceiveFramer.cs',
    'TxPresetStore.cs', 'TxPresetDialog.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$output = Join-Path $PSScriptRoot $OutputName
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'SerialAssistant.ico'

& $compiler /nologo /target:winexe /platform:anycpu /langversion:5 /codepage:65001 /optimize+ /warnaserror+ `
    /reference:System.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Runtime.Serialization.dll `
    "/win32icon:$icon" "/resource:$icon,SerialAssistant.AppIcon" `
    "/win32manifest:$manifest" "/out:$output" @sources
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE."
}

Write-Output $output
