param([string]$Version = '0.1.0')
$ErrorActionPreference = 'Stop'
$taskRepo = Split-Path $PSScriptRoot -Parent
$taskOutput = Join-Path $taskRepo "artifacts/CodexInterviewAssistant-$Version-win-x64"
$taskArchive = "$taskOutput.zip"
Push-Location $taskRepo
try {
    dotnet test tests/InterviewAssistant.Tests -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    dotnet publish src/InterviewAssistant.Desktop -c Release -r win-x64 --self-contained true -p:Version=$Version -o $taskOutput --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    Copy-Item -LiteralPath README.md,LICENSE,THIRD-PARTY-NOTICES.md -Destination $taskOutput
    Compress-Archive -Path "$taskOutput/*" -DestinationPath $taskArchive -Force
    Get-Item -LiteralPath $taskArchive
} finally { Pop-Location }
