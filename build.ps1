param([switch]$Diagnostic,[string]$IconPath)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$lib=Join-Path $PSScriptRoot 'lib'
$dll=Join-Path $lib 'YamlDotNet.dll'
if(!(Test-Path -LiteralPath $dll)){
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $package=Join-Path $lib 'YamlDotNet.16.3.0.nupkg'
    if(!(Test-Path -LiteralPath $package)){
        Invoke-WebRequest -Uri 'https://api.nuget.org/v3-flatcontainer/yamldotnet/16.3.0/yamldotnet.16.3.0.nupkg' -UseBasicParsing -OutFile $package
    }
    if((Get-FileHash -LiteralPath $package).Hash -ne 'E068BCC1243C46C8BFDFE2F27A026BFFF03CDE7C67D9F37C2CDD70BD24A9DFD4'){throw 'Unexpected YamlDotNet package digest'}
    $z=[IO.Compression.ZipFile]::OpenRead($package)
    try{[IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry('lib/net47/YamlDotNet.dll'),$dll,$false)}finally{$z.Dispose()}
}
if(!(Test-Path -LiteralPath '.\tray.ico')){
    if(!$IconPath){
        $package=Get-AppxPackage -Name OpenAI.Codex | Sort-Object Version -Descending | Select-Object -First 1
        if($package){$IconPath=Join-Path $package.InstallLocation 'app\resources\skydive\SkydiveAppIcon.ico'}
    }
    if(!$IconPath -or !(Test-Path -LiteralPath $IconPath -PathType Leaf)){throw 'Specify a local .ico file with -IconPath.'}
    Copy-Item -LiteralPath $IconPath -Destination '.\tray.ico'
}
$fx=Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$compiler=Get-ChildItem -Path "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
$refs='mscorlib','System','System.Core','System.Drawing','System.Management','System.Net.Http','System.Windows.Forms','System.Xaml','System.Web.Extensions','System.Xml','System.Xml.Linq','System.Data','WindowsBase','PresentationCore','PresentationFramework','System.Configuration','System.Security'
$opts=@('/noconfig','/nologo','/nostdlib+','/platform:x64','/langversion:latest','/optimize+','/utf8output','/codepage:65001','/deterministic+','/debug-')
foreach($ref in $refs){$opts+="/r:$fx\$ref.dll"}
if((Get-FileHash '.\lib\YamlDotNet.dll').Hash -ne '9172F0758ED76963E0EDE3B5CA9A1FB5B82F64C7E7A92CB3A6DE39EFA933A668'){throw 'Unexpected YAML library'}
$opts+='/r:lib\YamlDotNet.dll','/resource:lib\YamlDotNet.dll,YamlDotNet.dll','/resource:lib\YamlDotNet-LICENSE.txt,LICENSE.txt','/resource:voice.txt,voice.txt'
$opts+='/resource:LICENSE,MITNC.txt'
if((Get-FileHash '.\voice.txt').Hash -ne '0F71C6DFFBC9DF8BBF869294C69782AA259AE24449263BE4ED42C25C82A379D3'){throw 'Voice snapshot changed'}
if (Test-Path '.\Panel.xaml'){$opts+='/resource:Panel.xaml,Panel.xaml'}
$opts+='/resource:QuickMenu.xaml,QuickMenu.xaml'
if (Test-Path '.\tray.ico'){$opts+='/win32icon:tray.ico','/resource:tray.ico,tray.ico'}
if (Test-Path '.\app.manifest'){$opts+='/win32manifest:app.manifest'}
if ($Diagnostic) {$opts+='/target:exe','/define:TEST','/out:Diag.exe'} else {$opts+='/target:winexe','/out:SkydiveTray.exe'}
$opts+=@(Get-ChildItem -Filter '*.cs' -File | Select-Object -ExpandProperty Name)
& dotnet $compiler @opts
if($LASTEXITCODE){throw 'Compile failed'}
