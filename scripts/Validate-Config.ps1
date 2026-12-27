param(
    [string]$MainPath = "Main.cs",
    [string]$IniPath = "Config/ApexTactics.ini"
)
$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath $MainPath -Raw
$ini = Get-Content -LiteralPath $IniPath
$sections = @{}
$current = ''
foreach ($line in $ini) {
    $text = $line.Trim()
    if ($text -match '^\[([^\]]+)\]$') {
        $current = $Matches[1]
        if ($sections.ContainsKey($current)) { throw "Duplicate INI section: $current" }
        $sections[$current] = @{}
    } elseif ($current -and $text -match '^([^;#=\s]+)\s*=') {
        $key = $Matches[1]
        if ($sections[$current].ContainsKey($key)) { throw "Duplicate INI key: [$current] $key" }
        $sections[$current][$key] = $true
    }
}
$patterns = @(
    '_ini\.Read(?:Boolean|Single|Int32|String)\("([^"]+)",\s*"([^"]+)"',
    'IniHelper\.ReadKey\(_ini,\s*"([^"]+)",\s*"([^"]+)"',
    '_ini\.Write\("([^"]+)",\s*"([^"]+)"'
)
$checked = 0
$missing = @()
foreach ($pattern in $patterns) {
    foreach ($hit in [regex]::Matches($source, $pattern)) {
        $section = $hit.Groups[1].Value
        $key = $hit.Groups[2].Value
        $checked++
        if (-not $sections.ContainsKey($section) -or -not $sections[$section].ContainsKey($key)) {
            $missing += "[$section] $key"
        }
    }
}
if ($checked -lt 80) { throw "Suspiciously few static INI keys validated: $checked" }
if ($missing.Count -gt 0) { throw "Missing INI settings: $($missing -join ', ')" }
Write-Host "Validated $checked source INI read/write references against $IniPath."
