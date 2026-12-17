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

# A public source build produces the assembly only. Keep the old -RuntimeOnly
# switch for existing build commands. Never write into an installed mod.
if ((Test-Path -LiteralPath (Join-Path $OutputDirectory 'manifest.xml')) -or
    (Test-Path -LiteralPath (Join-Path $OutputDirectory 'WardPatients'))) {
    throw 'Choose a separate build directory without an installed Doctor package.'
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

$buildInfo = [ordered]@{
    modId = 'probably_stolen_doctor'
    version = $modVersion
    configuration = $Configuration
    compiler = 'PowerShell bundled Roslyn'
    roslynVersion = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.GetName().Version.ToString()
    sourceFileCount = $sourceFiles.Count
    dllSha256 = (Get-FileHash -LiteralPath $dllPath -Algorithm SHA256).Hash.ToLowerInvariant()
    gameAssemblySha256 = (Get-FileHash -LiteralPath (Join-Path $gameManaged 'Assembly-CSharp.dll') -Algorithm SHA256).Hash.ToLowerInvariant()
}
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'build-info.json'), ($buildInfo | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
[PSCustomObject]@{ Package = $OutputDirectory; Dll = $dllPath; SourceFiles = $sourceFiles.Count; Compiler = $buildInfo.compiler; Sha256 = $buildInfo.dllSha256 }
