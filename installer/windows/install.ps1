<#
.SYNOPSIS
  UML Diagram Draw Tool - felhasználói telepítő Windowsra (rendszergazdai jog nélkül).

.DESCRIPTION
  A kicsomagolt mappából futtatva a programot a %LOCALAPPDATA%\Programs\UmlTool mappába másolja, parancsikont tesz a Start menübe
  (kérésre az Asztalra is), társítja a .umlproj fájlokat, és felveszi az Alkalmazások és funkciók listájára.
  Dupla kattintással az install.cmd indítja (az nem kér végrehajtási házirend-módosítást).

  .\install.ps1               telepítés
  .\install.ps1 -Desktop      telepítés Asztali parancsikonnal
  .\install.ps1 -Uninstall    eltávolítás (a felhasználói adatok - %APPDATA%\UmlTool - megmaradnak)
  .\install.ps1 -Uninstall -Purge   eltávolítás a felhasználói adatokkal együtt
#>
[CmdletBinding()]
param(
    [switch]$Uninstall,
    [switch]$Purge,
    [switch]$Desktop
)

$ErrorActionPreference = 'Stop'

$AppName     = 'UML Diagram Draw Tool'
$InstallDir  = Join-Path $env:LOCALAPPDATA 'Programs\UmlTool'
$StartMenu   = Join-Path ([Environment]::GetFolderPath('Programs')) "$AppName.lnk"
$DesktopLnk  = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "$AppName.lnk"
$UninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\UmlTool'
$ClassesRoot = 'HKCU:\Software\Classes'
$ProgId      = 'UmlTool.Project'
$ScriptPath  = $MyInvocation.MyCommand.Path
$SourceDir   = Split-Path -Parent $ScriptPath

function New-Shortcut([string]$Path, [string]$Target) {
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($Path)
    $link.TargetPath = $Target
    $link.WorkingDirectory = [Environment]::GetFolderPath('MyDocuments')
    $link.IconLocation = "$Target,0"
    $link.Description = $AppName
    $link.Save()
}

function Update-ShellAssociations {
    # Jelzi az Explorernek, hogy a fájltársítások és ikonok megváltoztak.
    Add-Type -Namespace UmlTool -Name Shell -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("shell32.dll")]
public static extern void SHChangeNotify(int wEventId, uint uFlags, System.IntPtr dwItem1, System.IntPtr dwItem2);
'@
    [UmlTool.Shell]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)  # SHCNE_ASSOCCHANGED
}

function Remove-Installation {
    Remove-Item -LiteralPath $StartMenu, $DesktopLnk -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $UninstallKey -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath "$ClassesRoot\.umlproj" -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath "$ClassesRoot\$ProgId" -Recurse -Force -ErrorAction SilentlyContinue
    Update-ShellAssociations

    if (Test-Path -LiteralPath $InstallDir) {
        # A futó szkript saját fájlját nem lehet törölni, ezért a mappát egy késleltetett parancs takarítja el.
        $self = $ScriptPath
        if ($self -and $self.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase)) {
            Get-ChildItem -LiteralPath $InstallDir -Force |
                Where-Object { $_.FullName -ne $self } |
                Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
            Start-Process -WindowStyle Hidden -FilePath 'cmd.exe' `
                -ArgumentList "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q `"$InstallDir`""
        } else {
            Remove-Item -LiteralPath $InstallDir -Recurse -Force
        }
    }

    if ($Purge) {
        $data = if ($env:UMLTOOL_DATA) { $env:UMLTOOL_DATA } else { Join-Path $env:APPDATA 'UmlTool' }
        Remove-Item -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host 'Felhasználói adatok törölve.'
    }
    Write-Host "$AppName eltávolítva."
}

function Install-Application {
    if (-not (Test-Path -LiteralPath (Join-Path $SourceDir 'UmlTool.exe')) -or
        -not (Test-Path -LiteralPath (Join-Path $SourceDir 'Assets'))) {
        throw "Az UmlTool.exe és az Assets mappa nem található a telepítő mellett ($SourceDir). Futtasd a kicsomagolt csomag mappájából."
    }
    if (Get-Process -Name 'UmlTool' -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) }) {
        throw "Az $AppName fut. Zárd be, majd futtasd újra a telepítőt."
    }

    # Frissítésnél a régi fájlok törlődnek, hogy ne maradjanak elavultak. A telepítő a saját mappájából másol.
    if ((Resolve-Path -LiteralPath $SourceDir).Path.TrimEnd('\') -ne $InstallDir.TrimEnd('\')) {
        if (Test-Path -LiteralPath $InstallDir) { Remove-Item -LiteralPath $InstallDir -Recurse -Force }
        New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
        Copy-Item -Path (Join-Path $SourceDir '*') -Destination $InstallDir -Recurse -Force
    }
    $exe = Join-Path $InstallDir 'UmlTool.exe'

    # Parancsikonok
    New-Shortcut -Path $StartMenu -Target $exe
    if ($Desktop) { New-Shortcut -Path $DesktopLnk -Target $exe }

    # .umlproj társítás (csak a felhasználónak, HKCU)
    New-Item -Path "$ClassesRoot\.umlproj" -Force | Out-Null
    Set-ItemProperty -Path "$ClassesRoot\.umlproj" -Name '(default)' -Value $ProgId
    New-Item -Path "$ClassesRoot\$ProgId" -Force | Out-Null
    Set-ItemProperty -Path "$ClassesRoot\$ProgId" -Name '(default)' -Value 'UML Diagram Draw Tool project'
    New-Item -Path "$ClassesRoot\$ProgId\DefaultIcon" -Force | Out-Null
    Set-ItemProperty -Path "$ClassesRoot\$ProgId\DefaultIcon" -Name '(default)' -Value "`"$exe`",0"
    New-Item -Path "$ClassesRoot\$ProgId\shell\open\command" -Force | Out-Null
    Set-ItemProperty -Path "$ClassesRoot\$ProgId\shell\open\command" -Name '(default)' -Value "`"$exe`" `"%1`""

    # Alkalmazások és funkciók bejegyzés
    $uninstaller = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\install.ps1`" -Uninstall"
    New-Item -Path $UninstallKey -Force | Out-Null
    $entries = @{
        DisplayName     = $AppName
        DisplayIcon     = $exe
        InstallLocation = $InstallDir
        Publisher       = 'UML Diagram Draw Tool'
        UninstallString = $uninstaller
        NoModify        = 1
        NoRepair        = 1
    }
    foreach ($name in $entries.Keys) {
        Set-ItemProperty -Path $UninstallKey -Name $name -Value $entries[$name]
    }

    Update-ShellAssociations
    Write-Host "$AppName telepítve: $InstallDir"
    Write-Host "Indítás: Start menü -> $AppName"
}

if ($Uninstall) { Remove-Installation } else { Install-Application }
