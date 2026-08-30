$ErrorActionPreference = "Stop"

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$msbuild = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
$outputFolder = Join-Path $projectRoot "dist"
$outputFile = Join-Path $outputFolder "CHC Review Studio.exe"

if (-not (Test-Path -LiteralPath $msbuild)) {
    throw "The Windows .NET Framework build tools were not found."
}

New-Item -ItemType Directory -Force -Path $outputFolder | Out-Null

$iconTool = Join-Path $projectRoot "obj\IconGenerator.exe"
$iconFile = Join-Path $projectRoot "chc-review.ico"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $iconTool) | Out-Null
& $compiler /nologo /target:exe /out:$iconTool /reference:System.dll /reference:System.Drawing.dll (Join-Path $projectRoot "IconGenerator.cs")
if ($LASTEXITCODE -ne 0) { throw "The application icon generator did not compile." }
& $iconTool $iconFile
if ($LASTEXITCODE -ne 0) { throw "The application icon could not be created." }

& $msbuild (Join-Path $projectRoot "CHCReviewStudio.csproj") /nologo /t:Rebuild /p:Configuration=Release /p:Platform=x86 /v:minimal
if ($LASTEXITCODE -ne 0) {
    throw "The application build failed."
}

if (Test-Path -LiteralPath $compiler) {
    $testFile = Join-Path $outputFolder "CHC Review Studio Tests.exe"
    & $compiler /nologo /target:exe /out:$testFile /reference:System.dll /reference:System.Core.dll /reference:System.Web.Extensions.dll /reference:System.Xml.dll /reference:System.Xml.Linq.dll /reference:C:\Windows\Microsoft.NET\Framework\v4.0.30319\WPF\WindowsBase.dll (Join-Path $projectRoot "Models.cs") (Join-Path $projectRoot "RubricData.cs") (Join-Path $projectRoot "ScoringEngine.cs") (Join-Path $projectRoot "ReviewStorage.cs") (Join-Path $projectRoot "SourceDocument.cs") (Join-Path $projectRoot "ScoringTests.cs")
    if ($LASTEXITCODE -ne 0) { throw "The automated checks did not compile." }
    & $testFile
    if ($LASTEXITCODE -ne 0) { throw "The automated checks failed." }
}

Write-Host "Built: $outputFile"
