param([switch]$Test, [string]$OutputDirectory = 'publish')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if ($Test -and -not (Test-Path -LiteralPath (Join-Path $root 'tests\Tests.cs') -PathType Leaf)) {
    throw 'The optional local test suite is not present. Run .\build.ps1 without -Test to build the viewer.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 before building.' }
$publish = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $root $OutputDirectory }
New-Item -ItemType Directory -Force -Path $publish | Out-Null
$versionSource = Get-Content -LiteralPath (Join-Path $root 'src\AppInfo.cs') -Raw
$version = [regex]::Match($versionSource, 'const string Version = "([^"]+)"').Groups[1].Value
if (-not $version) { throw 'Missing application version.' }
$icon = Join-Path $root 'assets\AnnotationViewer.ico'
if (-not (Test-Path -LiteralPath $icon -PathType Leaf)) { throw 'Missing build input: assets\AnnotationViewer.ico' }
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -Filter '*.cs' | Sort-Object FullName | ForEach-Object FullName)
$common = @('/nologo', '/codepage:65001', '/optimize+', '/warn:4', '/warnaserror+',
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll', '/reference:System.Web.Extensions.dll',
    ('/win32icon:' + $icon), ('/win32manifest:' + (Join-Path $root 'app.manifest')),
    ('/resource:' + (Join-Path $root 'assets\logo.png') + ',MedVision.logo.png'))
$exe = Join-Path $publish 'AnnotationViewer.exe'
& $compiler @common /target:winexe "/out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed.' }
Copy-Item -LiteralPath (Join-Path $root 'App.config') -Destination ($exe + '.config') -Force
$versioned = Join-Path $publish "AnnotationViewerV$version.exe"
Copy-Item -LiteralPath $exe -Destination $versioned -Force
Copy-Item -LiteralPath ($exe + '.config') -Destination ($versioned + '.config') -Force
if ($Test) {
    $testExe = Join-Path $publish 'AnnotationViewer.Tests.exe'
    $tests = @(Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Filter '*.cs' | ForEach-Object FullName)
    & $compiler @common /target:exe /main:MedVision.AnnotationViewer.Tests "/out:$testExe" @sources @tests
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $testExe (Join-Path $root 'qa')
    if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }
}
Write-Host "Built $versioned"
