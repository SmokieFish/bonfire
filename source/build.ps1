# 编译：powershell -ExecutionPolicy Bypass -File build.ps1 [-Test]
param([switch]$Test, [string]$Out)
$ErrorActionPreference = 'Stop'; $here = $PSScriptRoot
$csc = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
$ref = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.1"
if (-not (Test-Path "$here\assets\bonfire.ico")) { & "$here\assets\make-icon.ps1" }
$refs = 'mscorlib','System','System.Core','Microsoft.CSharp','System.Drawing','System.Windows.Forms','System.Web.Extensions','WindowsBase','PresentationCore','PresentationFramework','System.Xaml','System.Xml' | ForEach-Object { "/r:$ref\$_.dll" }
$common = @('/nologo','/noconfig','/nostdlib+','/utf8output','/codepage:65001','/langversion:7.3','/optimize+','/platform:x64',"/win32manifest:$here\app.manifest","/win32icon:$here\assets\bonfire.ico","/resource:$here\src\Theme.xaml,Theme.xaml","/resource:$here\assets\bonfire.ico,bonfire.ico","/resource:$here\assets\cold.ico,cold.ico") + $refs
if ($Test) { if (-not $Out) { $Out = "$env:TEMP\bonfire-tests.exe" }; & $csc @common /target:exe /main:Bonfire.Tests "/out:$Out" "$here\src\*.cs" "$here\tests\*.cs" }
else { if (-not $Out) { $Out = Join-Path (Split-Path $here) ([string][char]0x7BDD + [char]0x706B + '.exe') }
  # 旧版正在运行时文件被锁住，但可以改名挪走；新版启动后会自动接班
  if (Test-Path $Out) { try { Remove-Item $Out -Force -ErrorAction Stop } catch { Move-Item $Out (Join-Path $env:TEMP ('bonfire-old-' + [DateTime]::Now.Ticks + '.exe')) -Force } }
  & $csc @common /target:winexe /main:Bonfire.App "/out:$Out" "$here\src\*.cs" }
if ($LASTEXITCODE) { exit 1 }; "OK  $Out"
