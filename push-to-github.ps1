# LuoEngine 推送到 GitHub 脚本
# 仓库：https://github.com/Fakeridah/LuoEngine.git
# 用法：先在 GitHub 网页创建一个名为 LuoEngine 的空仓库（不要勾选 README/.gitignore），
#       然后确认 GitHub Desktop 或命令行已登录，再运行本脚本。

$ErrorActionPreference = "Stop"
Set-Location "D:\Unity\LuoEngine"

Write-Host "当前远程：" -ForegroundColor Cyan
git remote -v

Write-Host "`n检查本地状态（应为空，表示全部已提交）：" -ForegroundColor Cyan
git status --short

Write-Host "`n待推送提交：" -ForegroundColor Cyan
git log --oneline -5

Write-Host "`n创建仓库并推送..." -ForegroundColor Yellow
# 如果 GitHub CLI 可用，用它创建仓库（需先 gh auth login）
if (Get-Command gh -ErrorAction SilentlyContinue) {
    gh repo create Fakeridah/LuoEngine --private --source=. --remote=origin --push
} else {
    Write-Host "未安装 gh CLI，请用以下任一方式：" -ForegroundColor Red
    Write-Host "  1) 在 GitHub 网页先创建空仓库 LuoEngine，然后运行： git push -u origin master"
    Write-Host "  2) 或在 GitHub Desktop 里 File > Add Local Repository 添加本目录，再 Publish"
}

Read-Host "按回车退出"
