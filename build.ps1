$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    New-Item -ItemType Directory -Path out -Force | Out-Null
    & $compiler /nologo /win32icon:assets\orbital.ico /resource:assets\orbital-header.png,OrbitalHeader /resource:LICENSE,LICENSE /target:winexe /optimize+ /out:out\Orbital.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll LayoutPreview.cs Orbital.cs
    if ($LASTEXITCODE) { throw 'Compilation failed.' }
} finally { Pop-Location }
