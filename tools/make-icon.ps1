# Rigenera assets\DesktopMonitor.ico dal disegno in src\IconPainter.cs.
# Uso (da PowerShell 7, dopo "dotnet build -c Release -r win-x64"):
#   pwsh -File tools\make-icon.ps1 [-Dial blu|verde|marrone]
param([string]$Dial = "blu")
$root = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $root "bin\Release\net9.0-windows\win-x64\Desktop Monitor.dll")
$pal = [DesktopMonitor.Theme]::All | Where-Object Key -eq $Dial | Select-Object -First 1
$ico = Join-Path $root "assets\DesktopMonitor.ico"
[DesktopMonitor.IconPainter]::WriteIco($ico, $pal, @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256))
"Icona scritta: $ico"

# anteprima di tutte le dimensioni su sfondo chiaro e scuro
$sizes = 16, 24, 32, 48, 64, 128, 256
$sheet = New-Object System.Drawing.Bitmap(760, 560)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.FillRectangle([System.Drawing.Brushes]::WhiteSmoke, 0, 0, 760, 280)
$g.FillRectangle((New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(32, 32, 32))), 0, 280, 760, 280)
foreach ($row in 0, 1) {
  $x = 10
  foreach ($s in $sizes) {
    $b = [DesktopMonitor.IconPainter]::Render($s, $pal)
    $g.DrawImage($b, $x, $row * 280 + 270 - $s)
    $x += $s + 12
  }
}
$sheet.Save((Join-Path $root "assets\icon-preview.png"))
