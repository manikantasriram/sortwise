# Builds the Microsoft Store package (MSIX) from the Release publish output.
#   pwsh tools/make-msix.ps1 -Version 1.2.4.0
# Before the first Store submission, pass the three identity values from Partner Center > your app >
# Product identity (they are case-sensitive):
#   -IdentityName "12345YourName.Sortwise" -Publisher "CN=XXXXXXXX-XXXX-..." -PublisherDisplayName "Your Name"
# The Store signs the package itself, so it is left unsigned. To try it on this PC first (Developer Mode on):
#   Add-AppxPackage -Register out\msix-layout\AppxManifest.xml     (remove: Get-AppxPackage *Sortwise* | Remove-AppxPackage)
param(
  [string]$Version = '1.0.0.0',               # 4 parts; the Store requires the last one to be 0
  [string]$IdentityName = 'Sortwise.Dev',
  [string]$Publisher = 'CN=SortwiseDev',
  [string]$PublisherDisplayName = 'Sortwise',
  [string]$DisplayName = 'Sortwise',          # must match a name reserved in Partner Center (the Store build uses 'Sortwise File Organizer')
  [switch]$SkipPublish
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot\..").Path
if ($Version -notmatch '^\d+\.\d+\.\d+\.0$') { throw "Version must look like 1.2.4.0 (last part 0)." }

$makeappx = Get-ChildItem "$repo\tools\.sdk\buildtools" -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue | Where-Object FullName -match '\\x64\\' | Select-Object -First 1
if (-not $makeappx) {
  # First run: fetch makeappx from the official Microsoft.Windows.SDK.BuildTools NuGet package
  $sdk = "$repo\tools\.sdk\buildtools"
  New-Item -ItemType Directory -Force $sdk | Out-Null
  $nupkg = "$repo\tools\.sdk\buildtools.zip"
  Invoke-WebRequest 'https://www.nuget.org/api/v2/package/Microsoft.Windows.SDK.BuildTools' -OutFile $nupkg
  Expand-Archive $nupkg $sdk -Force
  Remove-Item $nupkg
  $makeappx = Get-ChildItem $sdk -Recurse -Filter makeappx.exe | Where-Object FullName -match '\\x64\\' | Select-Object -First 1
}
if (-not $makeappx) { throw "makeappx not found. Download Microsoft.Windows.SDK.BuildTools from nuget.org and extract it to tools\.sdk\buildtools." }

if (-not $SkipPublish) {
  Remove-Item "$repo\publish" -Recurse -Force -ErrorAction SilentlyContinue
  dotnet publish "$repo\src\Sortwise" -c Release -o "$repo\publish" -nologo -v q
  if ($LASTEXITCODE) { throw 'publish failed' }
}

$layout = "$repo\out\msix-layout"
Remove-Item $layout -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item "$repo\publish" $layout -Recurse
New-Item -ItemType Directory -Force "$layout\Assets" | Out-Null

# ---- tile and Store icons: same artwork as tools/make-icon.ps1 (gradient tile + three sorted bars)
Add-Type -AssemblyName System.Drawing
function RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure(); $p
}
function Save-Icon([int]$w, [int]$h, [string]$file, [double]$fill = 1.0) {
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
  $g.Clear([System.Drawing.Color]::Transparent)
  $s = [Math]::Min($w, $h) * $fill; $ox = ($w - $s) / 2; $oy = ($h - $s) / 2
  $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new($ox, $oy)), ([System.Drawing.PointF]::new($ox + $s, $oy + $s)),
           ([System.Drawing.Color]::FromArgb(255, 0x6E, 0x5B, 0xFF)), ([System.Drawing.Color]::FromArgb(255, 0x2F, 0xB6, 0xFF))
  $g.FillPath($brush, (RoundRect $ox $oy ($s - 1) ($s - 1) ($s * 0.24)))
  $barH = [Math]::Max(2, $s * 0.11); $gap = $s * 0.085; $left = $ox + $s * 0.24; $top = $oy + ($s - (3 * $barH + 2 * $gap)) / 2
  $widths = 0.54, 0.40, 0.26; $alphas = 255, 225, 190
  for ($i = 0; $i -lt 3; $i++) {
    $bar = RoundRect $left ($top + $i * ($barH + $gap)) ($s * $widths[$i]) $barH ($barH / 2)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb($alphas[$i], 255, 255, 255))), $bar)
  }
  $g.Dispose(); $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
Save-Icon 50 50 "$layout\Assets\StoreLogo.png"
Save-Icon 44 44 "$layout\Assets\Square44x44Logo.png"
Save-Icon 150 150 "$layout\Assets\Square150x150Logo.png" 0.66
Save-Icon 310 150 "$layout\Assets\Wide310x150Logo.png" 0.66

# ---- manifest
$desc = 'Automatic file organizer for Windows: sorts new files into the right folders, fixes messy names and lets you undo anything.'
@"
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:desktop="http://schemas.microsoft.com/appx/manifest/desktop/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap desktop rescap">
  <Identity Name="$IdentityName" Publisher="$Publisher" Version="$Version" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>$DisplayName</DisplayName>
    <PublisherDisplayName>$PublisherDisplayName</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
    <Description>$desc</Description>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources>
    <Resource Language="en-us" />
  </Resources>
  <Applications>
    <Application Id="Sortwise" Executable="Sortwise.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="Sortwise" Description="$desc" BackgroundColor="transparent"
                          Square150x150Logo="Assets\Square150x150Logo.png" Square44x44Logo="Assets\Square44x44Logo.png">
        <uap:DefaultTile Wide310x150Logo="Assets\Wide310x150Logo.png" />
      </uap:VisualElements>
      <Extensions>
        <!-- Start with Windows: off until the user turns it on in Settings > Startup apps (Store rule 10.2.8: user consent) -->
        <desktop:Extension Category="windows.startupTask" Executable="Sortwise.exe" EntryPoint="Windows.FullTrustApplication">
          <desktop:StartupTask TaskId="SortwiseStartup" Enabled="false" DisplayName="Sortwise" />
        </desktop:Extension>
      </Extensions>
    </Application>
  </Applications>
  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
"@ | Set-Content "$layout\AppxManifest.xml" -Encoding utf8

New-Item -ItemType Directory -Force "$repo\releases\store" | Out-Null
$out = "$repo\releases\store\Sortwise-$Version.msix"
& $makeappx.FullName pack /d $layout /p $out /o | Select-Object -Last 3
if ($LASTEXITCODE) { throw 'makeappx failed' }
"Built $out  ($([math]::Round((Get-Item $out).Length / 1MB, 1)) MB)"
