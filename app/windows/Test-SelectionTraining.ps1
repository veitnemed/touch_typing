[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Application,
    [Parameter(Mandatory)][string]$OutputDirectory
)
# Run on an interactive Windows desktop. The profile and process belong to this test.
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Application).ProviderPath
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new empty evidence directory.' }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$out = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$probe = Join-Path $out 'SelectionTrainingSmoke.exe'
$options = @('/nologo', '/target:exe', '/platform:x64', '/codepage:65001',
    '/main:SelectionTrainingSmokeMain', "/out:$probe",
    "/reference:$framework/WPF/UIAutomationClient.dll", "/reference:$framework/WPF/UIAutomationTypes.dll",
    "/reference:$framework/WPF/WindowsBase.dll", "/reference:$framework/System.Xml.dll",
    "/reference:$framework/System.Drawing.dll", "/reference:$framework/System.Windows.Forms.dll",
    "/reference:$framework/System.Web.Extensions.dll",
    (Join-Path $PSScriptRoot 'LiveUiSmoke.cs'), (Join-Path $PSScriptRoot 'SelectionTrainingSmoke.cs'), (Join-Path $PSScriptRoot 'LiveWalk.cs'),
    (Join-Path $PSScriptRoot 'TypingProofClient.cs'))
& (Join-Path $framework 'csc.exe') @options
if ($LASTEXITCODE) { throw "Cannot compile selection WPF observer ($LASTEXITCODE)." }
$oldRoot = $env:TOUCH_TYPING_QA_DATA_ROOT
$oldSeed = $env:TOUCH_TYPING_QA_SEED
$oldLegacy = $env:TOUCH_TYPING_QA_LEGACY_LIVE
$oldPreference = $ErrorActionPreference
try {
    $env:TOUCH_TYPING_QA_DATA_ROOT = Join-Path $out 'profile'
    $env:TOUCH_TYPING_QA_SEED = '1'
    $env:TOUCH_TYPING_QA_LEGACY_LIVE = $null
    $ErrorActionPreference = 'Continue'
    & $probe $exe $out 2>&1 | Tee-Object -FilePath (Join-Path $out 'selection-training.log')
    $exitCode = $LASTEXITCODE
} finally {
    $ErrorActionPreference = $oldPreference
    $env:TOUCH_TYPING_QA_DATA_ROOT = $oldRoot
    $env:TOUCH_TYPING_QA_SEED = $oldSeed
    $env:TOUCH_TYPING_QA_LEGACY_LIVE = $oldLegacy
}
if ($exitCode) { throw "Selection WPF gate failed ($exitCode). See $out." }
