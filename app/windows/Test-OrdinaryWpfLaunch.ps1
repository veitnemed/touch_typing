[CmdletBinding()]
param([Parameter(Mandatory)][string]$Application,[Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Use the disposable hosted Windows image, not an ordinary local profile.' }
$exe=(Resolve-Path -LiteralPath $Application).ProviderPath
if(Test-Path -LiteralPath $OutputDirectory){throw 'Use a fresh disposable output path'}
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$out=(Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$probe=Join-Path $out 'OrdinaryWpfLaunchSmoke.exe'
$oldError=$ErrorActionPreference
try{
    $options=@('/nologo','/target:exe','/platform:x64','/codepage:65001','/main:OrdinaryWpfLaunchMain',"/out:$probe",
        "/reference:$framework\WPF\UIAutomationClient.dll","/reference:$framework\WPF\UIAutomationTypes.dll",
        "/reference:$framework\WPF\WindowsBase.dll","/reference:$framework\System.Xml.dll",
        "/reference:$framework\System.Drawing.dll","/reference:$framework\System.Management.dll","/reference:$framework\System.Windows.Forms.dll",
        (Join-Path $PSScriptRoot 'LiveUiSmoke.cs'),(Join-Path $PSScriptRoot 'TypingProofClient.cs'),
        (Join-Path $PSScriptRoot 'OrdinaryWpfLaunchSmoke.cs'))
    & (Join-Path $framework 'csc.exe') @options
    if($LASTEXITCODE){throw 'Ordinary Windows launcher observer compilation failed'}
    $releaseVersion=(Get-Item -LiteralPath $exe).VersionInfo
    if ($releaseVersion.FileMajorPart -eq 2 -and $releaseVersion.FileMinorPart -eq 6 -and $releaseVersion.FileBuildPart -ge 4) {
        $render=Join-Path $out 'render'
        $renderProbe=Start-Process -FilePath $exe -ArgumentList '--qa','--check-live-render',('"{0}"' -f $render) -PassThru
        if (-not $renderProbe.WaitForExit(30000) -or $renderProbe.ExitCode -ne 0) { throw 'Packaged True Type expected-glyph render checks failed' }
    }
    $fileVersion=[version]$releaseVersion.FileVersion
    if ($fileVersion -ge [version]'2.7.6.0') {
        $render=Join-Path $out 'code-completion-render'
        $renderProbe=Start-Process -FilePath $exe -ArgumentList '--qa','--check-live-render',('"{0}"' -f $render),'--code-completion-only' -PassThru
        if (-not $renderProbe.WaitForExit(30000) -or $renderProbe.ExitCode -ne 0) {
            $result=Join-Path $render 'result.txt'
            if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result }
            throw 'Packaged code completion or practice wallpaper render checks failed'
        }
        if ($fileVersion -ge [version]'2.7.7.0' -and
            -not (Test-Path -LiteralPath (Join-Path $render 'practice-wallpaper-Exam-1280.png'))) {
            throw 'Packaged compact practice wallpaper render was skipped'
        }
    }
    $ErrorActionPreference='Continue'
    $collageExit=0
    if ($fileVersion -ge [version]'3.5.0.0') {
        $previousProfile=$env:NABIRASHKA_DEV_PROFILE
        $previousObserver=$env:QA_COLLAGE_OBSERVER
        try {
            $env:NABIRASHKA_DEV_PROFILE=Join-Path $env:RUNNER_TEMP ("collage-"+[guid]::NewGuid())
            $env:QA_COLLAGE_OBSERVER='1'
            & $probe $exe (Join-Path $out 'collage') 2>&1 | Tee-Object -FilePath (Join-Path $out 'collage.log')
            $collageExit=$LASTEXITCODE
        } finally {
            $env:NABIRASHKA_DEV_PROFILE=$previousProfile
            $env:QA_COLLAGE_OBSERVER=$previousObserver
        }
    }
    & $probe $exe $out 2>&1 | Tee-Object -FilePath (Join-Path $out 'ordinary-wpf-launch.log')
    $exitCode=$LASTEXITCODE
    if ($collageExit) { throw "Isolated Windows collage proof failed ($collageExit); $out" }
}finally{
    $ErrorActionPreference=$oldError
}
if($exitCode){throw "Ordinary Windows launcher proof failed ($exitCode); $out"}
