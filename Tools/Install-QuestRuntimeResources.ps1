param(
    [string]$PackageName = "com.ygo.mdpro3.quest",
    [string]$RuntimeRoot = "D:\game\MDPro3",
    [string]$ZipRoot = "D:\game\MDPro3-AndroidAIO",
    [string]$A35DeckZip = "D:\Yugioh_Top_Decks_2021_2026\usable_decks.zip",
    [string]$A35DeckRemoteRelativePath = "DeckPools/usable_decks.zip",
    [string]$A35ModelPath = "",
    [string]$A35ModelRemoteRelativePath = "A35/a35_model.json",
    [string]$Adb = "D:\Unity\Editors\6000.0.28f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe",
    [string]$TempRoot = "D:\game\MDPro3-Quest\ResourceDeploy",
    [switch]$ForceExtractPayloadZips,
    [switch]$KeepStagedZips,
    [switch]$VerifyOnly,
    [switch]$SkipA35DeckPool,
    [switch]$SkipPictures,
    [switch]$SkipSound
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

if (!(Test-Path -LiteralPath $Adb -PathType Leaf)) {
    throw "adb.exe was not found: $Adb"
}

if (!(Test-Path -LiteralPath $ZipRoot -PathType Container)) {
    throw "Resource zip root was not found: $ZipRoot"
}

New-Item -ItemType Directory -Force -Path $TempRoot | Out-Null

$remoteRoot = "/storage/emulated/0/Android/data/$PackageName/files"
$remoteStaging = "$remoteRoot/.resource-staging"

$payloads = @(
    @{ Zip = "Data-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "." },
    @{ Zip = "Puzzle-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "." },
    @{ Zip = "Replay-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "." },
    @{ Zip = "Video-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "." },
    @{ Zip = "Android-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "." },
    @{ Zip = "Android_CrossDuel-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "Android" },
    @{ Zip = "Android_MonsterCutin-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "Android" },
    @{ Zip = "Android_MonsterCutin2-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part2.apk"; Destination = "Android" },
    @{ Zip = "Picture_Art-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part3.apk"; Destination = "Picture"; Group = "Picture" },
    @{ Zip = "Picture_Art2-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part3.apk"; Destination = "Picture"; Group = "Picture" },
    @{ Zip = "Picture_Closeup-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part3.apk"; Destination = "Picture"; Group = "Picture" },
    @{ Zip = "Picture_DIY-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part3.apk"; Destination = "Picture"; Group = "Picture" },
    @{ Zip = "Picture_OverFrame-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part3.apk"; Destination = "Picture"; Group = "Picture" },
    @{ Zip = "Sound-V1.4.4F.zip"; Apk = "MDPro3_V1.4.4-Part4.apk"; Destination = "."; Group = "Sound" }
)

if ($SkipPictures) {
    $payloads = @($payloads | Where-Object { $_.Group -ne "Picture" })
}

if ($SkipSound) {
    $payloads = @($payloads | Where-Object { $_.Group -ne "Sound" })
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

function Expand-MissingPayloadsFromApk {
    param(
        [Parameter(Mandatory = $true)][array]$Payloads
    )

    $missingByApk = @{}
    foreach ($payload in $Payloads) {
        $zipPath = Join-Path $ZipRoot $payload.Zip
        if ((Test-Path -LiteralPath $zipPath -PathType Leaf) -and !$ForceExtractPayloadZips) {
            continue
        }

        if (!$missingByApk.ContainsKey($payload.Apk)) {
            $missingByApk[$payload.Apk] = New-Object System.Collections.Generic.List[string]
        }
        $missingByApk[$payload.Apk].Add($payload.Zip)
    }

    foreach ($apkName in $missingByApk.Keys) {
        $apkPath = Join-Path $ZipRoot $apkName
        if (!(Test-Path -LiteralPath $apkPath -PathType Leaf)) {
            throw "Required AIO apk was not found: $apkPath"
        }

        $needed = @{}
        foreach ($zipName in $missingByApk[$apkName]) {
            $needed[$zipName] = $true
        }

        Write-Host "Extracting payload zips from $apkPath"
        $apkArchive = [IO.Compression.ZipFile]::OpenRead($apkPath)
        try {
            foreach ($entry in $apkArchive.Entries) {
                if (!$entry.FullName.StartsWith("assets/", [StringComparison]::OrdinalIgnoreCase)) {
                    continue
                }

                $fileName = [IO.Path]::GetFileName($entry.FullName)
                if (!$needed.ContainsKey($fileName)) {
                    continue
                }

                $target = Join-Path $ZipRoot $fileName
                if ((Test-Path -LiteralPath $target -PathType Leaf) -and !$ForceExtractPayloadZips) {
                    continue
                }

                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
                Write-Host "Extracted $target"
            }
        }
        finally {
            $apkArchive.Dispose()
        }
    }
}

function Update-RemoteConfigMarkers {
    param(
        [Parameter(Mandatory = $true)][string[]]$Markers
    )

    $remoteConfig = "$remoteRoot/Data/config.conf"
    $localConfig = Join-Path $TempRoot "config.conf"
    $forcedSettings = [ordered]@{
        Language = "zh-CN"
        CardLanguage = "zh-CN"
    }

    $existingLines = & $Adb shell "cat '$remoteConfig' 2>/dev/null"
    if ($LASTEXITCODE -ne 0) {
        $existingLines = @()
    }

    $markerSet = @{}
    foreach ($marker in $Markers) {
        $markerSet[$marker] = $true
    }
    foreach ($key in $forcedSettings.Keys) {
        $markerSet[$key] = $true
    }

    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($line in $existingLines) {
        $cleanLine = ($line -replace "`r", "").TrimEnd()
        if ([string]::IsNullOrWhiteSpace($cleanLine)) {
            continue
        }

        $key = ($cleanLine -split "->", 2)[0]
        if (!$markerSet.ContainsKey($key)) {
            $lines.Add($cleanLine)
        }
    }

    foreach ($marker in $Markers) {
        $lines.Add("$marker->1")
    }
    foreach ($key in $forcedSettings.Keys) {
        $lines.Add("$key->$($forcedSettings[$key])")
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($localConfig, (($lines -join "`r`n") + "`r`n"), $utf8NoBom)
    Invoke-Adb shell "mkdir -p '$remoteRoot/Data'"
    Invoke-Adb push $localConfig $remoteConfig
    Invoke-Adb shell "chmod g+rw '$remoteConfig' 2>/dev/null || true"
}

function Ensure-RemoteAppDirectory {
    param(
        [Parameter(Mandatory = $true)][string]$RemotePath
    )

    & $Adb shell "run-as $PackageName mkdir -p '$RemotePath' 2>/dev/null"
    if ($LASTEXITCODE -eq 0) {
        return
    }

    & $Adb shell "mkdir -p '$RemotePath' 2>/dev/null"
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "Could not create remote directory directly. Existing directory is required for adb push: $RemotePath"
    }
}

function Deploy-A35DeckPool {
    if ($SkipA35DeckPool) {
        return
    }

    if ([string]::IsNullOrWhiteSpace($A35DeckZip)) {
        return
    }

    if (!(Test-Path -LiteralPath $A35DeckZip -PathType Leaf)) {
        Write-Warning "A35 deck zip was not found, skipping: $A35DeckZip"
        return
    }

    $remoteDeckZip = "$remoteRoot/$A35DeckRemoteRelativePath"
    $remoteDeckDir = [IO.Path]::GetDirectoryName($remoteDeckZip).Replace("\", "/")
    $sizeMb = [Math]::Round((Get-Item -LiteralPath $A35DeckZip).Length / 1MB, 1)
    Write-Host "Deploying A35 deck pool ($sizeMb MB) -> $remoteDeckZip"
    Invoke-Adb shell "mkdir -p '$remoteDeckDir'"
    Invoke-Adb push $A35DeckZip $remoteDeckZip
    Invoke-Adb shell "chmod g+rw '$remoteDeckZip' 2>/dev/null || true"

    if ([string]::IsNullOrWhiteSpace($A35ModelPath)) {
        $modelName = "models\action_advantage\critic_delta_blend_old_v1_new_mixed1200_sarsa100_a35.json"
        $modelRoot = Get-ChildItem -LiteralPath "D:\" -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -like "Ygo*Agent" -and (Test-Path -LiteralPath (Join-Path $_.FullName $modelName) -PathType Leaf) } |
            Select-Object -First 1
        if ($modelRoot) {
            $A35ModelPath = Join-Path $modelRoot.FullName $modelName
        }
    }

    if (![string]::IsNullOrWhiteSpace($A35ModelPath)) {
        if (!(Test-Path -LiteralPath $A35ModelPath -PathType Leaf)) {
            Write-Warning "A35 model was not found, skipping: $A35ModelPath"
            return
        }

        $remoteModel = "$remoteRoot/$A35ModelRemoteRelativePath"
        $remoteModelDir = [IO.Path]::GetDirectoryName($remoteModel).Replace("\", "/")
        $modelSizeKb = [Math]::Round((Get-Item -LiteralPath $A35ModelPath).Length / 1KB, 1)
        Write-Host "Deploying A35 model ($modelSizeKb KB) -> $remoteModel"
        Invoke-Adb shell "mkdir -p '$remoteModelDir'"
        Invoke-Adb push $A35ModelPath $remoteModel
        Invoke-Adb shell "chmod g+rw '$remoteModel' 2>/dev/null || true"
    }
}

function Deploy-BotConfigs {
    $localLocalesRoot = Join-Path $PSScriptRoot "..\Data\locales"
    if (!(Test-Path -LiteralPath $localLocalesRoot -PathType Container)) {
        Write-Warning "Local Data/locales folder was not found, skipping bot.conf deploy: $localLocalesRoot"
        return
    }

    $remoteLocalesRoot = "$remoteRoot/Data/locales"
    Write-Host "Deploying bot.conf files -> $remoteLocalesRoot"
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

function Deploy-RuntimeFolder {
    param(
        [Parameter(Mandatory = $true)][string]$LocalFolder,
        [Parameter(Mandatory = $true)][string]$RemoteFolder
    )

    if (!(Test-Path -LiteralPath $LocalFolder -PathType Container)) {
        Write-Warning "Optional runtime folder was not found: $LocalFolder"
        return
    }

    $sourceRoot = [IO.Path]::GetFullPath($LocalFolder).TrimEnd('\', '/')
    $files = @(Get-ChildItem -LiteralPath $sourceRoot -Recurse -File)
    $totalBytes = ($files | Measure-Object -Property Length -Sum).Sum
    if ($null -eq $totalBytes) {
        $totalBytes = 0
    }

    $archiveBase = $RemoteFolder
    if ($archiveBase.StartsWith($remoteRoot, [StringComparison]::Ordinal)) {
        $archiveBase = $archiveBase.Substring($remoteRoot.Length).TrimStart('/')
    }
    if ([string]::IsNullOrWhiteSpace($archiveBase)) {
        $archiveBase = [IO.Path]::GetFileName($sourceRoot)
    }

    $archiveName = "Runtime_" + ([Regex]::Replace($archiveBase.Replace('/', '_'), '[^A-Za-z0-9._-]+', '_')) + ".zip"
    $localZip = Join-Path $TempRoot $archiveName
    $remoteZip = "$remoteStaging/$archiveName"

    if (Test-Path -LiteralPath $localZip -PathType Leaf) {
        Remove-Item -LiteralPath $localZip -Force
    }

    $sizeMb = [Math]::Round($totalBytes / 1MB, 1)
    Write-Host "Packing runtime folder $LocalFolder ($($files.Count) files, $sizeMb MB)"
    [IO.Compression.ZipFile]::CreateFromDirectory($sourceRoot, $localZip, [IO.Compression.CompressionLevel]::Fastest, $false)

    $zipSizeMb = [Math]::Round((Get-Item -LiteralPath $localZip).Length / 1MB, 1)
    Write-Host "Deploying $archiveName ($zipSizeMb MB) -> $RemoteFolder"
    Invoke-Adb push $localZip $remoteZip

    if (!$RemoteFolder.StartsWith("$remoteRoot/", [StringComparison]::Ordinal)) {
        throw "Refusing to replace remote folder outside app data: $RemoteFolder"
    }

    Invoke-Adb shell "rm -rf '$RemoteFolder' && mkdir -p '$RemoteFolder' && unzip -oq '$remoteZip' -d '$RemoteFolder'"
    Invoke-Adb shell "chmod -R g+rwX '$RemoteFolder' 2>/dev/null || true"

    if (!$KeepStagedZips) {
        Invoke-Adb shell "rm -f '$remoteZip'"
    }
}

function Write-QuestResourceManifest {
    $directoryRequirements = @(
        @{ Path = "Android/MasterDuel"; MinimumFiles = 1000 },
        @{ Path = "Android/MasterDuel/Mat"; MinimumFiles = 20 },
        @{ Path = "Android/MasterDuel/Timeline"; MinimumFiles = 100 },
        @{ Path = "Android/CrossDuel"; MinimumFiles = 20 },
        @{ Path = "Android/MonsterCutin"; MinimumFiles = 100 },
        @{ Path = "Expansions"; MinimumFiles = 10 },
        @{ Path = "Picture/Card"; MinimumFiles = 100 },
        @{ Path = "Picture/Closeup"; MinimumFiles = 100 }
    )
    $criticalFiles = @(
        "Android/MasterDuel/Mat/Mat_001_near",
        "Android/MasterDuel/Mat/Mat_001_far",
        "Android/MasterDuel/Mat/Mat_013_near",
        "Android/MasterDuel/Mat/Mat_013_far",
        "Android/MasterDuel/Mat/Mat_042_near",
        "Android/MasterDuel/Mat/Mat_042_far"
    )

    $directoryCommand = New-Object System.Text.StringBuilder
    foreach ($requirement in $directoryRequirements) {
        $relativePath = $requirement.Path
        $command = 'p=''{0}/{1}''; if [ -d "$p" ]; then c=$(find "$p" -type f 2>/dev/null | wc -l); k=$(du -sk "$p" 2>/dev/null | cut -f1); echo ''{1}|''$c''|''$k; else echo ''{1}|0|0''; fi; ' -f $remoteRoot, $relativePath
        [void]$directoryCommand.Append($command)
    }

    $directoryOutput = @(& $Adb shell $directoryCommand.ToString())
    if ($LASTEXITCODE -ne 0) {
        throw "adb failed while collecting Quest resource directory inventory"
    }

    $directories = @()
    foreach ($line in $directoryOutput) {
        $parts = ([string]$line).Trim() -split '\|'
        if ($parts.Count -ne 3) {
            continue
        }
        $requirement = $directoryRequirements | Where-Object { $_.Path -eq $parts[0] } | Select-Object -First 1
        $count = [int64]$parts[1]
        $minimum = [int64]$requirement.MinimumFiles
        $directories += [ordered]@{
            path = $parts[0]
            files = $count
            sizeKiB = [int64]$parts[2]
            minimumFiles = $minimum
            valid = $count -ge $minimum
        }
    }

    $invalidDirectories = @($directories | Where-Object { !$_.valid })
    if ($invalidDirectories.Count -gt 0) {
        $details = ($invalidDirectories | ForEach-Object { "$($_.path)=$($_.files)/$($_.minimumFiles)" }) -join ", "
        throw "Quest resource directory validation failed: $details"
    }

    $criticalCommand = New-Object System.Text.StringBuilder
    foreach ($relativePath in $criticalFiles) {
        $command = 'p=''{0}/{1}''; if [ -f "$p" ]; then s=$(stat -c %s "$p" 2>/dev/null); h=$(sha256sum "$p" 2>/dev/null | cut -d'' '' -f1); echo ''{1}|''$s''|''$h; else echo ''{1}|0|missing''; fi; ' -f $remoteRoot, $relativePath
        [void]$criticalCommand.Append($command)
    }

    $criticalOutput = @(& $Adb shell $criticalCommand.ToString())
    if ($LASTEXITCODE -ne 0) {
        throw "adb failed while validating critical Quest resources"
    }

    $critical = @()
    foreach ($line in $criticalOutput) {
        $parts = ([string]$line).Trim() -split '\|'
        if ($parts.Count -ne 3) {
            continue
        }
        $size = [int64]$parts[1]
        $critical += [ordered]@{
            path = $parts[0]
            sizeBytes = $size
            sha256 = $parts[2]
            valid = $size -gt 0 -and $parts[2] -ne "missing"
        }
    }

    $invalidCritical = @($critical | Where-Object { !$_.valid })
    if ($invalidCritical.Count -gt 0) {
        throw "Critical Quest resources are missing: $(($invalidCritical.path) -join ', ')"
    }

    Write-Host "Hashing source resource payloads for manifest..."
    $payloadManifest = @()
    foreach ($payload in $payloads) {
        $zipPath = Join-Path $ZipRoot $payload.Zip
        $item = Get-Item -LiteralPath $zipPath
        $payloadManifest += [ordered]@{
            file = $payload.Zip
            destination = $payload.Destination
            sizeBytes = $item.Length
            sha256 = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }

    $manifest = [ordered]@{
        schemaVersion = 1
        generatedUtc = [DateTime]::UtcNow.ToString("o")
        packageName = $PackageName
        remoteRoot = $remoteRoot
        payloads = $payloadManifest
        directories = $directories
        criticalFiles = $critical
    }

    $manifestPath = Join-Path $TempRoot "quest-resource-manifest.json"
    $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    Invoke-Adb push $manifestPath "$remoteRoot/quest-resource-manifest.json"
    Invoke-Adb shell "chmod g+rw '$remoteRoot/quest-resource-manifest.json' 2>/dev/null || true"
    Write-Host "Quest resource manifest installed: $remoteRoot/quest-resource-manifest.json"
}

Expand-MissingPayloadsFromApk -Payloads $payloads

Invoke-Adb start-server
if ($VerifyOnly) {
    Write-QuestResourceManifest
    Write-Host "Quest runtime resource verification completed without redeploying payloads."
    exit 0
}

Invoke-Adb shell "mkdir -p '$remoteRoot' '$remoteStaging'"
Deploy-A35DeckPool
Deploy-BotConfigs

$markers = New-Object System.Collections.Generic.List[string]

foreach ($payload in $payloads) {
    $zipPath = Join-Path $ZipRoot $payload.Zip
    if (!(Test-Path -LiteralPath $zipPath -PathType Leaf)) {
        throw "Required payload zip was not found after extraction: $zipPath"
    }

    $remoteZip = "$remoteStaging/$($payload.Zip)"
    $remoteDestination = $remoteRoot
    if ($payload.Destination -ne ".") {
        $remoteDestination = "$remoteRoot/$($payload.Destination)"
    }

    $sizeMb = [Math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 1)
    Write-Host "Deploying $($payload.Zip) ($sizeMb MB) -> $remoteDestination"
    Invoke-Adb push $zipPath $remoteZip
    Invoke-Adb shell "mkdir -p '$remoteDestination' && unzip -oq '$remoteZip' -d '$remoteDestination'"
    Invoke-Adb shell "chmod -R g+rwX '$remoteDestination' 2>/dev/null || true"

    if (!$KeepStagedZips) {
        Invoke-Adb shell "rm -f '$remoteZip'"
    }

    $marker = [IO.Path]::GetFileNameWithoutExtension($payload.Zip) + "_install"
    $markers.Add($marker)
}

Update-RemoteConfigMarkers -Markers $markers.ToArray()

Deploy-RuntimeFolder `
    -LocalFolder (Join-Path $RuntimeRoot "Expansions") `
    -RemoteFolder "$remoteRoot/Expansions"

if (!$SkipPictures) {
    Deploy-RuntimeFolder `
        -LocalFolder (Join-Path $RuntimeRoot "Picture\Art") `
        -RemoteFolder "$remoteRoot/Picture/Art"

    Deploy-RuntimeFolder `
        -LocalFolder (Join-Path $RuntimeRoot "Picture\Art2") `
        -RemoteFolder "$remoteRoot/Picture/Art2"

    Deploy-RuntimeFolder `
        -LocalFolder (Join-Path $RuntimeRoot "Picture\Art3D") `
        -RemoteFolder "$remoteRoot/Picture/Art3D"

    Deploy-RuntimeFolder `
        -LocalFolder (Join-Path $RuntimeRoot "Picture\Card") `
        -RemoteFolder "$remoteRoot/Picture/Card"

    Deploy-RuntimeFolder `
        -LocalFolder (Join-Path $RuntimeRoot "Picture\CardGenerated") `
        -RemoteFolder "$remoteRoot/Picture/CardGenerated"

    Deploy-RuntimeFolder `
        -LocalFolder (Join-Path $RuntimeRoot "Picture\Closeup") `
        -RemoteFolder "$remoteRoot/Picture/Closeup"
}

Deploy-RuntimeFolder `
    -LocalFolder (Join-Path $RuntimeRoot "Android\MasterDuel") `
    -RemoteFolder "$remoteRoot/Android/MasterDuel"

Deploy-RuntimeFolder `
    -LocalFolder (Join-Path $RuntimeRoot "Android\MonsterCutin") `
    -RemoteFolder "$remoteRoot/Android/MonsterCutin"

Deploy-RuntimeFolder `
    -LocalFolder (Join-Path $RuntimeRoot "Android\MonsterCutin2") `
    -RemoteFolder "$remoteRoot/Android/MonsterCutin2"

Write-Host "Quest runtime resource diagnostics:"
& $Adb shell "for d in Picture/Card Picture/CardGenerated Picture/Art Picture/Art2 Picture/Closeup Expansions Expansions/pics Expansions/art Android/MasterDuel Android/MonsterCutin Android/MonsterCutin2; do p='$remoteRoot/'`$d; if [ -d `"`$p`" ]; then c=`$(find `"`$p`" -maxdepth 1 -type f 2>/dev/null | wc -l); echo `"`$d files=`$c`"; else echo `"`$d missing`"; fi; done"

Write-QuestResourceManifest

if (!$KeepStagedZips) {
    Invoke-Adb shell "rmdir '$remoteStaging' 2>/dev/null || true"
}

Invoke-Adb shell "chmod -R g+rwX '$remoteRoot'"

Write-Host "Quest runtime resources deployed to $remoteRoot"
