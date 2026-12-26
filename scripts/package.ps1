#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $repo
try {
    $version = ([xml](Get-Content -LiteralPath 'Directory.Build.props' -Raw)).Project.PropertyGroup.Version
    $out = Join-Path $repo 'artifacts'
    $stage = Join-Path $out "Turna-$version-win-x64"
    $zip = Join-Path $out "Turna-$version-win-x64.zip"
    dotnet publish src/Turna -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $stage
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
    $exe = Join-Path $stage 'Turna.exe'
    $test = Start-Process -FilePath $exe -ArgumentList '--self-test' -WindowStyle Hidden -PassThru
    if (!$test.WaitForExit(45000)) { throw "Package check timed out" }
    if ($test.ExitCode -ne 0) { throw "Package check failed ($($test.ExitCode))" }
    Write-Output "PASS: packaged window, local browser and desktop profiles, helper handshake"
    $data = Get-Content -Raw -LiteralPath 'src/Turna/obj/project.assets.json' | ConvertFrom-Json -AsHashtable
    $nuget = $data.packageFolders.Keys | Select-Object -First 1
    $runtime = $data.project.frameworks.Values.downloadDependencies |
        Where-Object name -eq 'Microsoft.NETCore.App.Runtime.win-x64' |
        Select-Object -First 1
    if (!$runtime) { throw "Missing Windows runtime metadata" }
    $runtimeVersion = [regex]::Match($runtime.version,'\d+\.\d+\.\d+').Value
    $core = Join-Path $nuget "microsoft.netcore.app.runtime.win-x64/$runtimeVersion"
    $desktop = Join-Path $nuget "microsoft.windowsdesktop.app.runtime.win-x64/$runtimeVersion"
    Copy-Item -LiteralPath 'LICENSE','docs/BASLANGIC.txt' -Destination $stage
    Copy-Item -LiteralPath (Join-Path $core 'LICENSE.TXT') -Destination (Join-Path $stage 'DOTNET-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $desktop 'LICENSE') -Destination (Join-Path $stage 'WPF-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $core 'THIRD-PARTY-NOTICES.TXT') -Destination $stage
    $names = 'Turna.exe','LICENSE','BASLANGIC.txt','DOTNET-LICENSE.txt','WPF-LICENSE.txt','THIRD-PARTY-NOTICES.TXT'
    $files = $names | ForEach-Object { Join-Path $stage $_ }
    Compress-Archive -LiteralPath $files -DestinationPath $zip -Force -CompressionLevel Fastest
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $zip)" | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
    Write-Output "$zip  $hash"
}
finally {
    Pop-Location
}
