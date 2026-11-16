<#
.SYNOPSIS
    Upload an EPUB to the self-hosted Calibre Content Server.

.DESCRIPTION
    The ONLY approved way for Claude (or anyone) to write to the Calibre library from this project.
    It can only ADD a book, or REPLACE the EPUB file of a book with the same title and author
    (calibredb --automerge overwrite). It never deletes books or edits metadata.

    Each setting is taken from the first place it's set:
      1. script parameter (-Server, -Library)
      2. environment variable (CALIBRE_SERVER_URL, CALIBRE_LIBRARY, CALIBRE_USERNAME, CALIBRE_PASSWORD, CALIBREDB_PATH)
      3. config/calibre.json (git-ignored; copy config/calibre.example.json to create it)
      4. built-in default (library "books", calibredb at D:\Calibre\calibredb.exe)
    The password is passed to calibredb via stdin, never on the command line.

.EXAMPLE
    .\scripts\calibre-upload.ps1 -Path "...\book (1 - 500).epub" -DryRun
    .\scripts\calibre-upload.ps1 -Path "...\book (1 - 500).epub"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,

    [string]$Server,

    [string]$Library,

    # Author to store in Calibre. Defaults to the EPUB's author; set this when the EPUB says "Unknown".
    [string]$Author,

    # Show what would happen (and whether a matching book already exists) without uploading.
    [switch]$DryRun,

    # By default the upload is refused when a book with the same title but a different author exists
    # (Calibre would add a duplicate instead of replacing it). Set this to upload anyway.
    [switch]$AllowDuplicate
)

$ErrorActionPreference = "Stop"

# Load config/calibre.json if present (git-ignored, holds the server address and login).
$configPath = Join-Path $PSScriptRoot "..\config\calibre.json"
$config = if (Test-Path $configPath) { Get-Content -Raw $configPath | ConvertFrom-Json } else { $null }

function Resolve-Setting([string]$ParamValue, [string]$EnvName, [string]$ConfigName, [string]$Default) {
    if ($ParamValue) { return $ParamValue }
    $envValue = [Environment]::GetEnvironmentVariable($EnvName)
    if ($envValue) { return $envValue }
    if ($config -and $config.$ConfigName) { return [string]$config.$ConfigName }
    return $Default
}

$Server    = Resolve-Setting $Server  "CALIBRE_SERVER_URL" "serverUrl"     ""
$Library   = Resolve-Setting $Library "CALIBRE_LIBRARY"    "library"       "books"
$username  = Resolve-Setting ""       "CALIBRE_USERNAME"   "username"      ""
$password  = Resolve-Setting ""       "CALIBRE_PASSWORD"   "password"      ""
$calibredb = Resolve-Setting ""       "CALIBREDB_PATH"     "calibredbPath" "D:\Calibre\calibredb.exe"

if (-not $Server) { throw "No Calibre server set. Copy config/calibre.example.json to config/calibre.json and fill in serverUrl (or set CALIBRE_SERVER_URL)." }
if ($password -and -not $username) { throw "A password is set but no username. Fill in 'username' in config/calibre.json." }
if (-not (Test-Path $calibredb)) { throw "calibredb not found at '$calibredb'. Set calibredbPath in config/calibre.json." }

$file = Get-Item -LiteralPath $Path
if ($file.Extension -ne ".epub") { throw "Only .epub files can be uploaded (got '$($file.Extension)')." }

$libraryUrl = "$($Server.TrimEnd('/'))/#$Library"

# Common connection arguments. The password (if any) is added per call by Invoke-Calibredb via a temp file,
# so it never appears on the command line or in logs.
$connArgs = @("--with-library", $libraryUrl)
if ($username) { $connArgs += @("--username", $username) }
$usePassword = [bool]$password

function Invoke-Calibredb([string[]]$CalibreArgs) {
    # calibredb writes normal messages (e.g. "No books matching") to stderr; don't let that abort the script.
    # Callers check $LASTEXITCODE instead.
    $ErrorActionPreference = "Continue"
    if (-not $usePassword) { return & $calibredb @CalibreArgs @connArgs 2>&1 | ForEach-Object { "$_" } }

    # calibredb's "<stdin>" password option opens an interactive prompt (it hangs when piped), so pass the
    # password via calibredb's "<f:path>" option instead: a temp file in the user's own temp folder,
    # deleted right after the call. This keeps it off the command line and out of logs.
    $pwFile = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllText($pwFile, $password)
        & $calibredb @CalibreArgs @connArgs --password "<f:$pwFile>" 2>&1 | ForEach-Object { "$_" }
    } finally {
        Remove-Item -LiteralPath $pwFile -Force -ErrorAction SilentlyContinue
    }
}

# Read the book title from the EPUB's metadata (the file name has a timestamp prefix, the title doesn't).
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($file.FullName)
try {
    $opf = $zip.Entries | Where-Object { $_.FullName -like "*.opf" } | Select-Object -First 1
    if (-not $opf) { throw "Not a valid EPUB: no .opf metadata file inside." }
    $reader = New-Object IO.StreamReader($opf.Open())
    $opfText = $reader.ReadToEnd()
    $reader.Dispose()
} finally { $zip.Dispose() }
$titleMatch = [regex]::Match($opfText, '<dc:title[^>]*>([^<]+)</dc:title>')
if (-not $titleMatch.Success) { throw "Could not read the book title from the EPUB metadata." }
$title = [System.Net.WebUtility]::HtmlDecode($titleMatch.Groups[1].Value.Trim())

# Author: -Author parameter, else the EPUB's dc:creator. Calibre treats "Unknown" as "no author" and then
# guesses one from the file name (e.g. "... (1 - 500).epub" became author "500)"), so the author is always
# passed explicitly and the file is uploaded under a neutral name.
if (-not $Author) {
    $creatorMatch = [regex]::Match($opfText, '<dc:creator[^>]*>([^<]+)</dc:creator>')
    $Author = if ($creatorMatch.Success) { [System.Net.WebUtility]::HtmlDecode($creatorMatch.Groups[1].Value.Trim()) } else { "Unknown" }
}

# Series (written into the EPUB by the scraper as calibre:series / calibre:series_index); passed explicitly too.
$seriesMatch = [regex]::Match($opfText, '<meta\s+name="calibre:series"\s+content="([^"]*)"')
$seriesIndexMatch = [regex]::Match($opfText, '<meta\s+name="calibre:series_index"\s+content="([^"]*)"')
$series = if ($seriesMatch.Success) { [System.Net.WebUtility]::HtmlDecode($seriesMatch.Groups[1].Value) } else { "" }
$seriesIndex = if ($seriesIndexMatch.Success) { $seriesIndexMatch.Groups[1].Value } else { "" }

# Read-only check: does a book with this exact title already exist?
# Fetch all titles as JSON and compare here, instead of a calibredb search query (titles contain
# parentheses/quotes that get mangled when passed to calibredb as a query).
$listOutput = Invoke-Calibredb @("list", "--fields", "title,authors", "--for-machine", "--limit", "1000000")
if ($LASTEXITCODE -ne 0) { throw "Could not read the library to check for an existing copy: $($listOutput -join ' ')" }
$books = ($listOutput -join "`n") | ConvertFrom-Json
$sameTitle = @($books | Where-Object { $_.title -eq $title })
# Calibre's automerge only replaces a book whose title AND author match; same title + different author = duplicate.
$sameBook = @($sameTitle | Where-Object { $_.authors -eq $Author })
$existingIds = ($sameBook | ForEach-Object { $_.id }) -join ", "
$otherAuthor = @($sameTitle | Where-Object { $_.authors -ne $Author })

Write-Host "File:     $($file.FullName) ($([math]::Round($file.Length / 1MB, 2)) MB)"
Write-Host "Title:    $title"
Write-Host "Author:   $Author$(if ($Author -eq 'Unknown') { '  (consider passing -Author)' })"
if ($series) { Write-Host "Series:   $series #$seriesIndex" }
Write-Host "Target:   $libraryUrl"
Write-Host "Login:    $(if ($username) { "$username (password $(if ($usePassword) { 'set' } else { 'NOT set' }))" } else { 'none' })"
if ($existingIds) { Write-Host "Existing: book id(s) $existingIds with this title and author -> its EPUB will be REPLACED" }
else { Write-Host "Existing: none with this title and author -> a NEW book will be added" }
foreach ($b in $otherAuthor) {
    Write-Host "WARNING:  book id $($b.id) has the same title but author '$($b.authors)' -> uploading will create a DUPLICATE. Fix that book's author in Calibre first, or pass -Author '$($b.authors)'."
}

if ($DryRun) { Write-Host "Dry run: nothing uploaded."; exit 0 }

if ($otherAuthor.Count -gt 0 -and -not $AllowDuplicate) {
    throw "Refusing to upload: it would create a duplicate of book id(s) $(($otherAuthor | ForEach-Object { $_.id }) -join ', '). Fix the author in Calibre, pass -Author, or pass -AllowDuplicate."
}

# --automerge overwrite: if a book with the same title+author exists, replace its EPUB file; otherwise add a new book.
# Upload a copy with a neutral file name so Calibre has nothing to parse from the name.
$uploadDir = Join-Path ([IO.Path]::GetTempPath()) ("calibre-upload-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $uploadDir | Out-Null
try {
    $uploadFile = Join-Path $uploadDir "book.epub"
    Copy-Item -LiteralPath $file.FullName -Destination $uploadFile
    $addArgs = @("add", "--automerge", "overwrite", "--title", $title, "--authors", $Author)
    if ($series) { $addArgs += @("--series", $series) }
    if ($seriesIndex) { $addArgs += @("--series-index", $seriesIndex) }
    $result = Invoke-Calibredb ($addArgs + @($uploadFile))
    $code = $LASTEXITCODE
} finally {
    Remove-Item -LiteralPath $uploadDir -Recurse -Force -ErrorAction SilentlyContinue
}
$result | ForEach-Object { Write-Host $_ }
if ($code -ne 0) { throw "calibredb add failed (exit $code). If the server refused the change, it likely needs a login with write permission." }
Write-Host "Upload finished."
