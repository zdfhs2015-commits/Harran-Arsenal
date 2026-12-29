$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$remote='https://github.com/zdfhs2015-commits/Harran-Arsenal.git'
$repoURI=[Uri]'https://github.com/'
$proxy=[Net.WebRequest]::GetSystemWebProxy().GetProxy($repoURI)
if(!$env:HTTPS_PROXY -and $proxy -and $proxy.IsLoopback -and $proxy -ne $repoURI){$env:HTTPS_PROXY=$proxy.AbsoluteUri}
function Invoke-ProjectGit {
    & git @args
    if($LASTEXITCODE){throw 'Git 操作未完成。请检查上方提示。'}
}
if((Invoke-ProjectGit remote get-url --push origin) -cne $remote -or (Invoke-ProjectGit branch --show-current) -cne 'main'){throw '请在官方发布仓库的 main 分支操作。'}
if((Invoke-ProjectGit diff --cached --name-only)){throw '已有其他暂存内容，请先检查。'}
Invoke-ProjectGit fetch origin main --tags
if((Invoke-ProjectGit rev-parse origin/main) -cne (Invoke-ProjectGit rev-parse HEAD)){throw '本地与远端进度不同，请先核对再发布。'}
$last=[version](((Invoke-ProjectGit show HEAD:channel/latest.txt) -split '\|')[1])
$next=('{0}.{1}.{2}' -f $last.Major,$last.Minor,($last.Build+1))
Write-Host "上个公开版本 $($last.ToString(3))"
$answer=Read-Host "输入新版本号，按回车使用 $next"
if($answer){$next=$answer.Trim()}
if($next -notmatch '^\d{1,4}\.\d{1,4}\.\d{1,4}$' -or [version]"$next.0" -le $last -or ([version]$next).ToString(3) -cne $next){throw '版本号必须高于已发布版本，如 1.6.1。'}
Write-Host "即将签名并公开发到 $remote"
Invoke-ProjectGit status --short
if((Read-Host "已检查更新说明和项目改动？输入 $next 确认发布") -cne $next){return}
$utf8=New-Object Text.UTF8Encoding($false)
foreach($name in 'src\Setup.cs','src\app.manifest','resources\readme.txt'){
    $p=Join-Path $PSScriptRoot $name
    $txt=[IO.File]::ReadAllText($p)
    if($name -eq 'src\Setup.cs'){$txt=$txt -replace '(Assembly(?:File)?Version\(")[\d.]+',('$'+'{1}'+$next+'.0')}
    elseif($name -eq 'src\app.manifest'){$txt=$txt -replace '<assemblyIdentity version="[\d.]+" processorArchitecture="amd64"',('<assemblyIdentity version="'+$next+'.0" processorArchitecture="amd64"')}
    else{$txt=$txt -replace '^哈兰武器库 [\d.]+',('哈兰武器库 '+$next)}
    [IO.File]::WriteAllText($p,$txt,$utf8)
}
$guide=Join-Path $PSScriptRoot 'resources\guide.html.gz'
$inputFile=[IO.File]::OpenRead($guide)
$unpack=New-Object IO.Compression.GzipStream($inputFile,[IO.Compression.CompressionMode]::Decompress)
$reader=New-Object IO.StreamReader($unpack,[Text.Encoding]::UTF8)
try{$body=$reader.ReadToEnd().Replace($last.ToString(3),$next)}finally{$reader.Dispose()}
$buffer=New-Object IO.MemoryStream
$packer=New-Object IO.Compression.GzipStream($buffer,[IO.Compression.CompressionLevel]::Optimal,$true)
try{$bytes=$utf8.GetBytes($body);$packer.Write($bytes,0,$bytes.Length)}finally{$packer.Dispose()}
[IO.File]::WriteAllBytes($guide,$buffer.ToArray())
$buffer.Dispose()
& .\Build.ps1 -Sign -Test
Copy-Item -LiteralPath .\build\ui.png -Destination .\desktop.png -Force
if((Get-Item -LiteralPath '.\build\哈兰武器库.exe').VersionInfo.FileVersion -ne "$next.0"){throw '生成的程序版本号不符。'}
Invoke-ProjectGit add -u -- .gitignore .gitattributes .github src resources channel tests Build.ps1 Publish.ps1 README.md Release.md 发布新版.cmd desktop.png
Invoke-ProjectGit diff --cached --stat
Invoke-ProjectGit commit -m "Release v$next"
Invoke-ProjectGit tag "v$next"
Invoke-ProjectGit push --atomic origin main "refs/tags/v$next"
Write-Host "已推送 v$next。GitHub 将自动生成下载页。"
Write-Host 'https://github.com/zdfhs2015-commits/Harran-Arsenal/actions'

