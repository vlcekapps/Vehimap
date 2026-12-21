# SPDX-License-Identifier: GPL-3.0-or-later
# CI only. No user-supplied path, disk number, drive letter or size.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:VEHIMAP_RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Only run this test on a GitHub-hosted Windows runner.'
}
$worker = Join-Path $PSScriptRoot '../tests/Vehimap.Tests.LegacyCompatibility/bin/Release/net10.0/Vehimap.Tests.LegacyCompatibility.dll'
if (-not (Test-Path -LiteralPath $worker -PathType Leaf)) { throw 'Build the Release test worker first.' }
$token = [guid]::NewGuid().ToString('N')
$label = 'VM-' + $token.Substring(0, 16)
$temp = (Resolve-Path -LiteralPath $env:RUNNER_TEMP).Path
if ($temp -notmatch '^[A-Za-z]:[\\a-zA-Z0-9._ -]+$') { throw 'Unexpected runner temp directory.' }
$image = Join-Path $temp "$token.vhdx"
$instructions = Join-Path $temp "$token.txt"
if ((Test-Path -LiteralPath $image) -or (Test-Path -LiteralPath $instructions)) { throw 'Test file already exists.' }

# DiskPart only creates a new file. All storage operations use objects resolved
# from this exact image; never select a physical disk by number or free space.
try {
    Set-Content -LiteralPath $instructions -Encoding ascii -Value ('create vdisk file="{0}" maximum=128 type=fixed' -f $image)
    diskpart.exe /s $instructions
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $image -PathType Leaf)) { throw 'VHDX creation failed.' }
    $mounted = Mount-DiskImage -ImagePath $image -PassThru
    try {
        $disk = $mounted | Get-Disk
        if ($mounted.ImagePath -ne $image -or @($disk).Count -ne 1 -or $disk.Size -ne 128MB -or
            $disk.IsBoot -or $disk.IsSystem -or $disk.PartitionStyle -ne 'RAW' -or $disk.BusType -ne 'File Backed Virtual') {
            throw 'Refusing to initialize an unexpected disk.'
        }
        $partition = $disk | Initialize-Disk -PartitionStyle MBR -PassThru |
            New-Partition -UseMaximumSize -AssignDriveLetter
        if ($partition.DiskNumber -ne $disk.Number -or $partition.Size -gt 128MB) { throw 'Unexpected partition.' }
        $volume = Format-Volume -Partition $partition -FileSystem NTFS -NewFileSystemLabel $label -Confirm:$false
        if ($volume.FileSystemLabel -ne $label -or $volume.Size -gt 128MB -or $volume.DriveLetter -notmatch '^[A-Za-z]$') {
            throw 'Unexpected volume.'
        }
        $root = "$($volume.DriveLetter):\"
        New-Item -ItemType File -Path (Join-Path $root "$token.fixture") | Out-Null
        dotnet $worker capacity-probe $root $token
        if ($LASTEXITCODE -ne 0) { throw "Restore capacity probe failed ($LASTEXITCODE)." }
    }
    finally {
        Dismount-DiskImage -ImagePath $image
    }
}
finally {
    Remove-Item -LiteralPath $instructions -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $image -PathType Leaf) {
        if ((Get-DiskImage -ImagePath $image).Attached) { throw 'Test image still mounted.' }
        Remove-Item -LiteralPath $image
    }
}
