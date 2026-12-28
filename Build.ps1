param([switch]$Sign,[switch]$Test)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$checksum=(Get-FileHash -LiteralPath .\resources\payload.dat -Algorithm SHA256).Hash.ToLowerInvariant()
if(!(Select-String -LiteralPath .\src\Delta.cs -SimpleMatch -Pattern $checksum)){throw 'Rebuild the payload checksum before signing'}
$exe='哈兰武器库.exe'
New-Item -ItemType Directory -Force -Path .\build | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$compile=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/win32icon:resources\Flame.ico','/win32manifest:src\app.manifest','/resource:resources\payload.dat,Bundle','/resource:resources\readme.txt,Guide','/resource:resources\public.xml,PublicKey','/resource:resources\guide.html.gz,Media','src\Setup.cs','src\Delta.cs','src\Engine.cs','src\Desktop.cs','src\Updates.cs')
& $compiler /target:winexe "/out:build\$exe" @compile
if($LASTEXITCODE){throw 'Build failed'}
if($Sign){
    New-Item -ItemType Directory -Force -Path .\channel | Out-Null
    $app=Get-Item -LiteralPath ".\build\$exe"
    $version=$app.VersionInfo.FileVersion
    $hash=(Get-FileHash -LiteralPath $app.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $msg="HarranArsenal.Win64.v1|$version|$($app.Length)|$hash"
    $params=New-Object System.Security.Cryptography.CspParameters(24)
    $params.KeyContainerName='HarranArsenal.zdfhs2015.Release.v1'
    $params.Flags=[Security.Cryptography.CspProviderFlags]::UseExistingKey
    $rsa=New-Object System.Security.Cryptography.RSACryptoServiceProvider($params)
    try{
        if ($rsa.ToXmlString($false) -cne [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'resources\public.xml'))){throw 'Wrong publishing key'}
        $signature=[Convert]::ToBase64String($rsa.SignData([Text.Encoding]::ASCII.GetBytes($msg),'SHA256'))
    }finally{$rsa.Dispose()}
    $stamp=[Text.Encoding]::ASCII.GetBytes("$msg|$signature")
    Add-Type -AssemblyName System.IO.Compression
    $memory=New-Object IO.MemoryStream
    $archive=New-Object System.IO.Compression.ZipArchive($memory,[IO.Compression.ZipArchiveMode]::Create,$true,[Text.Encoding]::UTF8)
    $entry=$archive.CreateEntry($exe,[IO.Compression.CompressionLevel]::Optimal)
    $stream=$entry.Open()
    try{
        $data=[IO.File]::ReadAllBytes($app.FullName)
        $stream.Write($data,0,$data.Length)
    }finally{$stream.Dispose();$archive.Dispose()}
    $memory.Position=$memory.Length-2
    $memory.Write([BitConverter]::GetBytes([UInt16]$stamp.Length),0,2)
    $memory.Write($stamp,0,$stamp.Length)
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'channel\Harran-Arsenal.zip'),$memory.ToArray())
    $memory.Dispose()
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'channel\latest.txt'),$stamp)
    Write-Output "Signed $version $hash"
}
if($Test){
    & $compiler /target:exe /main:ReleaseTest /out:build\Check.exe @compile tests\ReleaseTest.cs
    if($LASTEXITCODE){throw 'Test build failed'}
    & .\build\Check.exe
    if($LASTEXITCODE){throw 'Tests failed'}
}

