# Shared by run.ps1 and live.ps1: builds one test exe for .NET 8 from a list of sources.
# Each suite gets a throwaway project in $out, so it compiles only the files it names.
function Build-Suite([string]$name, [string[]]$sources, [string]$out, [switch]$Wpf) {
    $dir = Join-Path $out $name
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }

    $wpfProp = if ($Wpf) { "`n    <UseWPF>true</UseWPF>" } else { "" }
    $items = ($sources | ForEach-Object { "    <Compile Include=`"$([System.Security.SecurityElement]::Escape($_))`" />" }) -join "`n"
    # CS0649 is expected: the suites compile model types without the service that fills
    # them in, so fields assigned only by TelemetryService look unassigned here.
    $proj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms>$wpfProp
    <AssemblyName>$name</AssemblyName>
    <PlatformTarget>x64</PlatformTarget>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <EnableDefaultItems>false</EnableDefaultItems>
    <NoWarn>`$(NoWarn);CS0649</NoWarn>
    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
  </PropertyGroup>
  <ItemGroup>
$items
  </ItemGroup>
  <ItemGroup>
    <RuntimeHostConfigurationOption Include="System.Globalization.UseNls" Value="true" />
  </ItemGroup>
</Project>
"@
    $projPath = Join-Path $dir "$name.csproj"
    Set-Content -Path $projPath -Value $proj -Encoding utf8

    $bin = Join-Path $dir 'bin'
    & dotnet build $projPath -c Release -o $bin --nologo -v quiet -clp:ErrorsOnly -clp:NoSummary | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$name build failed" }
    return (Join-Path $bin "$name.exe")
}
