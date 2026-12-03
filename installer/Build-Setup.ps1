[CmdletBinding()]
param(
    [version] $Version = '1.0.0',
    [string] $DotNetRoot = (Join-Path $env:ProgramW6432 'dotnet'),
    [string] $RestoreConfigFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version.Major -gt 255 -or $Version.Minor -gt 255 -or $Version.Build -lt 0 -or
    $Version.Build -gt 65535 -or $Version.Revision -ge 0) {
    throw 'Specify an MSI version as major.minor.build (for example 1.0.0).'
}

function Get-StableGuid([string] $Identity) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $hash.ComputeHash([Text.Encoding]::UTF8.GetBytes("VpnOnFocus.WindowsInstaller/$Identity"))
        [Guid]::new([byte[]]$bytes[0..15]).ToString('B').ToUpperInvariant()
    } finally {
        $hash.Dispose()
    }
}

function Import-Table([string] $Name, [string] $Columns, [string] $Types, [string] $Keys, [string[]] $Rows) {
    $file = "$Name.idt"
    $header = @($Columns.Replace(' ', "`t"), $Types.Replace(' ', "`t"), "$Name`t$($Keys.Replace(' ', "`t"))")
    [IO.File]::WriteAllLines((Join-Path $work $file), [string[]]($header + $Rows), [Text.Encoding]::ASCII)
    $database.Import($work, $file)
}

function New-Cabinet($Files) {
    $directives = @(
        '.OPTION EXPLICIT', '.Set CabinetNameTemplate=payload.cab', '.Set DiskDirectoryTemplate=.',
        '.Set Cabinet=ON', '.Set Compress=ON', '.Set MaxDiskSize=0', '.Set CompressionType=LZX',
        '.Set CompressionMemory=18', '.Set InfFileName=payload.inf', '.Set RptFileName=payload.rpt'
    )
    foreach ($file in $Files) {
        $directives += '"payload\{0}" {1}' -f $file.Path, $file.Id
    }

    [IO.File]::WriteAllLines((Join-Path $work 'payload.ddf'), [string[]]$directives, [Text.Encoding]::ASCII)
    Push-Location -LiteralPath $work
    try {
        & (Join-Path $env:SystemRoot 'System32\makecab.exe') /V0 /F payload.ddf > cabinet.log
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath 'payload.cab' -PathType Leaf)) {
            throw "Could not build the installer cabinet. $(Get-Content -LiteralPath 'cabinet.log' -Tail 3)"
        }
    } finally {
        Pop-Location
    }
}

$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$workRoot = Join-Path $projectRoot 'obj\setup'
$work = Join-Path $workRoot ([Guid]::NewGuid().ToString('N'))
$payload = Join-Path $work 'payload'
$output = Join-Path $projectRoot 'publish\VpnOnFocus-Setup-x64.msi'
$dotnet = Join-Path $DotNetRoot 'dotnet.exe'
$coreRoot = Join-Path $DotNetRoot 'shared\Microsoft.NETCore.App'
$desktopRoot = Join-Path $DotNetRoot 'shared\Microsoft.WindowsDesktop.App'
$runtime = Get-ChildItem -LiteralPath $coreRoot -Directory | Where-Object {
    $_.Name -match '^8\.0\.\d+$' -and (Test-Path -LiteralPath (Join-Path $desktopRoot $_.Name) -PathType Container)
} | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$runtime) {
    throw 'Install the x64 .NET 8 Desktop Runtime on the build computer.'
}

$hostFxr = Get-ChildItem -LiteralPath (Join-Path $DotNetRoot 'host\fxr') -Directory | Where-Object {
    $_.Name -match '^\d+\.\d+\.\d+$' -and [version]$_.Name -ge [version]'8.0.0'
} | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (!$hostFxr) {
    throw 'The x64 .NET host library was not found.'
}

New-Item -ItemType Directory -Path $payload -Force | Out-Null
try {
    $publishArguments = @(
        'publish', (Join-Path $projectRoot 'VpnOnFocus.csproj'), '--configuration', 'Release',
        '--runtime', 'win-x64', '--self-contained', 'false', '--output', $payload,
        '-p:PublishSingleFile=true', '-p:EnableSingleFileAnalyzer=false', '-p:DebugType=embedded',
        '-p:TargetPlatformDisplayName=Windows', "-p:Version=$Version"
    )
    if ($RestoreConfigFile) {
        $publishArguments += "-p:RestoreConfigFile=$RestoreConfigFile"
    }
    & $dotnet @publishArguments
    if ($LASTEXITCODE -ne 0) {
        throw 'Application publishing failed.'
    }

    # App-local hostfxr resolves the bundled shared frameworks from this folder.
    Copy-Item -LiteralPath (Join-Path $hostFxr.FullName 'hostfxr.dll') -Destination $payload
    foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')) {
        $destination = Join-Path $payload "shared\$framework"
        New-Item -ItemType Directory -Path $destination -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $DotNetRoot "shared\$framework\$($runtime.Name)") -Destination $destination -Recurse
    }
    Copy-Item -LiteralPath (Join-Path $DotNetRoot 'LICENSE.txt') -Destination (Join-Path $payload 'dotnet-license.txt')
    Copy-Item -LiteralPath (Join-Path $DotNetRoot 'ThirdPartyNotices.txt') -Destination (Join-Path $payload 'dotnet-third-party-notices.txt')

    $directories = @{ '' = 'INSTALLFOLDER' }
    $directoryRows = [Collections.Generic.List[string]]::new()
    $directoryRows.AddRange([string[]]@(
        "TARGETDIR`t`tSourceDir", "LocalAppDataFolder`tTARGETDIR`t.",
        "ProgramsFolder`tLocalAppDataFolder`tPrograms", "INSTALLFOLDER`tProgramsFolder`tVPNONF~1|VpnOnFocus",
        "ProgramMenuFolder`tTARGETDIR`t."
    ))
    $componentRows = [Collections.Generic.List[string]]::new()
    $featureRows = [Collections.Generic.List[string]]::new()
    $fileRows = [Collections.Generic.List[string]]::new()
    $files = [Collections.Generic.List[object]]::new()
    foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse -Force | Sort-Object FullName) {
        $relative = $file.FullName.Substring($payload.Length + 1)
        $directory = ''
        foreach ($part in ([IO.Path]::GetDirectoryName($relative) -split '\\')) {
            if (!$part) { continue }
            $parent = $directories[$directory]
            $directory = if ($directory) { "$directory\$part" } else { $part }
            if (!$directories.ContainsKey($directory)) {
                $id = 'Dir{0:D4}' -f $directories.Count
                $short = 'D{0:D7}' -f $directories.Count
                $directories[$directory] = $id
                $directoryRows.Add("$id`t$parent`t$short|$part")
            }
        }

        $sequence = $files.Count + 1
        $id = if ($relative -eq 'VpnOnFocus.exe') { 'AppExe' } else { 'File{0:D4}' -f $sequence }
        $component = "Component$sequence"
        $guid = Get-StableGuid "component/$($relative.ToLowerInvariant())"
        $short = 'F{0:D7}.BIN' -f $sequence
        $componentRows.Add("$component`t$guid`t$($directories[$directory])`t256`t`t$id")
        $featureRows.Add("Main`t$component")
        $fileRows.Add("$id`t$component`t$short|$($file.Name)`t$($file.Length)`t`t`t512`t$sequence")
        $files.Add([PSCustomObject]@{ Id = $id; Path = $relative })
    }

    $shortcutGuid = Get-StableGuid 'component/start-menu'
    $componentRows.Add("MenuComponent`t$shortcutGuid`tProgramMenuFolder`t260`t`tMenuKey")
    $featureRows.Add("Main`tMenuComponent")
    New-Cabinet $files

    if (!('VpnOnFocus.Installer.MsiDatabase' -as [type])) {
        Add-Type -LiteralPath (Join-Path $PSScriptRoot 'MsiDatabase.cs')
    }
    $package = Join-Path $work 'VpnOnFocus.msi'
    $database = [VpnOnFocus.Installer.MsiDatabase]::new($package)
    try {
        $productCode = Get-StableGuid "product/$Version"
        $upgradeCode = Get-StableGuid 'upgrade/x64'
        $database.SetSummary([Guid]::NewGuid().ToString('B').ToUpperInvariant())
        Import-Table Property 'Property Value' 's72 l0' Property @(
            "ProductName`tVpnOnFocus", "ProductVersion`t$Version", "Manufacturer`tVpnOnFocus",
            "ProductLanguage`t1033", "ProductCode`t$productCode", "UpgradeCode`t$upgradeCode",
            "INSTALLLEVEL`t1", "ARPNOMODIFY`t1", "LIMITUI`t1", "SecureCustomProperties`tPREVIOUSVERSIONS;NEWERVERSION"
        )
        Import-Table Directory 'Directory Directory_Parent DefaultDir' 's72 S72 l255' Directory $directoryRows.ToArray()
        Import-Table Component 'Component ComponentId Directory_ Attributes Condition KeyPath' 's72 S38 s72 i2 S255 S72' Component $componentRows.ToArray()
        Import-Table File 'File Component_ FileName FileSize Version Language Attributes Sequence' 's72 s72 l255 i4 S72 S20 I2 i2' File $fileRows.ToArray()
        Import-Table Feature 'Feature Feature_Parent Title Description Display Level Directory_ Attributes' 's38 S38 L64 L255 I2 i2 S72 i2' Feature @(
            "Main`t`tVpnOnFocus`tVpnOnFocus`t1`t1`tINSTALLFOLDER`t0"
        )
        Import-Table FeatureComponents 'Feature_ Component_' 's38 s72' 'Feature_ Component_' $featureRows.ToArray()
        Import-Table Media 'DiskId LastSequence DiskPrompt Cabinet VolumeLabel Source' 'i2 i4 L64 S255 S32 S72' DiskId @(
            "1`t$($files.Count)`t`t#payload.cab`t`t"
        )
        Import-Table Registry 'Registry Root Key Name Value Component_' 's72 i2 l255 L255 L0 s72' Registry @(
            "MenuKey`t1`tSoftware\VpnOnFocus\Installer`tInstalledPath`t[INSTALLFOLDER]`tMenuComponent"
        )
        Import-Table Shortcut 'Shortcut Directory_ Name Component_ Target Arguments Description Hotkey Icon_ IconIndex ShowCmd WkDir' `
            's72 s72 l128 s72 s72 S255 L255 I2 S72 I2 I2 S72' Shortcut @(
            "MainShortcut`tProgramMenuFolder`tVPNONF~1|VpnOnFocus`tMenuComponent`t[#AppExe]`t`tVpnOnFocus`t`t`t`t1`tINSTALLFOLDER"
        )
        Import-Table Upgrade 'UpgradeCode VersionMin VersionMax Language Attributes Remove ActionProperty' `
            's38 S20 S20 S255 i4 S255 s72' 'UpgradeCode VersionMin VersionMax Language Attributes' @(
            "$upgradeCode`t`t$Version`t`t0`t`tPREVIOUSVERSIONS",
            "$upgradeCode`t$Version`t`t`t2`t`tNEWERVERSION"
        )
        Import-Table LaunchCondition 'Condition Description' 's255 l255' Condition @(
            "Installed OR NOT NEWERVERSION`tA newer version of VpnOnFocus is already installed."
        )
        Import-Table CustomAction 'Action Type Source Target ExtendedType' 's72 i2 S72 S255 I4' Action @(
            "RemoveAppStartup`t1106`tAppExe`t--remove-installed-startup`t"
        )
        Import-Table InstallExecuteSequence 'Action Condition Sequence' 's72 S255 I2' Action @(
            "FindRelatedProducts`t`t25", "LaunchConditions`t`t100", "CostInitialize`t`t800", "FileCost`t`t900",
            "CostFinalize`t`t1000", "InstallValidate`t`t1400", "InstallInitialize`t`t1500",
            "RemoveExistingProducts`t`t1520", "ProcessComponents`t`t1600", "UnpublishFeatures`t`t1800",
            "RemoveAppStartup`tInstalled AND REMOVE~=`"ALL`" AND NOT UPGRADINGPRODUCTCODE`t2450",
            "RemoveRegistryValues`t`t2600", "RemoveShortcuts`t`t3200", "RemoveFiles`t`t3500",
            "RemoveFolders`t`t3600", "InstallFiles`t`t4000", "CreateShortcuts`t`t4500",
            "WriteRegistryValues`t`t5000", "RegisterUser`t`t6000", "RegisterProduct`t`t6100",
            "PublishFeatures`t`t6300", "PublishProduct`t`t6400", "InstallFinalize`t`t6600"
        )
        Import-Table AdminExecuteSequence 'Action Condition Sequence' 's72 S255 I2' Action @(
            "CostInitialize`t`t800", "FileCost`t`t900", "CostFinalize`t`t1000", "InstallValidate`t`t1400",
            "InstallInitialize`t`t1500", "InstallAdminPackage`t`t3900", "InstallFiles`t`t4000", "InstallFinalize`t`t6600"
        )
        $database.AddCabinet('payload.cab', (Join-Path $work 'payload.cab'))
        $database.Commit()
    } finally {
        $database.Dispose()
    }

    New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force | Out-Null
    Move-Item -LiteralPath $package -Destination $output -Force
    Write-Output "Built $output"
} finally {
    $resolvedWork = (Resolve-Path -LiteralPath $work).ProviderPath
    $resolvedRoot = (Resolve-Path -LiteralPath $workRoot).ProviderPath + '\'
    if (!$resolvedWork.StartsWith($resolvedRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unexpected installer workspace path: $resolvedWork"
    }
    Remove-Item -LiteralPath $resolvedWork -Recurse -Force
}
