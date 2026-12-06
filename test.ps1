$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Path out -Force | Out-Null
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /win32icon:assets\orbital.ico /resource:assets\orbital-header.png,OrbitalHeader /resource:LICENSE,LICENSE /main:RecoveryTest /out:out\RecoveryTest.exe /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.IO.Compression.dll LayoutPreview.cs Orbital.cs tests\Recovery.cs
    if ($LASTEXITCODE) { throw 'Test compilation failed.' }
    & .\out\RecoveryTest.exe
    if ($LASTEXITCODE) { throw 'Recovery test failed.' }
} finally { Pop-Location }
