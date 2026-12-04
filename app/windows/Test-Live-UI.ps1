[CmdletBinding()]
param(
    [switch]$LiveUx,
    [switch]$LiveUxSmall,
    [string]$Application,
    [switch]$FullSession,
    [switch]$WorkdaySourceNote,
    [ValidateSet('on', 'off', 'dedicated')][string]$WorkdayNumLock,
    [switch]$BrowserClone,
    [switch]$ReferenceEvidence,
    [switch]$ReferenceBrowser,
    [switch]$SoftFinish,
    [switch]$NativeLayout,
    [switch]$DailyUse,
    [switch]$GnomeProfilePractice,
    [switch]$DebugDay,
    [switch]$CodeTheme,
    [switch]$PythonEditor,
    [switch]$NotebookMission,
    [switch]$ProjectFileMission,
    [switch]$EditorProjectFileMission,
    [switch]$EditorCourse,
    [switch]$LiveCoach,
    [switch]$LiveCoachHint,
    [switch]$StepRecovery,
    [int]$Seed = 20261122,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot ('ui-check-' + (Get-Date -Format 'yyyyMMdd-HHmmss')))
)
$ErrorActionPreference = 'Stop'
if ($WorkdayNumLock) { $WorkdaySourceNote = $true }
$modes = @($FullSession,$WorkdaySourceNote,$BrowserClone,$ReferenceBrowser,$SoftFinish,$NativeLayout,$DailyUse,$GnomeProfilePractice,$DebugDay,$CodeTheme,$PythonEditor,$NotebookMission,$ProjectFileMission,$EditorProjectFileMission,$EditorCourse,$LiveCoach,$LiveCoachHint,$StepRecovery) | Where-Object { [bool]$_ }
if (@($modes).Count -gt 1) { throw 'Choose only one standalone UI test mode.' }
if ($ReferenceBrowser) { $Seed = 0 }
if (-not $Application) {
    foreach ($directory in @($PSScriptRoot, (Split-Path $PSScriptRoot))) {
        $candidates = @(Get-ChildItem -LiteralPath $directory -Filter 'Nabirashka-*.exe' -File)
        if ($candidates.Count -gt 1) { throw 'Several versions found. Pass -Application to select one.' }
        if ($candidates.Count -eq 1) { $Application = $candidates[0].FullName; break }
        $legacy = Join-Path $directory 'TouchTyping.exe'
        if (Test-Path -LiteralPath $legacy) { $Application = $legacy; break }
    }
    if (-not $Application) { throw 'Pass -Application with the path to the unpacked Nabirashka executable.' }
}
$Application = (Resolve-Path -LiteralPath $Application).ProviderPath
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
$source = Join-Path $PSScriptRoot 'LiveUiSmoke.cs'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$test = Join-Path ([IO.Path]::GetTempPath()) ('TouchTyping-UI-' + [Guid]::NewGuid().ToString('n') + '.exe')
$log = Join-Path $OutputDirectory 'windows-ui.log'
$reportFile = Join-Path $OutputDirectory 'report.json'
$previousSeed = $env:TOUCH_TYPING_QA_SEED
$previousRoot = $env:TOUCH_TYPING_QA_DATA_ROOT
$report = [ordered]@{
    status = 'running'
    started = [DateTime]::UtcNow.ToString('o')
    seed = $Seed
    application = $Application
    fullSession = [bool]$FullSession
    workdaySourceNote = [bool]$WorkdaySourceNote
    workdayNumLock = $WorkdayNumLock
    browserClone = [bool]$BrowserClone
    referenceEvidence = [bool]($ReferenceEvidence -or $ReferenceBrowser -or $NativeLayout -or $BrowserClone -or $WorkdayNumLock)
    referenceBrowser = [bool]$ReferenceBrowser
    softFinish = [bool]$SoftFinish
    nativeLayout = [bool]$NativeLayout
    gnomeProfilePractice = [bool]$GnomeProfilePractice
    debugDay = [bool]$DebugDay
    codeTheme = [bool]$CodeTheme
    pythonEditor = [bool]$PythonEditor
    notebookMission = [bool]$NotebookMission
    projectFileMission = [bool]$ProjectFileMission
    editorProjectFileMission = [bool]$EditorProjectFileMission
    editorCourse = [bool]$EditorCourse
    liveCoach = [bool]$LiveCoach
    liveCoachHint = [bool]$LiveCoachHint
    stepRecovery = [bool]$StepRecovery
    profile = 'TouchTypingStudio-QA'
    log = 'windows-ui.log'
}
try {
    $env:TOUCH_TYPING_QA_SEED = $Seed.ToString([Globalization.CultureInfo]::InvariantCulture)
    $env:TOUCH_TYPING_QA_DATA_ROOT = Join-Path $OutputDirectory 'profile'
    if (($WorkdaySourceNote -or $BrowserClone -or $ReferenceBrowser -or $SoftFinish -or $NativeLayout -or $DailyUse -or $GnomeProfilePractice -or $DebugDay -or $CodeTheme -or $PythonEditor -or $NotebookMission -or $ProjectFileMission -or $EditorProjectFileMission -or $EditorCourse -or $LiveCoach -or $LiveCoachHint -or $StepRecovery) -and (Test-Path -LiteralPath $env:TOUCH_TYPING_QA_DATA_ROOT)) {
        throw 'Use a new output directory for the standalone UI check.'
    }
    $report | ConvertTo-Json | Set-Content -LiteralPath $reportFile -Encoding UTF8
    & (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 /codepage:65001 "/out:$test" `
        "/reference:$framework\WPF\UIAutomationClient.dll" "/reference:$framework\WPF\UIAutomationTypes.dll" `
        "/reference:$framework\WPF\WindowsBase.dll" "/reference:$framework\System.Xml.dll" `
        "/reference:$framework\System.Drawing.dll" "/reference:$framework\System.Windows.Forms.dll" $source 2>&1 | Tee-Object -FilePath $log
    if ($LASTEXITCODE -ne 0) { throw 'UI smoke runner compilation failed.' }
    $arguments = @($Application)
    if ($LiveUxSmall) { $arguments += '--live-ux-small' } elseif ($LiveUx) { $arguments += '--live-ux' }
    if ($FullSession) { $arguments += '--full-session' }
    if ($WorkdaySourceNote) { $arguments += '--workday-source-note' }
    if ($WorkdayNumLock) { $arguments += "--workday-numlock-$WorkdayNumLock" }
    if ($BrowserClone) { $arguments += '--browser-clone' }
    if ($ReferenceEvidence) { $arguments += '--reference-evidence' }
    if ($ReferenceBrowser) { $arguments += '--reference-browser' }
    if ($SoftFinish) { $arguments += '--soft-finish' }
    if ($NativeLayout) { $arguments += '--native-layout' }
    if ($DailyUse) { $arguments += '--daily-use' }
    if ($GnomeProfilePractice) { $arguments += '--gnome-profile' }
    if ($DebugDay) { $arguments += '--debug-day' }
    if ($CodeTheme) { $arguments += '--code-theme' }
    if ($PythonEditor) { $arguments += '--python-editor' }
    if ($NotebookMission) { $arguments += '--notebook-mission' }
    if ($ProjectFileMission) { $arguments += '--project-file-mission' }
    if ($EditorProjectFileMission) { $arguments += '--editor-project-file-mission' }
    if ($EditorCourse) { $arguments += '--editor-course' }
    if ($LiveCoach) { $arguments += '--live-coach' }
    if ($LiveCoachHint) { $arguments += '--live-coach-hint' }
    if ($StepRecovery) { $arguments += '--step-recovery' }
    # Windows PowerShell 5 wraps native stderr as errors. Do not abort the
    # pipeline on the first diagnostic line; the native exit code is the gate.
    $oldPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $test @arguments 2>&1 | Tee-Object -FilePath $log -Append
        $report.exitCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $oldPreference
    }
    if ($report.exitCode -ne 0) { throw 'Native UI smoke failed. See the last reported assertion.' }
    $report.status = 'passed'
} catch {
    $report.status = 'failed'
    $report.error = $_.Exception.Message
    throw
} finally {
    $report.finished = [DateTime]::UtcNow.ToString('o')
    $report | ConvertTo-Json | Set-Content -LiteralPath $reportFile -Encoding UTF8
    $env:TOUCH_TYPING_QA_SEED = $previousSeed
    $env:TOUCH_TYPING_QA_DATA_ROOT = $previousRoot
    if (Test-Path -LiteralPath $test) { Remove-Item -LiteralPath $test }
    Write-Output "UI report saved to $reportFile"
}
