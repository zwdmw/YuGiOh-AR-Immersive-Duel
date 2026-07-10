param(
    [string]$PackageName = "com.ygo.mdpro3.quest",
    [string]$ZipPath = "D:\Yugioh_Top_Decks_2021_2026\usable_decks.zip",
    [string]$ModelPath = "",
    [string]$RemoteRelativePath = "DeckPools/usable_decks.zip",
    [string]$RemoteModelRelativePath = "A35/a35_model.json",
    [string]$Adb = "D:\Unity\Editors\6000.0.28f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
)

$ErrorActionPreference = "Stop"

if (!(Test-Path -LiteralPath $Adb -PathType Leaf)) {
    throw "adb.exe was not found: $Adb"
}

if (!(Test-Path -LiteralPath $ZipPath -PathType Leaf)) {
    throw "A35 deck zip was not found: $ZipPath"
}

if ([string]::IsNullOrWhiteSpace($ModelPath)) {
    $modelName = "models\action_advantage\critic_delta_blend_old_v1_new_mixed1200_sarsa100_a35.json"
    $modelRoot = Get-ChildItem -LiteralPath "D:\" -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like "Ygo*Agent" -and (Test-Path -LiteralPath (Join-Path $_.FullName $modelName) -PathType Leaf) } |
        Select-Object -First 1
    if ($modelRoot) {
        $ModelPath = Join-Path $modelRoot.FullName $modelName
    }
}

if (!(Test-Path -LiteralPath $ModelPath -PathType Leaf)) {
    throw "A35 model was not found: $ModelPath"
}

function Invoke-Adb {
    param(
        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]]$Arguments
    )

    & $Adb @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "adb failed: $($Arguments -join ' ')"
    }
}

$remoteRoot = "/storage/emulated/0/Android/data/$PackageName/files"
$remotePath = "$remoteRoot/$RemoteRelativePath"
$remoteDir = [IO.Path]::GetDirectoryName($remotePath).Replace("\", "/")
$remoteModelPath = "$remoteRoot/$RemoteModelRelativePath"
$remoteModelDir = [IO.Path]::GetDirectoryName($remoteModelPath).Replace("\", "/")
$localLocalesRoot = Join-Path (Split-Path -Parent $PSScriptRoot) "Data\locales"
$remoteLocalesRoot = "$remoteRoot/Data/locales"
$sizeMb = [Math]::Round((Get-Item -LiteralPath $ZipPath).Length / 1MB, 1)
$modelSizeKb = [Math]::Round((Get-Item -LiteralPath $ModelPath).Length / 1KB, 1)

Invoke-Adb start-server
Invoke-Adb shell "mkdir -p '$remoteDir'"
Write-Host "Deploying A35 deck pool ($sizeMb MB): $ZipPath -> $remotePath"
Invoke-Adb push $ZipPath $remotePath
Invoke-Adb shell "chmod g+rw '$remotePath' 2>/dev/null || true"
Invoke-Adb shell "ls -lh '$remotePath'"

Invoke-Adb shell "mkdir -p '$remoteModelDir'"
Write-Host "Deploying A35 model ($modelSizeKb KB): $ModelPath -> $remoteModelPath"
Invoke-Adb push $ModelPath $remoteModelPath
Invoke-Adb shell "chmod g+rw '$remoteModelPath' 2>/dev/null || true"
Invoke-Adb shell "ls -lh '$remoteModelPath'"

if (Test-Path -LiteralPath $localLocalesRoot -PathType Container) {
    Write-Host "Deploying bot.conf files with A35 command entries -> $remoteLocalesRoot"
    foreach ($locale in Get-ChildItem -LiteralPath $localLocalesRoot -Directory) {
        $botConfig = Join-Path $locale.FullName "bot.conf"
        if (!(Test-Path -LiteralPath $botConfig -PathType Leaf)) {
            continue
        }

        $remoteLocaleDir = "$remoteLocalesRoot/$($locale.Name)"
        Invoke-Adb shell "mkdir -p '$remoteLocaleDir'"
        Invoke-Adb push $botConfig "$remoteLocaleDir/bot.conf"
        Invoke-Adb shell "chmod g+rw '$remoteLocaleDir/bot.conf' 2>/dev/null || true"
    }
}

Write-Host "A35 Quest assets deployed. Deck zip=$RemoteRelativePath, model=$RemoteModelRelativePath"
