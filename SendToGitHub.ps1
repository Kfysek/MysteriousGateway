param([string]$Message, [switch]$Preview)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    function Invoke-ProjectGit {
        $result = & git --no-optional-locks @args
        if ($LASTEXITCODE -ne 0) { throw "Git failed: $args" }
        $result
    }
    if ((Invoke-ProjectGit branch --show-current) -ne 'main' -or
        (Invoke-ProjectGit remote get-url --push origin) -ne 'https://github.com/Kfysek/MysteriousGateway.git') {
        throw 'Expected Kfysek/MysteriousGateway on main.'
    }
    if (Invoke-ProjectGit diff --cached --name-only) { throw 'Review staged files in GitHub Desktop first.' }
    if ((Invoke-ProjectGit rev-parse HEAD) -ne (Invoke-ProjectGit rev-parse origin/main)) {
        throw 'Sync with origin/main in GitHub Desktop first.'
    }
    $files = @(Invoke-ProjectGit ls-files --modified --others --exclude-standard --deduplicate |
        Where-Object { $_ -match '^([\w.-]+\.(cs|xaml|csproj)|README\.md|\.gitignore|SendToGitHub\.ps1|Checks/[\w.-]+\.(cs|csproj)|\.github/workflows/lite\.yml)$' })
    if (!$files.Count) { Write-Host 'No matching changes.'; return }
    Write-Host 'Files for origin/main:'
    $files | ForEach-Object { Write-Host "  $_" }
    if ($Preview) { return }
    if (!$Message) { $Message = Read-Host 'Opis zmian' }
    if (![string]::IsNullOrWhiteSpace($Message) -and (Read-Host 'Commit + push na main? Wpisz TAK') -ceq 'TAK') {
        & dotnet run --project Checks -c Release
        if ($LASTEXITCODE) { throw 'Tests failed.' }
        & dotnet build MysteriousGateway.csproj -c Release
        if ($LASTEXITCODE) { throw 'Build failed.' }
        Invoke-ProjectGit add -- @files
        Invoke-ProjectGit commit -m $Message --only -- @files
        Invoke-ProjectGit push origin main
    }
} finally { Pop-Location }
