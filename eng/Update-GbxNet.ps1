[CmdletBinding()]
param(
    [string] $Version,
    [string] $Repository = 'https://github.com/BigBang1112/gbx-net.git'
)

$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$patchPath = Join-Path $repoRoot 'patches\gbx-net-null-class-id.patch'
$skinPatchPath = Join-Path $repoRoot 'patches\gbx-net-skin-weights.patch'
$deformationPatchPath = Join-Path $repoRoot 'patches\gbx-net-crystal-deformation-layer.patch'
$vertexBuffersPatchPath = Join-Path $repoRoot 'patches\gbx-net-versioned-vertex-buffers.patch'
$customModelsPatchPath = Join-Path $repoRoot 'patches\gbx-net-custom-model-references.patch'
$outputPath = Join-Path $repoRoot 'lib\GBX.NET.dll'
$manifestPath = Join-Path $repoRoot 'lib\GBX.NET.version.json'
$dependenciesPath = Join-Path $repoRoot 'lib\GBX.NET.dependencies.props'

if (-not (Test-Path $patchPath)) {
    throw "Compatibility patch not found: $patchPath"
}
if (-not (Test-Path $deformationPatchPath)) {
    throw "Mesh Modeler deformation compatibility patch not found: $deformationPatchPath"
}

if ([string]::IsNullOrWhiteSpace($Version)) {
    $index = Invoke-RestMethod 'https://api.nuget.org/v3-flatcontainer/gbx.net/index.json'
    $stable = @($index.versions | Where-Object { $_ -notmatch '-' } | ForEach-Object {
        try { [version]$_ } catch { $null }
    } | Where-Object { $_ -ne $null } | Sort-Object -Descending)
    if ($stable.Count -eq 0) {
        throw 'NuGet did not return a stable GBX.NET version.'
    }
    $Version = $stable[0].ToString()
}

if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version must be a stable semantic version (for example 2.4.5), got '$Version'."
}

$tag = "v$Version"
$scratch = Join-Path ([IO.Path]::GetTempPath()) ("tmis-gbx-net-" + [guid]::NewGuid().ToString('N'))
$sourcePath = Join-Path $scratch 'gbx-net'

try {
    New-Item -ItemType Directory -Path $scratch | Out-Null
    Write-Host "Cloning GBX.NET $tag..."
    # GBX.NET 2.5.0 contains generated source paths longer than the default
    # Windows Git checkout limit. Enable Git's long-path handling for this
    # clone only; this avoids requiring a machine-wide Git configuration.
    & git -c core.longpaths=true -c advice.detachedHead=false clone --quiet --depth 1 --branch $tag $Repository $sourcePath
    if ($LASTEXITCODE -ne 0) { throw "git clone failed with exit code $LASTEXITCODE." }

    $commit = (& git -C $sourcePath rev-parse HEAD).Trim()
    if ([string]::IsNullOrWhiteSpace($commit)) { throw 'Could not resolve the upstream commit.' }

    $patchHash = (Get-FileHash $patchPath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ((Test-Path $manifestPath) -and (Test-Path $outputPath) -and (Test-Path $dependenciesPath)) {
        try {
            $existing = Get-Content -Raw $manifestPath | ConvertFrom-Json
            if ($existing.customModelsPatchSha256 -eq (Get-FileHash $customModelsPatchPath -Algorithm SHA256).Hash.ToLowerInvariant() -and
                $existing.updaterSha256 -eq (Get-FileHash $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant() -and
                $existing.dependenciesSha256 -eq (Get-FileHash $dependenciesPath -Algorithm SHA256).Hash.ToLowerInvariant() -and
                $existing.assemblySha256 -eq (Get-FileHash $outputPath -Algorithm SHA256).Hash.ToLowerInvariant() -and
                $existing.vertexBuffersPatchSha256 -eq (Get-FileHash $vertexBuffersPatchPath -Algorithm SHA256).Hash.ToLowerInvariant() -and
                $existing.skinWeightsPatchSha256 -eq (Get-FileHash $skinPatchPath -Algorithm SHA256).Hash.ToLowerInvariant() -and
                $existing.deformationLayerPatchSha256 -eq (Get-FileHash $deformationPatchPath -Algorithm SHA256).Hash.ToLowerInvariant() -and $existing.version -eq $Version -and
                $existing.upstreamCommit -eq $commit -and
                $existing.compatibilityPatchSha256 -eq $patchHash) {
                Write-Host "GBX.NET $Version ($commit) is already current."
                return
            }
        }
        catch {
            Write-Verbose "Ignoring an unreadable existing manifest: $($_.Exception.Message)"
        }
    }

    & git -C $sourcePath apply --check $patchPath
    if ($LASTEXITCODE -eq 0) {
        & git -C $sourcePath apply $patchPath
        if ($LASTEXITCODE -ne 0) { throw 'Could not apply the GBX.NET compatibility patch.' }
    }
    else {
        # GBX.NET 2.5.0 fixed the null class-id handling upstream. Accept that
        # equivalent implementation while still failing closed if the behavior
        # is absent or changed in a future release.
        $readerSource = (& git -C $sourcePath show "HEAD:Src/GBX.NET/Serialization/GbxReader.NodeRef.cs") -join "`n"
        if ($readerSource -match 'if \(encapsulation is not null && rawClassId == uint\.MaxValue\)') {
            $readerSource = $readerSource.Replace('if (encapsulation is not null && rawClassId == uint.MaxValue)', 'if (rawClassId == uint.MaxValue)')
            $readerFile = Join-Path $sourcePath 'Src\GBX.NET\Serialization\GbxReader.NodeRef.cs'
            Set-Content -LiteralPath $readerFile -Value $readerSource -Encoding UTF8
            Write-Host 'Applied null class-id compatibility to the GBX.NET 2.5 NodeRef reader.'
        }
        elseif ($readerSource -notmatch 'if \(rawClassId == uint\.MaxValue\)') {
            throw "The compatibility patch no longer applies to GBX.NET $Version and the upstream null-reference behavior was not found. Review the upstream change before updating."
        }
        else {
            Write-Host 'Upstream already contains the null class-id compatibility behavior; no local patch applied.'
        }
    }
    & git -C $sourcePath apply --check $skinPatchPath
    if ($LASTEXITCODE -eq 0) {
        & git -C $sourcePath apply $skinPatchPath
        if ($LASTEXITCODE -ne 0) { throw 'Could not apply the GBX.NET skin weights patch.' }
    }
    else {
        # The generated vertex-stream source changed shape in 2.5.0. Apply the
        # same narrow Float3 blend-weight preservation contract by semantic
        # anchors when the historical patch context is no longer present.
        $vertexPath = Join-Path $sourcePath 'Src\GBX.NET\Engines\Plug\CPlugVertexStream.cs'
        $vertexSource = Get-Content -Raw $vertexPath
        $fieldAnchor = '    private SortedDictionary<int, int[]> colors = [];'
        $readAnchor = '                SetVec3(decl.Semantic, values);'
        if ($vertexSource.Contains('private Vec3[]? blendWeight3;')) {
            Write-Host 'Upstream vertex stream already contains the Float3 blend-weight compatibility field.'
        }
        elseif ($vertexSource.Contains($fieldAnchor) -and $vertexSource.Contains($readAnchor)) {
            $vertexSource = $vertexSource.Replace($fieldAnchor, $fieldAnchor + "`r`n    private Vec3[]? blendWeight3;")
            $vertexSource = $vertexSource.Replace($readAnchor, '                if (decl.Semantic == EPlugVDcl.BlendWeight) blendWeight3 = values;' + "`r`n" + $readAnchor)
            Set-Content -LiteralPath $vertexPath -Value $vertexSource -Encoding UTF8
            Write-Host 'Applied the Float3 blend-weight compatibility contract to the generated 2.5.0 vertex stream.'
        }
        else {
            throw "The skin weights patch no longer applies to GBX.NET $Version and its generated vertex-stream anchors were not found. Review the upstream change before updating."
        }
    }
    & git -C $sourcePath apply --check $deformationPatchPath
    if ($LASTEXITCODE -eq 0) {
        & git -C $sourcePath apply $deformationPatchPath
        if ($LASTEXITCODE -ne 0) { throw 'Could not apply the Mesh Modeler deformation-layer compatibility patch.' }
    }
    else {
        $crystalSource = (& git -C $sourcePath show 'HEAD:Src/GBX.NET/Engines/Plug/CPlugCrystal.cs') -join "`n"
        $crystalLayout = (& git -C $sourcePath show 'HEAD:Src/GBX.NET/Engines/Plug/CPlugCrystal.chunkl') -join "`n"
        if ($crystalSource -notmatch 'ELayerType\.Deformation => new DeformationLayer\(\)' -or
            $crystalLayout -notmatch 'iso4\[\] Transforms') {
            throw 'The Mesh Modeler deformation-layer patch no longer applies and the upstream deformation layout was not found. Review the upstream change before updating.'
        }
        Write-Host 'Upstream already contains the Mesh Modeler deformation-layer compatibility behavior.'
    }

    # Version 1 stores one independent buffer per declaration. The older
    # shared-buffer stride/ordering restrictions apply only to versions <= 0.
    & git -C $sourcePath apply --check $vertexBuffersPatchPath
    if ($LASTEXITCODE -ne 0) { throw 'Vertex-buffer compatibility patch requires upstream review.' }
    & git -C $sourcePath apply $vertexBuffersPatchPath
    if ($LASTEXITCODE -ne 0) { throw 'Could not apply the versioned vertex-buffer compatibility patch.' }

    & git -C $sourcePath apply --check $customModelsPatchPath
    if ($LASTEXITCODE -ne 0) { throw 'Custom model reference patch requires upstream review.' }
    & git -C $sourcePath apply $customModelsPatchPath
    if ($LASTEXITCODE -ne 0) { throw 'Could not apply custom model reference patch.' }

    # Build only the framework shipped by Item Studio. New upstream frameworks
    # must not silently select an unrelated SDK from the hosted runner image.
    $projectPath = Join-Path $sourcePath 'Src\GBX.NET\GBX.NET.csproj'
    [xml] $project = Get-Content -Raw $projectPath
    $runtimeDependencies = @($project.SelectNodes('/Project/ItemGroup[not(@Condition)]/PackageReference') | Where-Object {
        $_.Include -and $_.Version -and $_.PrivateAssets -ne 'all'
    })
    if ($runtimeDependencies.Count -eq 0) { throw 'Upstream runtime dependencies could not be determined.' }
    $projectText = Get-Content -Raw $projectPath
    if ($projectText -notmatch '<TargetFrameworks>[^<]*net8\.0[^<]*</TargetFrameworks>') {
        throw 'Upstream no longer targets net8.0; review compatibility before updating.'
    }
    $projectText = $projectText -replace '<TargetFrameworks>[^<]*</TargetFrameworks>', '<TargetFrameworks>net8.0</TargetFrameworks>'
    Set-Content -LiteralPath $projectPath -Value $projectText -Encoding UTF8
    Write-Host 'Building the patched net8.0 assembly...'
    & dotnet build $projectPath -c Release -f net8.0 --nologo -m:2 -p:GeneratePackageOnBuild=false -p:LangVersion=latest
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE." }

    # Resolve the runtime closure, not just direct package references. Some test
    # tools also pin transitive packages (for example DiagnosticSource).
    $assets = Get-Content -Raw (Join-Path $sourcePath 'Src\GBX.NET\obj\project.assets.json') | ConvertFrom-Json
    $target = ($assets.targets.PSObject.Properties | Where-Object Name -eq 'net8.0').Value
    if ($null -eq $target) { throw 'The net8.0 dependency graph was not produced.' }
    $resolved = @{}
    $queue = [Collections.Generic.Queue[string]]::new()
    foreach ($dependency in $runtimeDependencies) { $queue.Enqueue($dependency.Include) }
    while ($queue.Count -gt 0) {
        $name = $queue.Dequeue()
        if ($resolved.ContainsKey($name)) { continue }
        $package = @($target.PSObject.Properties | Where-Object { $_.Name.StartsWith($name + '/', [StringComparison]::OrdinalIgnoreCase) })
        if ($package.Count -ne 1) { throw "Cannot resolve runtime dependency: $name" }
        $resolved[$name] = $package[0].Name.Substring($name.Length + 1)
        foreach ($child in $package[0].Value.dependencies.PSObject.Properties) { $queue.Enqueue($child.Name) }
    }
    $runtimeDependencies = @($resolved.Keys | Sort-Object | ForEach-Object { [pscustomobject]@{ Include = $_; Version = $resolved[$_] } })

    $builtPath = Join-Path $sourcePath 'Src\GBX.NET\bin\Release\net8.0\GBX.NET.dll'
    if (-not (Test-Path $builtPath)) { throw "Build output not found: $builtPath" }
    Copy-Item $builtPath $outputPath -Force

    # A raw DLL reference has no transitive NuGet metadata. Keep every consumer
    # on the same dependency versions as the upstream assembly we just built.
    $dependencyLines = @('<Project>', '  <ItemGroup Condition="''@(Reference->WithMetadataValue(''Identity'', ''GBX.NET''))'' != ''''">')
    $dependencyLines += '    <PackageReference Remove="' + (($runtimeDependencies | ForEach-Object { $_.Include }) -join ';') + '" />'
    foreach ($dependency in $runtimeDependencies) {
        $dependencyLines += '    <PackageReference Include="' + $dependency.Include + '" Version="' + $dependency.Version + '" />'
    }
    $dependencyLines += @('  </ItemGroup>', '</Project>')
    $dependencyLines | Set-Content -LiteralPath $dependenciesPath -Encoding UTF8

    $manifest = [ordered]@{
        package = 'GBX.NET'
        version = $Version
        upstreamRepository = 'https://github.com/BigBang1112/gbx-net'
        upstreamTag = $tag
        upstreamCommit = $commit
        targetFramework = 'net8.0'
        updaterSha256 = (Get-FileHash $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant()
        dependenciesSha256 = (Get-FileHash $dependenciesPath -Algorithm SHA256).Hash.ToLowerInvariant()
        assemblySha256 = (Get-FileHash $outputPath -Algorithm SHA256).Hash.ToLowerInvariant()
        runtimeDependencies = @($runtimeDependencies | ForEach-Object { @{ package = $_.Include; version = $_.Version } })
        compatibilityPatch = 'patches/gbx-net-null-class-id.patch'
        compatibilityPatchSha256 = $patchHash
        skinWeightsPatchSha256 = (Get-FileHash $skinPatchPath -Algorithm SHA256).Hash.ToLowerInvariant()
        deformationLayerPatchSha256 = (Get-FileHash $deformationPatchPath -Algorithm SHA256).Hash.ToLowerInvariant()
        vertexBuffersPatchSha256 = (Get-FileHash $vertexBuffersPatchPath -Algorithm SHA256).Hash.ToLowerInvariant()
        customModelsPatchSha256 = (Get-FileHash $customModelsPatchPath -Algorithm SHA256).Hash.ToLowerInvariant()
        updateCommand = 'powershell -NoProfile -ExecutionPolicy Bypass -File eng/Update-GbxNet.ps1'
    }
    $manifest | ConvertTo-Json | Set-Content $manifestPath -Encoding UTF8

    Write-Host "Updated $outputPath to GBX.NET $Version ($commit)."
}
finally {
    if (Test-Path $scratch) {
        $resolvedScratch = (Resolve-Path -LiteralPath $scratch).Path
        $resolvedTemp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
        $scratchParent = [IO.Path]::GetDirectoryName($resolvedScratch)
        if ($scratchParent -ne $resolvedTemp -or
            [IO.Path]::GetFileName($resolvedScratch) -notmatch '^tmis-gbx-net-[0-9a-f]{32}$') {
            throw "Refusing to remove an unexpected temporary path: $resolvedScratch"
        }
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
    }
}
