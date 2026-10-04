<#
.SYNOPSIS
    Přeloží knihovny bez enginu (jádro, logiku, kresbu) pro Unity a zkopíruje DLL do unity/Assets/CivDle/Plugins/Core.

.DESCRIPTION
    Jádro (src/CivDle.Core), logika prezentace (src/CivDle.Logic) a kresba
    (src/CivDle.Art) jsou C# 12 a Unity umí C# 9, proto je Unity dostává jako
    hotové knihovny přeložené pro .NET Standard 2.1 (docs/unity/02-architektura.md
    §3 a §4). Skript:

      1. dotnet publish kresby pro netstandard2.1 — vydá i logiku, jádro
         a jejich závislosti (s PDB vedle DLL, aby šlo v Unity krokovat),
      2. zkopíruje DLL a PDB do Plugins/Core — jen ty, které se změnily
         (Unity jinak zbytečně reimportuje a překládá),
      3. smaže z Plugins/Core knihovny, které tam nemají co dělat (staré verze,
         nebo ty, které Unity už obsahuje — seznam $ProvidedByUnity).

    DLL nejsou v gitu (rozhodnutí Q9); po klonu nebo změně knihoven se spouští
    tenhle skript, případně tools/build/open-unity.cmd nebo build.ps1, které
    ho volají samy.

.PARAMETER Configuration
    Release (výchozí) nebo Debug.

.EXAMPLE
    tools\build\sync-unity-plugins.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repo 'src\CivDle.Art\CivDle.Art.csproj'
$staging = Join-Path $repo 'src\CivDle.Art\obj\unity-publish'
$plugins = Join-Path $repo 'unity\Assets\CivDle\Plugins\Core'

# Knihovny, které Unity (Mono, .NET Standard 2.1) obsahuje samo. Dvě kopie téhož
# typu by skončily chybou překladu, proto by se do Plugins nekopírovaly. Spike F0
# ukázal, že Unity 6000.5 nepotřebuje vynechat nic (docs/unity/04-roadmapa.md).
$ProvidedByUnity = @()

Write-Host "Knihovny pro Unity (jádro, logika, kresba): dotnet publish ($Configuration, netstandard2.1)"
if (Test-Path $staging) {
    Remove-Item $staging -Recurse -Force
}

& dotnet publish $project -f netstandard2.1 -c $Configuration -p:DebugType=portable -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) {
    throw "Překlad knihoven pro netstandard2.1 selhal (dotnet publish, kód $LASTEXITCODE). Chyby jsou ve výpisu výše."
}

New-Item -ItemType Directory -Force -Path $plugins | Out-Null

$wanted = @{}
foreach ($file in Get-ChildItem $staging -File | Where-Object { $_.Extension -in '.dll', '.pdb' }) {
    $assembly = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
    if ($ProvidedByUnity -contains $assembly) {
        continue
    }

    $wanted[$file.Name] = $true
    $target = Join-Path $plugins $file.Name
    $same = (Test-Path $target) -and
        ((Get-FileHash $target -Algorithm SHA256).Hash -eq (Get-FileHash $file.FullName -Algorithm SHA256).Hash)
    if ($same) {
        continue
    }

    Copy-Item $file.FullName $target -Force
    Write-Host "  zkopírováno: $($file.Name)"
}

# Úklid: co v Plugins/Core zůstalo z dřívějška a už se nevydává.
foreach ($file in Get-ChildItem $plugins -File | Where-Object { $_.Extension -in '.dll', '.pdb' }) {
    if (-not $wanted.ContainsKey($file.Name)) {
        Remove-Item $file.FullName -Force
        $meta = "$($file.FullName).meta"
        if (Test-Path $meta) {
            Remove-Item $meta -Force
        }
        Write-Host "  odstraněno: $($file.Name)"
    }
}

Write-Host "Hotovo: $plugins"
