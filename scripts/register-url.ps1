# 注册 csvmv:// 协议，并在桌面创建「触发 MVP 特效」快捷方式。
# 原理：csvmv://trigger -> wscript 写入 trigger.flag -> 插件轮询发现后立即弹特效。
# 只写 HKCU，不需要管理员权限。
param(
    [string]$ConfigFolder = "D:\ClassIsland_app_windows_x64_full_folder\data\Config\Plugins\CSMVP",
    [string]$ShortcutName = "触发 MVP 特效.lnk"
)

$ErrorActionPreference = "Stop"

# 1. 配置目录 + 写文件用的 VBS（wscript //B 静默执行，不弹窗）
New-Item -ItemType Directory -Path $ConfigFolder -Force | Out-Null
$flagPath = Join-Path $ConfigFolder "trigger.flag"
$vbsPath  = Join-Path $ConfigFolder "trigger.vbs"

# 注意：VBScript 不能链式 CreateTextFile(...).Write，必须先 Set 再调用。
$vbs = @"
Set fso = CreateObject("Scripting.FileSystemObject")
Set f = fso.CreateTextFile("$flagPath", True)
f.Write "1"
f.Close
"@
Set-Content -LiteralPath $vbsPath -Value $vbs -Encoding ASCII

# 2. 注册 csvmv:// 协议（HKCU\Software\Classes）
#    关键：URL Protocol 必须是 csvmv 键上的「命名值」，建成子键 Windows 不认。
$classes = "HKCU:\Software\Classes\csvmv"
New-Item -Path $classes -Force | Out-Null
Set-ItemProperty -Path $classes -Name "(default)" -Value "URL:CSMVP MVP Trigger"
New-ItemProperty -Path $classes -Name "URL Protocol" -Value "" -PropertyType String -Force | Out-Null
New-Item -Path "$classes\shell\open\command" -Force | Out-Null
Set-ItemProperty -Path "$classes\shell\open\command" -Name "(default)" -Value "wscript.exe //B `"$vbsPath`""

# 3. 桌面快捷方式 -> csvmv://trigger
$desktop = [Environment]::GetFolderPath("Desktop")
$lnkPath = Join-Path $desktop $ShortcutName
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut($lnkPath)
$lnk.TargetPath = "csvmv://trigger"
$lnk.Description = "立即触发 CSMVP 的 MVP 特效"
$lnk.Save()

Write-Host "已注册协议：csvmv://"
Write-Host "触发文件：$flagPath"
Write-Host "桌面快捷方式：$lnkPath"
