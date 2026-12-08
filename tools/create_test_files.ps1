param(
    [string]$Target = (Join-Path $PSScriptRoot 'test_files'),
    [ValidateRange(1, 50)][int]$FilesPerCategory = 2,
    [ValidateRange(1, 1024)][int]$MaxFileSizeKB = 8,
    [switch]$SkipPartialFiles,
    [switch]$SkipCollisionExample,
    [switch]$AllowDownloadsFolder
)

$ErrorActionPreference = 'Stop'
$targetPath = [System.IO.Path]::GetFullPath($Target)
$downloadsPath = [System.IO.Path]::GetFullPath((Join-Path $env:USERPROFILE 'Downloads')).TrimEnd('\')
if (!$AllowDownloadsFolder -and $targetPath.TrimEnd('\').Equals($downloadsPath, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'For safety, test files are not written directly into Downloads. Choose another target or pass -AllowDownloadsFolder.'
}

New-Item -ItemType Directory -Force -Path $targetPath | Out-Null
$runId = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$created = [System.Collections.Generic.List[string]]::new()

$categories = [ordered]@{
    Documents = @('.pdf', '.docx', '.xlsx', '.pptx', '.txt', '.csv')
    Compressed = @('.zip', '.7z', '.tar', '.gz')
    Program = @('.exe', '.msi', '.bat', '.py', '.jar')
    Music = @('.mp3', '.wav', '.flac', '.m4a')
    Video = @('.mp4', '.mkv', '.avi', '.mov')
    Others = @('.png', '.jpg', '.dat', '.unmapped', '')
}

function New-RandomFile([string]$Path) {
    $size = Get-Random -Minimum 1 -Maximum ($MaxFileSizeKB + 1)
    $bytes = [byte[]]::new($size * 1024)
    $random.GetBytes($bytes)
    [System.IO.File]::WriteAllBytes($Path, $bytes)
    $created.Add($Path)
}

foreach ($category in $categories.Keys) {
    for ($i = 1; $i -le $FilesPerCategory; $i++) {
        $extensions = $categories[$category]
        $extension = $extensions[(Get-Random -Minimum 0 -Maximum $extensions.Count)]
        $name = '{0}_{1}_{2:D2}{3}' -f $category, $runId, $i, $extension
        New-RandomFile (Join-Path $targetPath $name)
    }
}

if (!$SkipPartialFiles) {
    foreach ($suffix in @('.zip.crdownload', '.mp4.part', '.pdf.tmp', '.7z.idman')) {
        New-RandomFile (Join-Path $targetPath ("unfinished_{0}{1}" -f $runId, $suffix))
    }
}

if (!$SkipCollisionExample) {
    $collisionName = "collision_$runId.txt"
    $documents = Join-Path $targetPath 'Documents'
    New-Item -ItemType Directory -Force -Path $documents | Out-Null
    New-RandomFile (Join-Path $documents $collisionName)
    New-RandomFile (Join-Path $targetPath $collisionName)
}

$random.Dispose()
Write-Host "Created $($created.Count) test files in: $targetPath"
Write-Host 'Files contain random bytes; the sorter uses extensions. Point the sorter UI at this folder to test it.'
Write-Host 'The pre-existing Documents collision file is intentional; the root copy should sort with a (1) suffix.'
if (!$SkipPartialFiles) { Write-Host 'Partial-download fixtures are intentional and should remain in the root.' }
