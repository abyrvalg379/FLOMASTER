# Invoked from the embedded resource with a prevalidated ZIP and its digest.
function Invoke-FlomasterBundleUpdate {
    param([string]$Archive, [string]$Executable, [string]$Digest, [int]$LauncherId)
    $ErrorActionPreference = 'Stop'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $base = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Executable))
    if ([IO.Path]::GetFileName($Executable) -ne 'FLOMASTER.exe' -or ![IO.File]::Exists($Executable)) {
        throw 'Missing FLOMASTER.exe'
    }
    $work = Join-Path $base ('.flomaster-' + [guid]::NewGuid().ToString('N'))
    $next = Join-Path $work 'next'
    $old = Join-Path $work 'old'
    function Move-FlomasterPart([string]$from, [string]$to) {
        if ([IO.File]::Exists($from)) { [IO.File]::Move($from, $to) }
        else { [IO.Directory]::Move($from, $to) }
    }
    $saved = @()
    $applied = @()
    $retain = $false
    $mutex = [Threading.Mutex]::new($false, 'Global\FLOMASTER_BundleUpdate')
    $locked = $false
    try {
        try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
        if (!$locked) { throw 'Another FLOMASTER update is in progress.' }
        [void][IO.Directory]::CreateDirectory($next)
        [void][IO.Directory]::CreateDirectory($old)
        $local = Join-Path $work 'package.zip'
        [IO.File]::Copy($Archive, $local)
        if ((Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash -ne $Digest) { throw 'Package changed' }
        [IO.Compression.ZipFile]::ExtractToDirectory($local, $next)
        $parts = @('ocio', 'FLOMASTER.exe')
        $checks = @{}
        foreach ($part in $parts) {
            $source = Join-Path $next $part
            foreach ($file in Get-ChildItem -LiteralPath $source -File -Force -Recurse) {
                $checks[$file.FullName.Substring($next.Length + 1)] = (Get-FileHash -LiteralPath $file.FullName).Hash
            }
        }
        if (!$checks.ContainsKey('FLOMASTER.exe')) { throw 'Invalid package' }
        if ($LauncherId -gt 0) {
            $launcher = Get-Process -Id $LauncherId -ErrorAction SilentlyContinue
            if ($launcher -and !$launcher.WaitForExit(30000)) { throw 'FLOMASTER is still running.' }
        }
        foreach ($part in $parts) {
            $dest = Join-Path $base $part
            if (Test-Path -LiteralPath $dest) {
                Move-FlomasterPart $dest (Join-Path $old $part)
                $saved += $part
            }
            Move-FlomasterPart (Join-Path $next $part) $dest
            $applied += $part
        }
        foreach ($entry in $checks.GetEnumerator()) {
            if ((Get-FileHash -LiteralPath (Join-Path $base $entry.Key)).Hash -ne $entry.Value) {
                throw "Verification failed for $($entry.Key)"
            }
        }
    } catch {
        $reason = $_.Exception.Message
        foreach ($part in @('FLOMASTER.exe', 'ocio')) {
            try {
                $dest = Join-Path $base $part
                if ($applied -contains $part) { Move-FlomasterPart $dest (Join-Path $next $part) }
                if ($saved -contains $part) { Move-FlomasterPart (Join-Path $old $part) $dest }
            } catch { $retain = $true }
        }
        if ($retain) { throw "Rollback incomplete. Recovery files: $work. $reason" }
        throw "Update cancelled. Original files retained. $reason"
    } finally {
        if ($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
        if (!$retain -and [IO.Directory]::Exists($work)) {
            try { [IO.Directory]::Delete($work, $true) } catch { Write-Warning $_ }
        }
    }
}
