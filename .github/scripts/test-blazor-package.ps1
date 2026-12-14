param(
    [Parameter(Mandatory = $true)][string]$PackageDirectory,
    [Parameter(Mandatory = $true)][string]$Version
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$source = (Resolve-Path $PackageDirectory).Path
$package = Join-Path $source "AReport.Blazor.$Version.nupkg"
$project = Join-Path $root 'tests\AReport.Blazor.PackageSmoke\AReport.Blazor.PackageSmoke.csproj'
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("areport-package-smoke-" + [guid]::NewGuid().ToString('N'))

try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($package)
    try {
        if (-not $archive.GetEntry('staticwebassets/areport.js')) {
            throw 'The Blazor package does not contain staticwebassets/areport.js.'
        }
    }
    finally {
        $archive.Dispose()
    }

    $cache = Join-Path $temp 'packages'
    $output = Join-Path $temp 'publish'
    dotnet restore $project --source $source --packages $cache "-p:AReportPackageVersion=$Version"
    if ($LASTEXITCODE -ne 0) { throw 'Package consumer restore failed.' }
    dotnet publish $project -c Release --no-restore -o $output "-p:AReportPackageVersion=$Version" "-p:RestorePackagesPath=$cache"
    if ($LASTEXITCODE -ne 0) { throw 'Package consumer publish failed.' }
    $asset = Join-Path $output 'wwwroot\_content\AReport.Blazor\areport.js'
    if (-not (Test-Path -LiteralPath $asset -PathType Leaf)) {
        throw 'The published consumer does not contain the Blazor JavaScript asset.'
    }

    $log = Join-Path $temp 'server.log'
    $errors = Join-Path $temp 'server-errors.log'
    $app = Join-Path $output 'AReport.Blazor.PackageSmoke.dll'
    $server = Start-Process -FilePath 'dotnet' -ArgumentList @("`"$app`"", '--urls', 'http://127.0.0.1:0') -WorkingDirectory $output -RedirectStandardOutput $log -RedirectStandardError $errors -PassThru
    $address = $null
    for ($attempt = 0; $attempt -lt 100; $attempt++) {
        if ($server.HasExited) { throw "Package consumer exited early: $(Get-Content $errors -Raw)" }
        $text = Get-Content $log -Raw -ErrorAction SilentlyContinue
        if ($text -match 'Now listening on: (http://127\.0\.0\.1:\d+)') {
            $address = $Matches[1]
            break
        }
        Start-Sleep -Milliseconds 200
    }
    if (-not $address) { throw 'Package consumer did not start listening in time.' }
    $page = Invoke-WebRequest -Uri $address -UseBasicParsing
    if ($page.Content -notmatch 'class="areport-viewer"' -or $page.Content -notmatch 'smoke.pdf') {
        throw 'The package consumer did not prerender ReportViewer with its report.'
    }
    $script = Invoke-WebRequest -Uri "$address/_content/AReport.Blazor/areport.js" -UseBasicParsing
    if ($script.Content -notmatch 'export async function createObjectUrl') {
        throw 'The package consumer did not serve the expected JavaScript module.'
    }
    Write-Host 'Blazor package consumer rendered ReportViewer and served its JavaScript asset.'
}
finally {
    if ($server -and -not $server.HasExited) {
        Stop-Process -Id $server.Id
        $server.WaitForExit()
    }
    if (Test-Path -LiteralPath $temp) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
