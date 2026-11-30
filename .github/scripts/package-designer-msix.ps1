$ErrorActionPreference = 'Stop'

if (-not $env:MSIX_CERTIFICATE -or -not $env:MSIX_CERTIFICATE_PASSWORD) {
    throw 'MSIX_CERTIFICATE and MSIX_CERTIFICATE_PASSWORD must be configured.'
}
if (-not $env:PACKAGE_VERSION -or -not $env:MSIX_VERSION) {
    throw 'PACKAGE_VERSION and MSIX_VERSION must be set.'
}

$sdkBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$sdk = Get-ChildItem $sdkBin -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending |
    Where-Object {
        (Test-Path (Join-Path $_.FullName 'x64\makeappx.exe')) -and
        (Test-Path (Join-Path $_.FullName 'x64\signtool.exe'))
    } | Select-Object -First 1
if (-not $sdk) {
    throw 'The Windows SDK MakeAppx and SignTool tools were not found.'
}
$makeAppx = Join-Path $sdk.FullName 'x64\makeappx.exe'
$signTool = Join-Path $sdk.FullName 'x64\signtool.exe'
$staging = Join-Path $env:RUNNER_TEMP 'areport-msix'
$certificatePath = Join-Path $env:RUNNER_TEMP 'areport-msix-signing.pfx'
$msixPath = Join-Path $PWD "artifacts\AReport.Designer-$env:PACKAGE_VERSION-win-x64.msix"

try {
    [IO.File]::WriteAllBytes($certificatePath, [Convert]::FromBase64String($env:MSIX_CERTIFICATE))
    $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
        $certificatePath, $env:MSIX_CERTIFICATE_PASSWORD,
        [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)
    try {
        if (-not $certificate.HasPrivateKey) { throw 'The MSIX certificate must contain a private key.' }
        $publisher = [System.Security.SecurityElement]::Escape($certificate.Subject)
    }
    finally {
        $certificate.Dispose()
    }

    New-Item -ItemType Directory -Path $staging, (Join-Path $staging 'Assets') -Force | Out-Null
    Copy-Item -Path 'publish\designer\*' -Destination $staging -Recurse

    Add-Type -AssemblyName System.Drawing
    $source = [System.Drawing.Image]::FromFile((Join-Path $PWD 'assets\icon.png'))
    try {
        foreach ($logo in @(@('StoreLogo.png', 50), @('Square150x150Logo.png', 150), @('Square44x44Logo.png', 44))) {
            $image = [System.Drawing.Bitmap]::new($logo[1], $logo[1])
            $graphics = [System.Drawing.Graphics]::FromImage($image)
            try {
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($source, 0, 0, $logo[1], $logo[1])
                $image.Save((Join-Path $staging "Assets\$($logo[0])"), [System.Drawing.Imaging.ImageFormat]::Png)
            }
            finally {
                $graphics.Dispose()
                $image.Dispose()
            }
        }
    }
    finally {
        $source.Dispose()
    }

    $manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap rescap">
  <Identity Name="AReport.Designer" Publisher="$publisher" Version="$env:MSIX_VERSION" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>A-Report Designer</DisplayName>
    <PublisherDisplayName>A-Report</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources><Resource Language="en-us" /></Resources>
  <Applications>
    <Application Id="App" Executable="AReport.Designer.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="A-Report Designer" Description="Windows designer for A-Report" BackgroundColor="transparent"
                          Square150x150Logo="Assets\Square150x150Logo.png" Square44x44Logo="Assets\Square44x44Logo.png" />
    </Application>
  </Applications>
  <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
</Package>
"@
    Set-Content -Path (Join-Path $staging 'AppxManifest.xml') -Value $manifest -Encoding utf8

    & $makeAppx pack /d $staging /p $msixPath /o
    if ($LASTEXITCODE -ne 0) { throw "MakeAppx failed with exit code $LASTEXITCODE." }
    & $signTool sign /fd SHA256 /f $certificatePath /p $env:MSIX_CERTIFICATE_PASSWORD /tr http://timestamp.digicert.com /td SHA256 $msixPath
    if ($LASTEXITCODE -ne 0) { throw "SignTool failed with exit code $LASTEXITCODE." }
    & $signTool verify /pa /v $msixPath
    if ($LASTEXITCODE -ne 0) { throw "MSIX signature verification failed with exit code $LASTEXITCODE. The signing certificate must be trusted by the runner." }
}
finally {
    if (Test-Path $certificatePath) { Remove-Item $certificatePath -Force }
}
