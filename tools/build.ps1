[CmdletBinding()]
param(
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Probably Stolen',
    [ValidateSet('Release', 'Debug')][string]$Configuration = 'Release',
    [string]$OutputDirectory,
    [switch]$RuntimeOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$projectDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$modVersion = ([xml](Get-Content -Raw -LiteralPath (Join-Path $projectDirectory 'packaging/manifest.xml'))).Manifest.ModVersion
$projectVersion = ([xml](Get-Content -Raw -LiteralPath (Join-Path $projectDirectory 'ProbablyStolenDoctor.csproj'))).Project.PropertyGroup.Version
if ($projectVersion -ne $modVersion) { throw "Project version $projectVersion differs from manifest version $modVersion." }
$gameManaged = Join-Path $GameDirectory 'Probably Stolen_Data\Managed'
if (-not (Test-Path -LiteralPath (Join-Path $gameManaged 'Assembly-CSharp.dll'))) {
    throw "Game managed assemblies not found: $gameManaged. Pass -GameDirectory with your installed full game."
}
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $projectDirectory 'dist\probably_stolen_doctor' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)

$silvaLayers = @('doctor_ward_patch_doctor_silva.png','doctor_ward_sites_doctor_silva.png')
$wardOutput = Join-Path $OutputDirectory 'WardPatients'
if (Test-Path -LiteralPath $wardOutput) {
    $oldLayers = @(Get-ChildItem -LiteralPath $wardOutput -Force | Where-Object { $_.PSIsContainer -or $_.Name -cnotin $silvaLayers })
    if ($oldLayers.Count) { throw "Previous patient art in $wardOutput. Choose a fresh output directory to preserve the old files privately." }
}

# PowerShell 7 carries Roslyn: a .NET SDK is not required. Compile against the
# installed game's Unity/Mono references, never PowerShell's runtime assemblies.
foreach ($compilerName in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    $compilerPath = Join-Path $PSHOME $compilerName
    if (-not (Test-Path -LiteralPath $compilerPath)) {
        throw "Bundled Roslyn not found. Run with PowerShell 7 (pwsh), or build ProbablyStolenDoctor.csproj with a .NET SDK. Missing: $compilerPath"
    }
    $null = [Reflection.Assembly]::LoadFrom($compilerPath)
}
$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::Latest)
$syntaxTrees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $projectDirectory 'src') -Recurse -File -Filter '*.cs' | Sort-Object FullName)
if ($sourceFiles.Count -eq 0) { throw 'No source files found under src.' }
foreach ($sourceFile in $sourceFiles) {
    $source = [IO.File]::ReadAllText($sourceFile.FullName, [Text.Encoding]::UTF8)
    $sourcePath = [IO.Path]::GetRelativePath($projectDirectory, $sourceFile.FullName).Replace('\', '/')
    $syntaxTrees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        $source, $parseOptions, $sourcePath, [Text.Encoding]::UTF8))
}
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($referenceFile in @(Get-ChildItem -LiteralPath $gameManaged -File -Filter '*.dll' | Sort-Object FullName)) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($referenceFile.FullName))
}
$optimization = if ($Configuration -eq 'Release') {
    [Microsoft.CodeAnalysis.OptimizationLevel]::Release
} else { [Microsoft.CodeAnalysis.OptimizationLevel]::Debug }
$compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel($optimization).WithDeterministic($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'ProbablyStolenDoctor', $syntaxTrees, $references, $compileOptions)
$assemblyStream = [IO.MemoryStream]::new()
$versionResources = $compilation.CreateDefaultWin32Resources($true,$true,$null,$null)
try {
    $emitResult = $compilation.Emit($assemblyStream,$null,$null,$versionResources)
    $reportedDiagnostics = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($diagnostic in $emitResult.Diagnostics) {
        if (-not $reportedDiagnostics.Add($diagnostic.ToString())) { continue }
        if ($diagnostic.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error) {
            Write-Host $diagnostic.ToString() -ForegroundColor Red
        } elseif ($diagnostic.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Warning) {
            Write-Warning $diagnostic.ToString()
        }
    }
    if (-not $emitResult.Success) { throw 'Compilation failed; the previous packaged DLL has not been replaced.' }
    $null = [IO.Directory]::CreateDirectory($OutputDirectory)
    $dllPath = Join-Path $OutputDirectory 'ProbablyStolenDoctor.dll'
    [IO.File]::WriteAllBytes($dllPath, $assemblyStream.ToArray())
} finally { $versionResources.Dispose(); $assemblyStream.Dispose() }

function Copy-TreeContents([string]$SourceDirectory, [string]$DestinationDirectory) {
    $null = [IO.Directory]::CreateDirectory($DestinationDirectory)
    foreach ($sourceEntry in Get-ChildItem -LiteralPath $SourceDirectory -Force) {
        $destinationPath = Join-Path $DestinationDirectory $sourceEntry.Name
        if ($sourceEntry.PSIsContainer) {
            Copy-TreeContents $sourceEntry.FullName $destinationPath
        } else { [IO.File]::Copy($sourceEntry.FullName, $destinationPath, $true) }
    }
}
$packagingRoot = Join-Path $projectDirectory 'packaging'
foreach ($entry in Get-ChildItem -LiteralPath $packagingRoot -Force) {
    if ($entry.Name -eq 'WardPatients') { continue }
    $destination = Join-Path $OutputDirectory $entry.Name
    if ($entry.PSIsContainer) { Copy-TreeContents $entry.FullName $destination }
    else { [IO.File]::Copy($entry.FullName,$destination,$true) }
}
$null = [IO.Directory]::CreateDirectory($wardOutput)
foreach ($name in $silvaLayers) {
    [IO.File]::Copy((Join-Path $packagingRoot "WardPatients/$name"),(Join-Path $wardOutput $name),$true)
}
# Wild reads Paper sprites. The bedside draws the same clipboard from the raw texture catalog.
[IO.File]::Copy((Join-Path $OutputDirectory 'Textures/doctor_ward_chart.png'),
    (Join-Path $OutputDirectory 'Textures/Paper/doctor_ward_correspondence.png'), $true)
# Earlier builds placed these two images in the raw-texture root. The native
# card and stage need sprites, so remove only the obsolete packaged copies.
foreach ($name in 'doctor_night_desk_card.png','doctor_night_desk_room.png') {
    [IO.File]::Delete((Join-Path $OutputDirectory "Textures/$name"))
}
foreach ($assetDirectory in @('Sounds', 'Localization')) {
    $assetPath = Join-Path $projectDirectory $assetDirectory
    if (Test-Path -LiteralPath $assetPath) { Copy-TreeContents $assetPath (Join-Path $OutputDirectory $assetDirectory) }
}
# The native loader registers only flat Sounds/*.wav assets. Ship each recording
# once and preserve its attribution once at package root.
$audioDirectory = Join-Path $projectDirectory 'assets\audio'
if (Test-Path -LiteralPath $audioDirectory) {
    $soundOutput = Join-Path $OutputDirectory 'Sounds'
    $null = [IO.Directory]::CreateDirectory($soundOutput)
    foreach ($audioFile in Get-ChildItem -LiteralPath $audioDirectory -File -Filter '*.wav') {
        [IO.File]::Copy($audioFile.FullName, (Join-Path $soundOutput $audioFile.Name), $true)
    }
}
$audioCredits = Join-Path $projectDirectory 'assets\AUDIO-CREDITS.md'
if (Test-Path -LiteralPath $audioCredits) {
    [IO.File]::Copy($audioCredits, (Join-Path $OutputDirectory 'AUDIO-CREDITS.md'), $true)
}
foreach ($documentName in @('README.md', 'LICENSE', 'NOTICE', 'THIRD_PARTY_NOTICES.md')) {
    $documentPath = Join-Path $projectDirectory $documentName
    if (Test-Path -LiteralPath $documentPath) { [IO.File]::Copy($documentPath, (Join-Path $OutputDirectory $documentName), $true) }
}
$developmentDocuments = @(
    'docs/features/story-patients/silva.md', 'docs/features/sentinel-treatment/design.md',
    'docs/features/story-patients/native-setting.md', 'docs/features/story-patients/native-localization.md',
    'docs/campaign-release.md', 'docs/features/clinical-care/casualties-comparison.md',
    'docs/evidence/bedside-cpr.png', 'docs/evidence/elective-marking.png', 'docs/evidence/tank-ladder-ready-zh.png',
    'docs/evidence/silva-pressure-en.png', 'docs/evidence/ranch-pressure-zh.png', 'docs/evidence/recovery-pressure-en.png',
    'docs/evidence/vent-smoke-zh.png', 'docs/evidence/ward-cot-zh.png', 'docs/evidence/freight-handover-zh.png',
    'docs/evidence/clinic-0.16.5-checks.txt', 'docs/evidence/clinic-0.16.6-checks.txt',
    'docs/evidence/clinic-0.16.7-checks.txt', 'docs/evidence/clinic-0.16.8-checks.txt',
    'docs/evidence/clinic-0.16.7-native.txt', 'docs/evidence/clinic-0.16.9-checks.txt'
)
if (!$RuntimeOnly) {
    foreach ($relative in $developmentDocuments) {
        $documentOutput=Join-Path $OutputDirectory $relative
        $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($documentOutput))
        [IO.File]::Copy((Join-Path $projectDirectory $relative),$documentOutput,$true)
    }
}
$buildInfo = [ordered]@{
    modId = 'probably_stolen_doctor'
    version = ([xml](Get-Content -Raw -LiteralPath (Join-Path $OutputDirectory 'manifest.xml'))).Manifest.ModVersion
    configuration = $Configuration
    compiler = 'PowerShell bundled Roslyn'
    roslynVersion = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.GetName().Version.ToString()
    sourceFileCount = $sourceFiles.Count
    dllSha256 = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash.ToLowerInvariant()
    gameAssemblySha256 = (Get-FileHash -LiteralPath (Join-Path $gameManaged 'Assembly-CSharp.dll') -Algorithm SHA256).Hash.ToLowerInvariant()
}
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'build-info.json'), ($buildInfo | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
[PSCustomObject]@{ Package = $OutputDirectory; Dll = $dllPath; SourceFiles = $sourceFiles.Count; Compiler = $buildInfo.compiler; Sha256 = $buildInfo.dllSha256 }
