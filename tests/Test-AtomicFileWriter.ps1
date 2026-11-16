$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '..\Nanika\Services\AtomicFileWriter.cs'
Add-Type -Path $source
$writerType = [AppDomain]::CurrentDomain.GetAssemblies() |
    ForEach-Object { $_.GetType('Nanika.Services.AtomicFileWriter') } |
    Where-Object { $null -ne $_ } | Select-Object -First 1
$writeMethod = $writerType.GetMethod('WriteAllText')
$testDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('NanikaAtomicWrite-' + [guid]::NewGuid().ToString('N'))
[System.IO.Directory]::CreateDirectory($testDirectory) | Out-Null
$path = Join-Path $testDirectory 'memory.json'
function Write-TestFile([string]$content) {
    $arguments = [object[]]::new(2)
    $arguments[0] = [string]$path
    $arguments[1] = [string]$content
    $null = $writeMethod.Invoke($null, $arguments)
}
function Assert-True([bool]$condition, [string]$message) {
    if (-not $condition) { throw $message }
}
try {
    $original = '{"Affinity":123,"History":["한글 대화"],"PlannerItems":[]}'
    Write-TestFile $original
    Assert-True ([System.IO.File]::ReadAllText($path) -ceq $original) 'Initial save changed the content.'
    $bytes = [System.IO.File]::ReadAllBytes($path)
    Assert-True ($bytes[0] -eq 123) 'Unexpected UTF-8 BOM.'
    Write-Output 'PASS: initial save, Unicode and BOM-free UTF-8'

    $updated = '{"Affinity":124,"History":[],"PlannerItems":[]}'
    Write-TestFile $updated
    Assert-True ([System.IO.File]::ReadAllText($path) -ceq $updated) 'Replacement failed.'
    Write-Output 'PASS: existing file replacement'

    $lock = [System.IO.File]::Open($path, 'Open', 'Read', 'Read')
    try {
        $failed = $false
        try { Write-TestFile $original } catch { $failed = $true }
        Assert-True $failed 'Locked destination should reject replacement.'
        Assert-True ([System.IO.File]::ReadAllText($path) -ceq $updated) 'Failed save damaged existing content.'
        Assert-True (@(Get-ChildItem -LiteralPath $testDirectory -Filter '*.tmp').Count -eq 0) 'Temporary file was not cleaned up.'
    }
    finally { $lock.Dispose() }
    Write-Output 'PASS: failed replacement preserves data and cleans temporary file'

    Write-TestFile $original
    Assert-True ([System.IO.File]::ReadAllText($path) -ceq $original) 'Retry after unlocking failed.'
    Write-Output 'PASS: successful retry after unlocking'
}
finally {
    # 삭제 범위는 이 실행에서 생성한 임시 폴더의 개별 파일로 한정합니다.
    Get-ChildItem -LiteralPath $testDirectory -File | Remove-Item
    [System.IO.Directory]::Delete($testDirectory)
}
