#requires -Version 5.1
<#
.SYNOPSIS
    配置当前 Windows 主机以支持多用户并发 RDP 登录。

.DESCRIPTION
    - Windows Server：要求安装 Remote Desktop Services (RDS) 角色并可选择安装；
      将 fSingleSessionPerUser 设为 0（允许同一账号多会话）。
    - Windows 客户端（10/11）：通过 RDP Wrapper 解除 termsrv.dll 单会话限制。
      RDP Wrapper 属于第三方开源项目（Apache-2.0），本仓库不分发其二进制文件；
      可使用 -RdpWrapZipPath 指定官方 release 压缩包，或加 -DownloadRdpWrap 自动下载。
    - 同时确保 RDP 已启用（fDenyTSConnections=0）。

.PARAMETER Mode
    Auto（默认，按系统自动判断）/ Server / Client

.PARAMETER RdpWrapZipPath
    官方 RDPWrap release zip 路径（例如 RDPWrap-v1.6.2.zip）。

.PARAMETER DownloadRdpWrap
    允许脚本从 GitHub Releases 下载官方 RDPWrap 压缩包。

.PARAMETER RdpWrapIniPath
    自定义 rdpwrap.ini 路径（新版 Windows 10/11 通常需要更新版本匹配的 INI）。

.PARAMETER InstallRdsRole
    Windows Server 上自动安装 RDS-RD-Server 角色（需要重启并按需配置 RDS 授权）。

.PARAMETER CheckOnly
    只检测并输出当前多会话能力，不做任何修改。

.EXAMPLE
    .\deploy\enable-multisession.ps1 -CheckOnly

.EXAMPLE
    # Windows 客户端，自动下载官方 RDPWrap 安装并应用自定义 INI
    .\deploy\enable-multisession.ps1 -DownloadRdpWrap -RdpWrapIniPath .\rdpwrap.ini

.EXAMPLE
    # Windows Server，安装 RDS 角色并允许多会话
    .\deploy\enable-multisession.ps1 -Mode Server -InstallRdsRole
#>
[CmdletBinding()]
param(
    [ValidateSet('Auto', 'Server', 'Client')]
    [string]$Mode = 'Auto',
    [string]$RdpWrapZipPath,
    [string]$RdpWrapZipUrl = 'https://github.com/stascorp/rdpwrap/releases/download/v1.6.2/RDPWrap-v1.6.2.zip',
    [string]$RdpWrapIniPath,
    [switch]$DownloadRdpWrap,
    [switch]$InstallRdsRole,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'

function Test-IsAdmin {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-MultiSessionStatus {
    $os = Get-CimInstance Win32_OperatingSystem -ErrorAction SilentlyContinue
    $productType = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\ProductOptions' -Name ProductType -ErrorAction SilentlyContinue).ProductType
    $isServer = $productType -and $productType -ne 'WinNT'

    $tsProps = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server' -ErrorAction SilentlyContinue
    $single = $null
    if ($null -ne $tsProps -and $null -ne $tsProps.fSingleSessionPerUser) {
        $single = ([int]$tsProps.fSingleSessionPerUser -ne 0)
    }

    $rdpWrapDir = Join-Path $env:ProgramFiles 'RDP Wrapper'
    $dll = Test-Path (Join-Path $rdpWrapDir 'rdpwrap.dll')
    $ini = Test-Path (Join-Path $rdpWrapDir 'rdpwrap.ini')
    $svc = Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\RDPWrapper'
    $installed = $dll -and $ini -and $svc

    return [pscustomobject]@{
        Caption = if ($os) { $os.Caption } else { '' }
        Build = if ($os) { "$($os.Version) (Build $($os.BuildNumber))" } else { '' }
        ProductType = $productType
        IsServer = [bool]$isServer
        SingleSessionPerUser = $single
        RdpWrapDll = $dll
        RdpWrapIni = $ini
        RdpWrapService = $svc
        RdpWrapInstalled = [bool]$installed
        MultiSessionReady = [bool]($isServer -or $installed)
    }
}

function Show-MultiSessionStatus($status) {
    Write-Host "=== Windows 多会话能力检测 ===" -ForegroundColor Cyan
    Write-Host "系统：$($status.Caption) $($status.Build)"
    Write-Host "类型：$(if ($status.IsServer) { 'Windows Server' } else { 'Windows 客户端' })"
    Write-Host "RDP Wrapper：dll=$($status.RdpWrapDll) ini=$($status.RdpWrapIni) service=$($status.RdpWrapService)"
    Write-Host "fSingleSessionPerUser：$(if ($null -eq $status.SingleSessionPerUser) { '未配置' } else { $status.SingleSessionPerUser })"
    Write-Host "多用户并发会话：$(if ($status.MultiSessionReady) { '就绪/理论支持' } else { '未就绪（单会话限制）' })" `
        -ForegroundColor $(if ($status.MultiSessionReady) { 'Green' } else { 'Yellow' })
}

$status = Get-MultiSessionStatus
Show-MultiSessionStatus $status

if ($CheckOnly) {
    if ($status.MultiSessionReady) { exit 0 } else { exit 1 }
}

if (-not (Test-IsAdmin)) {
    throw '需要以管理员身份运行本脚本（请使用“以管理员身份运行”的 PowerShell）。'
}

if ($Mode -eq 'Auto') {
    $targetMode = if ($status.IsServer) { 'Server' } else { 'Client' }
} else {
    $targetMode = $Mode
}

# 启用 RDP（fDenyTSConnections=0），并允许同一账号多会话
$tsPath = 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server'
Set-ItemProperty -Path $tsPath -Name 'fDenyTSConnections' -Type DWord -Value 0
New-ItemProperty -Path $tsPath -Name 'fSingleSessionPerUser' -PropertyType DWord -Value 0 -Force | Out-Null
Write-Host "已启用 RDP，并设置 fSingleSessionPerUser=0" -ForegroundColor Green

if ($targetMode -eq 'Server') {
    $feature = Get-WindowsFeature -Name RDS-RD-Server -ErrorAction SilentlyContinue
    if ($feature) {
        if ($feature.Installed) {
            Write-Host "RDS-RD-Server 角色已安装" -ForegroundColor Green
        }
        elseif ($InstallRdsRole) {
            Write-Host "正在安装 RDS-RD-Server 角色（可能需要重启）..." -ForegroundColor Yellow
            Install-WindowsFeature -Name RDS-RD-Server -IncludeManagementTools | Out-Null
            Write-Host "RDS-RD-Server 已安装；请重启服务器，并在服务器管理器中配置 RDS 授权/CAL。" -ForegroundColor Yellow
        }
        else {
            Write-Warning '未安装 RDS-RD-Server 角色。多用户并发会话需要该角色，请使用 -InstallRdsRole 或执行：Install-WindowsFeature RDS-RD-Server -IncludeManagementTools'
        }
    }
    else {
        Write-Warning '无法查询 RDS 角色（Get-WindowsFeature 不可用）；请确认已在服务器管理器安装 Remote Desktop Services。'
    }

    Write-Host "Windows Server 多用户并发会话还依赖：RDS 授权（CAL）、会话集合配置，以及防火墙放行 3389。" -ForegroundColor Yellow
}
else {
    $rdpWrapDir = Join-Path $env:ProgramFiles 'RDP Wrapper'
    $needInstall = -not $status.RdpWrapInstalled

    if ($needInstall) {
        $zip = $RdpWrapZipPath
        if (-not $zip) {
            if (-not $DownloadRdpWrap) {
                throw '未检测到 RDP Wrapper。请从 https://github.com/stascorp/rdpwrap/releases 下载后通过 -RdpWrapZipPath 传入，或加 -DownloadRdpWrap 允许自动下载官方压缩包。'
            }
            $zip = Join-Path $env:TEMP ("RDPWrap-" + [Guid]::NewGuid().ToString('N') + ".zip")
            Write-Host "下载 RDP Wrapper：$RdpWrapZipUrl" -ForegroundColor Yellow
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -Uri $RdpWrapZipUrl -OutFile $zip -UseBasicParsing
        }

        if (-not (Test-Path $zip)) { throw "找不到 RDPWrap 压缩包：$zip" }

        $extract = Join-Path $env:TEMP ("RDPWrap-" + [Guid]::NewGuid().ToString('N'))
        Expand-Archive -Path $zip -DestinationPath $extract -Force
        $inst = Get-ChildItem -Path $extract -Recurse -Filter 'RDPWInst.exe' | Select-Object -First 1
        if (-not $inst) { throw '压缩包内未找到 RDPWInst.exe' }

        Write-Host "运行 RDP Wrapper 安装程序（-i）..." -ForegroundColor Yellow
        $proc = Start-Process -FilePath $inst.FullName -ArgumentList '-i' `
            -WorkingDirectory $inst.DirectoryName -Wait -PassThru
        if ($proc.ExitCode -ne 0) {
            Write-Warning "RDPWInst.exe 返回退出码 $($proc.ExitCode)，请手动检查安装结果。"
        }
    }

    if ($RdpWrapIniPath) {
        if (-not (Test-Path $RdpWrapIniPath)) { throw "找不到自定义 INI 文件：$RdpWrapIniPath" }
        New-Item -ItemType Directory -Path $rdpWrapDir -Force | Out-Null
        Copy-Item -Path $RdpWrapIniPath -Destination (Join-Path $rdpWrapDir 'rdpwrap.ini') -Force
        Write-Host "已应用自定义 rdpwrap.ini：$RdpWrapIniPath" -ForegroundColor Green
        Restart-Service -Name 'RDPWrapper' -Force -ErrorAction SilentlyContinue
    }

    Write-Host "RDP Wrapper 由第三方提供（Apache-2.0），可能被杀毒软件拦截；Windows 更新 termsrv.dll 后通常需要同步更新 rdpwrap.ini。" -ForegroundColor Yellow
    Write-Host "商业生产环境建议使用 Windows Server + RDS 正版授权，而不是客户端 RDP Wrapper。" -ForegroundColor Yellow
}

$final = Get-MultiSessionStatus
Show-MultiSessionStatus $final
if ($final.MultiSessionReady) {
    Write-Host "完成。可用 qwinsta / 多账号 RDP 登录验证并发会话。" -ForegroundColor Green
    exit 0
}
Write-Warning '当前仍不满足多用户并发会话条件，请检查上面的提示（尤其 RDP Wrapper 是否支持当前 termsrv.dll 版本）。'
exit 1
