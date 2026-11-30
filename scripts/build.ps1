param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.3.0')
$ErrorActionPreference = 'Stop'
$taskRepo = Split-Path $PSScriptRoot -Parent
$taskOutput = Join-Path $taskRepo "artifacts/CodexInterviewAssistant-$Version-win-x64"
$taskArchive = "$taskOutput.zip"
$taskStage = Join-Path (Join-Path $taskRepo 'artifacts') ('.stage-' + [guid]::NewGuid().ToString('N'))
Push-Location $taskRepo
try {
    dotnet test tests/InterviewAssistant.Tests -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    $taskApp = Join-Path $taskStage 'app'
    dotnet publish src/InterviewAssistant.Desktop -c Release -r win-x64 --self-contained true -p:Version=$Version -p:DebugType=None -o $taskApp --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    $taskLauncher = Join-Path $taskStage 'launcher'
    dotnet publish src/InterviewAssistant.Launcher -c Release -r win-x64 --self-contained true -p:Version=$Version -p:PublishSingleFile=true -p:PublishTrimmed=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $taskLauncher --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Launcher publish failed.' }
    $taskPackage = Join-Path $taskStage 'package'
    New-Item -ItemType Directory -Path $taskPackage | Out-Null
    Move-Item -LiteralPath $taskApp -Destination $taskPackage
    Copy-Item -LiteralPath (Join-Path $taskLauncher 'CodexInterviewAssistant.exe'),README.md,LICENSE,THIRD-PARTY-NOTICES.md -Destination $taskPackage
    Copy-Item -LiteralPath (Join-Path $taskRepo 'licenses') -Destination $taskPackage -Recurse
    New-Item -ItemType Directory -Path (Join-Path $taskPackage 'docs'),(Join-Path $taskPackage 'assets') | Out-Null
    Copy-Item -LiteralPath docs/VALIDATION.md,docs/release-notes.md -Destination (Join-Path $taskPackage 'docs')
    Copy-Item -LiteralPath (Join-Path $taskRepo 'assets/brand') -Destination (Join-Path $taskPackage 'assets') -Recurse
    Compress-Archive -Path "$taskPackage/*" -DestinationPath $taskArchive -Force
    Get-Item -LiteralPath $taskArchive
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $taskStage) {
        $taskResolvedStage = (Resolve-Path -LiteralPath $taskStage).Path
        $taskArtifactsRoot = (Resolve-Path -LiteralPath (Join-Path $taskRepo 'artifacts')).Path
        if ([IO.Path]::GetDirectoryName($taskResolvedStage) -eq $taskArtifactsRoot -and
            [IO.Path]::GetFileName($taskResolvedStage) -match '^\.stage-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $taskResolvedStage -Recurse -Force
        }
    }
}
