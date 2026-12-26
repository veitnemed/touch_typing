param([switch]$DesktopShortcut, [switch]$Stage, [string]$StageDirectory, [switch]$LegacyOnly,
      [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')][string]$BuildVersion)
$ErrorActionPreference = 'Stop'
if ($StageDirectory -and (-not $Stage -or $DesktopShortcut)) {
    throw 'StageDirectory requires -Stage and cannot be combined with -DesktopShortcut.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path $compiler
$references = @(
    'System.dll', 'System.Core.dll', 'System.Xml.dll', 'System.IO.Compression.dll', 'Microsoft.CSharp.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll',
    'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll', 'System.Xaml.dll'
) | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Select-Object -ExpandProperty FullName
$arcadeResources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'assets\arcade') -Filter '*.png' -File |
    ForEach-Object { "/resource:$($_.FullName),TouchTyping.Arcade.$($_.Name)" }
$soundSource = Join-Path $PSScriptRoot 'assets\sound'
if (-not $BuildVersion) {
    $project = [xml](Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'windows/TouchTyping.Windows.csproj'))
    $BuildVersion = $project.Project.PropertyGroup.Version
}
$baseName = 'Nabirashka-' + $BuildVersion
$appPath = Join-Path $PSScriptRoot ($baseName + '.exe')
if ($StageDirectory) {
    $stageFolder = Get-Item -LiteralPath $StageDirectory
    if (-not $stageFolder.PSIsContainer) { throw 'StageDirectory must be a directory.' }
    $appPath = Join-Path $stageFolder.FullName ($baseName + '.exe')
    if ((Test-Path -LiteralPath $appPath) -or (Test-Path -LiteralPath ($appPath + '.config'))) {
        throw 'The staged executable or configuration already exists.'
    }
} elseif ($Stage -or (Get-Process -Name $baseName -ErrorAction SilentlyContinue | Where-Object Path -eq $appPath)) {
    # The running image is locked. Update the shortcuts to a sibling build for the next launch.
    $appPath = Join-Path $PSScriptRoot ($baseName + '-' + (Get-Date -Format 'yyyyMMddHHmmssfff') + '.exe')
}
$versionSource = Join-Path ([IO.Path]::GetTempPath()) ('Nabirashka-version-' + [Guid]::NewGuid().ToString('N') + '.cs')
$numericVersion = ($BuildVersion -split '-', 2)[0] + '.0'
try {
    [IO.File]::WriteAllText($versionSource, "[assembly: System.Reflection.AssemblyVersion(`"$numericVersion`")]`n[assembly: System.Reflection.AssemblyFileVersion(`"$numericVersion`")]")
    $compilerOutput = & $compiler /nologo /target:winexe /optimize+ /platform:x64 /codepage:65001 `
    "/win32icon:$PSScriptRoot\assets\brand\touch-typing.ico" "/win32manifest:$PSScriptRoot\app.manifest" "/out:$appPath" "/resource:$PSScriptRoot\linux\hands.png,TouchTyping.Hands.png" `
    "/resource:$PSScriptRoot\linux\category-vscode.png,TouchTyping.Category.vscode.png" `
    "/resource:$PSScriptRoot\linux\category-chrome.png,TouchTyping.Category.chrome.png" `
    "/resource:$PSScriptRoot\linux\result-time.png,TouchTyping.Result.time.png" `
    "/resource:$PSScriptRoot\linux\result-count.png,TouchTyping.Result.count.png" `
    "/resource:$PSScriptRoot\linux\result-speed.png,TouchTyping.Result.speed.png" `
    "/resource:$PSScriptRoot\linux\result-accuracy.png,TouchTyping.Result.accuracy.png" @arcadeResources @references @sources $versionSource
} finally {
    if (Test-Path -LiteralPath $versionSource) { Remove-Item -LiteralPath $versionSource }
}
if ($LASTEXITCODE -ne 0) {
    throw ('TouchTyping compilation failed.' + [Environment]::NewLine + ($compilerOutput -join [Environment]::NewLine))
}
foreach ($diagnostic in $compilerOutput) { Write-Warning $diagnostic }
$config = Join-Path $PSScriptRoot 'TouchTyping.exe.config'
if ($appPath + '.config' -ne $config) { Copy-Item -LiteralPath $config -Destination ($appPath + '.config') }
$soundDirectory = Join-Path (Split-Path -Parent $appPath) 'sound'
$aircheck = Join-Path (Split-Path -Parent $appPath) 'aircheck'
[void][IO.Directory]::CreateDirectory($aircheck)
foreach ($file in @('wgn09.air', 'README.md', 'chronicle.json')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "assets\aircheck\$file") -Destination $aircheck
}
[void][IO.Directory]::CreateDirectory($soundDirectory)
Get-ChildItem -LiteralPath $soundSource -Filter '*.wav' -File | Copy-Item -Destination $soundDirectory
$soundLicenses = Join-Path (Split-Path -Parent $appPath) 'sound-licenses'
[void][IO.Directory]::CreateDirectory($soundLicenses)
foreach ($notice in @('LICENSE-ridiculous-coding.txt', 'LICENSE-john-watson.txt', 'README.md')) {
    Copy-Item -LiteralPath (Join-Path $soundSource $notice) -Destination $soundLicenses
}
if (-not $LegacyOnly) {
    $fontSource = Join-Path $PSScriptRoot 'assets\fonts'
    $fontDirectory = Join-Path (Split-Path -Parent $appPath) 'fonts'
    [void][IO.Directory]::CreateDirectory($fontDirectory)
    foreach ($fontFile in @('Roboto-Regular.ttf', 'Roboto-Medium.ttf', 'Roboto-Bold.ttf', 'OFL.txt', 'ROBOTO-SOURCE.txt', 'PixelifySans.ttf', 'PixelifySans-OFL.txt', 'DejaVuSansMono.ttf', 'DejaVuSansMono-LICENSE.txt')) {
        Copy-Item -LiteralPath (Join-Path $fontSource $fontFile) -Destination $fontDirectory
    }
    $project = Join-Path $PSScriptRoot 'linux\engine\TouchTyping.Engine.csproj'
    $engineDirectory = Join-Path (Split-Path -Parent $appPath) 'engine'
    $sdk = (Get-Command dotnet -ErrorAction Stop).Source
    $engineOutput = & $sdk publish $project -c Release -r win-x64 --self-contained true -p:DebugType=none -p:DebugSymbols=false -o $engineDirectory
    if ($LASTEXITCODE -ne 0) {
        throw ('TouchTyping engine publish failed.' + [Environment]::NewLine + ($engineOutput -join [Environment]::NewLine))
    }
    $deps = Get-Content -Raw -LiteralPath (Join-Path $engineDirectory 'TouchTyping.Engine.deps.json') | ConvertFrom-Json
    $runtimeKey = $deps.libraries.PSObject.Properties.Name | Where-Object { $_ -like 'runtimepack.Microsoft.NETCore.App.Runtime.win-x64/*' } | Select-Object -First 1
    if (-not $runtimeKey) { throw 'Cannot determine bundled .NET runtime version.' }
    $runtimeVersion = ($runtimeKey -split '/')[1]
    $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $runtimePackage = Join-Path $packages "microsoft.netcore.app.runtime.win-x64\$runtimeVersion"
    foreach ($license in @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')) {
        Copy-Item -LiteralPath (Join-Path $runtimePackage $license) -Destination $engineDirectory
    }
}
if ($Stage) {
    Write-Output $appPath
    return
}

$shell = New-Object -ComObject WScript.Shell
$entries = @(
    @{ Name = 'Nabirashka'; Mode = '--typing' },
    @{ Name = 'Windows без мыши'; Mode = '--windows' }
)
if (-not $LegacyOnly) {
    $entries = @(@{ Name = 'Nabirashka - Live'; Mode = '--live' }) + $entries
}
foreach ($entry in $entries) {
    $shortcut = $shell.CreateShortcut((Join-Path $PSScriptRoot ($entry.Name + '.lnk')))
    $shortcut.TargetPath = $appPath
    $shortcut.WorkingDirectory = $PSScriptRoot
    $shortcut.Arguments = $entry.Mode
    $shortcut.Save()
    if ($DesktopShortcut) {
        $desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
        $shortcut = $shell.CreateShortcut((Join-Path $desktop ($entry.Name + '.lnk')))
        $shortcut.TargetPath = $appPath
        $shortcut.WorkingDirectory = $PSScriptRoot
        $shortcut.Arguments = $entry.Mode
        $shortcut.Save()
    }
}
Write-Output $appPath
