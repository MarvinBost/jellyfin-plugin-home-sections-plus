# Teste, compile et prépare le plugin à copier dans le dossier "plugins" du serveur Jellyfin.
# Usage : .\build.ps1   (ou .\build.ps1 -JellyfinVersion 12.3.0)
param(
    [string]$JellyfinVersion = '12.2.0'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$project = Join-Path $root 'src\Jellyfin.Plugin.HomeScreenSections\Jellyfin.Plugin.HomeScreenSections.csproj'
[xml]$csproj = Get-Content $project
$version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$name = "HomeScreenSectionsPlus_$version"
$out = Join-Path $root "dist\$name"
$publish = Join-Path $root 'dist\publish'

dotnet test (Join-Path $root 'src\Jellyfin.Plugin.HomeScreenSections.Tests') -p:JellyfinVersion=$JellyfinVersion
if ($LASTEXITCODE -ne 0) { throw 'Les tests ont échoué' }

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish $project -c Release -o $publish -p:JellyfinVersion=$JellyfinVersion
if ($LASTEXITCODE -ne 0) { throw 'La compilation a échoué' }

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null
foreach ($file in 'Jellyfin.Plugin.HomeScreenSections.dll', 'Jellyfin.Plugin.HomeScreenSections.pdb', 'Jellyfin.Plugin.HomeScreenSections.deps.json', 'logo.png') {
    Copy-Item (Join-Path $publish $file) $out
}

$meta = [ordered]@{
    category    = 'General'
    changelog   = 'Fork de Home Screen Sections : traduction française complète, respect des bibliothèques masquées dans le profil, sections Top 10 / Les plus regardés / Les plus appréciés / Ce que regardent les autres.'
    description = 'Fork de Home Screen Sections (GPL-3) : accueil modulaire façon Netflix, traduit en français, qui respecte les bibliothèques masquées dans le profil et ajoute des classements calculés à partir des visionnages du serveur.'
    guid        = '7477e456-ea35-4d76-b1df-4b7fd010642f'
    name        = 'Home Screen Sections Plus'
    overview    = 'Accueil façon Netflix, traduit, avec Top 10 et classements du serveur'
    owner       = 'MarvinBost'
    targetAbi   = "$JellyfinVersion.0"
    timestamp   = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    version     = $version
    status      = 'Active'
    autoUpdate  = $false
    imagePath   = 'logo.png'
    assemblies  = @('Jellyfin.Plugin.HomeScreenSections.dll')
}
$json = $meta | ConvertTo-Json
[System.IO.File]::WriteAllText((Join-Path $out 'meta.json'), $json, (New-Object System.Text.UTF8Encoding($false)))

$zip = Join-Path $root "dist\$name.zip"
Compress-Archive -Path "$out\*" -DestinationPath $zip -Force
Write-Host "Plugin prêt : $out"
Write-Host "Archive     : $zip"
