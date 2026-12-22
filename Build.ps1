[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release',
    [switch]$RunTests,
    [switch]$RunGpuTests,
    [switch]$RequireGame,
    [switch]$RequireRenderer
)
$ErrorActionPreference = 'Stop'
if ($RunGpuTests) { $RunTests = $true; $RequireRenderer = $true }
$root = $PSScriptRoot
$out = Join-Path $root 'Out'
$native = Join-Path $out 'native'
$player = Join-Path $out 'player'
function Assert-CommandSucceeded([string]$description) {
    if ($LASTEXITCODE -ne 0) { throw "$description failed with exit code $LASTEXITCODE" }
}
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = $null
if (Test-Path -LiteralPath $vswhere) {
    $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
}
$cmakeCommand = Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake = if ($cmakeCommand) { $cmakeCommand.Source } elseif ($vs) {
    Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
} else { $null }
if (-not $cmake -or -not (Test-Path -LiteralPath $cmake)) { throw 'CMake or Visual Studio C++ tools were not found.' }
$gameProject = Join-Path $root 'Games\LUO\LUO.Game.csproj'
$renderProject = Join-Path $root 'Engine\Managed\Luo.Rendering\Luo.Rendering.csproj'
$rendererSource = Join-Path $root 'Engine\Native\src\renderer.cpp'
if ($RequireGame -and -not (Test-Path -LiteralPath $gameProject)) { throw 'LUO.Game.csproj is missing.' }
if ($RequireRenderer -and (-not (Test-Path -LiteralPath $renderProject) -or -not (Test-Path -LiteralPath $rendererSource))) { throw 'Rendering module is missing.' }
New-Item -ItemType Directory -Force -Path $out, $player | Out-Null
$configure = @('-S', $root, '-B', $native, '-G', 'Visual Studio 17 2022', '-A', 'x64')
if ($vs) { $configure += "-DCMAKE_GENERATOR_INSTANCE=$vs" }
& $cmake @configure
Assert-CommandSucceeded 'CMake configure'
& $cmake --build $native --config $Configuration --target LuoNative --parallel 8
Assert-CommandSucceeded 'Native build'
& dotnet build (Join-Path $root 'Apps\Player\LuoPlayer.csproj') -c $Configuration -o $player
Assert-CommandSucceeded 'Player build'
if (Test-Path -LiteralPath $renderProject) {
    & dotnet build $renderProject -c $Configuration -o $player
    Assert-CommandSucceeded 'Rendering build'
} else { Write-Warning 'Rendering module is not available yet.' }
if (Test-Path -LiteralPath $gameProject) {
    & dotnet build $gameProject -c $Configuration -o $player
    Assert-CommandSucceeded 'LUO game build'
} else { Write-Warning 'LUO game module is not available yet.' }
Copy-Item -LiteralPath (Join-Path $native "$Configuration\LuoNative.dll") -Destination $player -Force
$shaderRoot = Join-Path $root 'Engine\Shaders'
if (Test-Path -LiteralPath $shaderRoot) {
    $shaderOut = Join-Path $player 'Shaders'
    New-Item -ItemType Directory -Path $shaderOut -Force | Out-Null
    Copy-Item -Path (Join-Path $shaderRoot '*') -Destination $shaderOut -Recurse -Force
}
if ($RunTests) {
    & $cmake --build $native --config $Configuration --target MediaFoundationLoaderTests
    Assert-CommandSucceeded 'Media Foundation loader test build'
    & (Join-Path $native "$Configuration\MediaFoundationLoaderTests.exe")
    Assert-CommandSucceeded 'Media Foundation loader tests'
    $testNames = @('Physics','Runtime','Audio')
    if (Test-Path -LiteralPath $gameProject) { $testNames += 'Gameplay' }
    foreach ($test in $testNames) {
        $testProject = Join-Path $root "Tests\$test\Luo.$test.Tests.csproj"
        $testOut = Join-Path $out "tests\$test"
        & dotnet build $testProject -c $Configuration -o $testOut
        Assert-CommandSucceeded "$test build"
        Copy-Item -LiteralPath (Join-Path $native "$Configuration\LuoNative.dll") -Destination $testOut -Force
        $testExe = Join-Path $testOut "Luo.$test.Tests.exe"
        if ($test -eq 'Gameplay') { & $testExe --native }
        else { & $testExe }
        Assert-CommandSucceeded "$test tests"
    }
    $particleSimulation = Join-Path $root 'Tests\Rendering\ParticleSimulation\Luo.ParticleSimulation.Tests.csproj'
    $particleSimulationOut = Join-Path $out 'tests\ParticleSimulation'
    & dotnet build $particleSimulation -c $Configuration -o $particleSimulationOut
    Assert-CommandSucceeded 'Particle simulation build'
    & dotnet (Join-Path $particleSimulationOut 'Luo.ParticleSimulation.Tests.dll')
    Assert-CommandSucceeded 'Particle simulation tests'
}

if ($RunTests -and (Test-Path -LiteralPath (Join-Path $root 'Games\LUO\LUO.luoproject'))) {
    & dotnet (Join-Path $player 'LuoPlayer.dll') --project (Join-Path $root 'Games\LUO\LUO.luoproject') --verify
    Assert-CommandSucceeded 'LUO scene verification'
}
if ($RunGpuTests) {
    $renderBuild = Join-Path $out 'RenderingTests'
    $renderConfigure = @('-S', (Join-Path $root 'Tests\Rendering'), '-B', $renderBuild, '-G', 'Visual Studio 17 2022', '-A', 'x64')
    if ($vs) { $renderConfigure += "-DCMAKE_GENERATOR_INSTANCE=$vs" }
    & $cmake @renderConfigure
    Assert-CommandSucceeded 'Rendering test configure'
    & $cmake --build $renderBuild --config $Configuration --parallel 8
    Assert-CommandSucceeded 'Rendering test build'
    $ctest = Join-Path (Split-Path -Parent $cmake) 'ctest.exe'
    & $ctest --test-dir $renderBuild -C $Configuration --output-on-failure
    Assert-CommandSucceeded 'GPU readback tests'
    & $cmake --build $renderBuild --config $Configuration --target LuoCaptureNative --parallel 8
    Assert-CommandSucceeded 'GPU capture library build'
    $captureNative = Join-Path $renderBuild "$Configuration\LuoCaptureNative.dll"
    $frameCaptureOut = Join-Path $out 'tests\FrameCaptureHost'
    & dotnet build (Join-Path $root 'Tests\FrameCaptureHost\Luo.FrameCaptureHost.csproj') -c $Configuration -o $frameCaptureOut
    Assert-CommandSucceeded 'Frame capture host build'
    Copy-Item -LiteralPath (Join-Path $native "$Configuration\LuoNative.dll") -Destination $frameCaptureOut -Force
    & dotnet (Join-Path $frameCaptureOut 'Luo.FrameCaptureHost.dll') (Join-Path $root 'Engine\Shaders\Lit.hlsl')
    Assert-CommandSucceeded 'Production frame capture GPU tests'
    $sliceBackground = Join-Path $root 'Games\LUO\Content\UI\UnityBackground.png'
    if (Test-Path -LiteralPath $sliceBackground) {
        $sliceOut = Join-Path $out 'tests\SpriteSliceHost'
        & dotnet build (Join-Path $root 'Tests\Rendering\SpriteSliceHost\Luo.Rendering.SpriteSliceHost.csproj') -c $Configuration -o $sliceOut
        Assert-CommandSucceeded 'Sprite slice host build'
        $sliceImages = Join-Path $out ('tests\SpriteSliceImages-' + [Guid]::NewGuid().ToString('N'))
        & dotnet (Join-Path $sliceOut 'Luo.Rendering.SpriteSliceHost.dll') (Join-Path $root 'Engine\Shaders') `
            $captureNative $sliceImages $sliceBackground (Join-Path $root 'Tests\Rendering\SpriteSliceHost\UnityBackground.json')
        Assert-CommandSucceeded 'Sprite slice GPU tests'
    }
    $particleProject = Join-Path $root 'Tests\Rendering\ParticleHost\Luo.Rendering.ParticleHost.csproj'
    $particleOut = Join-Path $out 'tests\ParticleHost'
    & dotnet build $particleProject -c $Configuration -o $particleOut
    Assert-CommandSucceeded 'Particle host build'
    $particleImages = Join-Path $out ('tests\ParticleImages-' + [Guid]::NewGuid().ToString('N'))
    & dotnet (Join-Path $particleOut 'Luo.Rendering.ParticleHost.dll') (Join-Path $root 'Engine\Shaders') $captureNative $particleImages
    Assert-CommandSucceeded 'Particle GPU readback tests'
    $anisotropyOut = Join-Path $out 'tests\AnisotropyHost'
    & dotnet build (Join-Path $root 'Tests\Rendering\AnisotropyHost\Luo.Rendering.AnisotropyHost.csproj') -c $Configuration -o $anisotropyOut
    Assert-CommandSucceeded 'Anisotropy host build'
    $anisotropyImages = Join-Path $out ('tests\AnisotropyImages-' + [Guid]::NewGuid().ToString('N'))
    & dotnet (Join-Path $anisotropyOut 'Luo.Rendering.AnisotropyHost.dll') (Join-Path $root 'Engine\Shaders') $captureNative $anisotropyImages
    Assert-CommandSucceeded 'Material anisotropy GPU tests'
    if (Test-Path -LiteralPath (Join-Path $root 'Games\LUO\LUO.luoproject')) {
        $menuProject = Join-Path $root 'Tests\Rendering\ProductionMenuProbe\Luo.Rendering.ProductionMenuProbe.csproj'
        $menuOut = Join-Path $out 'tests\ProductionMenuProbe'
        & dotnet build $menuProject -c $Configuration -o $menuOut
        Assert-CommandSucceeded 'Production menu probe build'
        Copy-Item -LiteralPath (Join-Path $native "$Configuration\LuoNative.dll") -Destination $menuOut -Force
        $menuImages = Join-Path $out ('tests\ProductionMenuImages-' + [Guid]::NewGuid().ToString('N'))
        $previousShader = $env:LUO_SHADER_PATH
        try {
            $env:LUO_SHADER_PATH = Join-Path $root 'Engine\Shaders\Lit.hlsl'
            & dotnet (Join-Path $menuOut 'Luo.Rendering.ProductionMenuProbe.dll') (Join-Path $root 'Games\LUO\LUO.luoproject') $captureNative $menuImages
            Assert-CommandSucceeded 'Production menu GPU readback'
        } finally { $env:LUO_SHADER_PATH = $previousShader }
    }
    $managedTest = Join-Path $root 'Tests\Rendering\Managed\Luo.Rendering.ManagedTests.csproj'
    $managedOut = Join-Path $out 'tests\RenderingManaged'
    & dotnet build $managedTest -c $Configuration -o $managedOut
    Assert-CommandSucceeded 'Managed rendering test build'
    & dotnet (Join-Path $managedOut 'Luo.Rendering.ManagedTests.dll') (Join-Path $root 'Engine\Shaders') (Join-Path $native $Configuration)
    Assert-CommandSucceeded 'Managed rendering tests'
    $fixture = Get-ChildItem -LiteralPath (Join-Path $out 'tests\Runtime') -Directory -Filter 'fixture-*' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $fixture) { throw 'Runtime test fixture missing.' }
    Copy-Item -LiteralPath (Join-Path $out 'tests\Runtime\Luo.Runtime.Tests.dll') -Destination $fixture.FullName -Force
    & dotnet (Join-Path $player 'LuoPlayer.dll') --project (Join-Path $fixture.FullName 'test.luoproject') --render-check
    Assert-CommandSucceeded 'Integrated host render check'
}
if ($RunGpuTests -and (Test-Path -LiteralPath (Join-Path $root 'Games\LUO\LUO.luoproject'))) {
    $luoProject = Join-Path $root 'Games\LUO\LUO.luoproject'
    foreach ($level in @('test.coordinate.start','test.coordinate.checkpoint','test.progress.finish')) {
        & dotnet (Join-Path $player 'LuoPlayer.dll') --project $luoProject --level $level --render-check
        Assert-CommandSucceeded "Render check $level"
    }
}
Write-Host "Player: $player\LuoPlayer.exe"
