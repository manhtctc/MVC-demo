# Configure the administrator's Gmail sender for the local Development profile.
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'StudentManagement.csproj'
$sender = (Read-Host 'Gmail cua ban quan tri').Trim()
$mailbox = [System.Net.Mail.MailAddress]::new($sender)
if ($mailbox.Address -ne $sender) { throw 'Vui long nhap dia chi email cua hop thu gui.' }

$secret = Read-Host 'Mat khau ung dung Google (16 ky tu)' -AsSecureString
try {
    $password = [System.Net.NetworkCredential]::new('', $secret).Password.Replace(' ', '')
    if ($password.Length -ne 16) { throw 'Mat khau ung dung Google can co 16 ky tu.' }
    @{
        'StudentMail:Sender' = $mailbox.Address
        'StudentMail:AppPassword' = $password
    } | ConvertTo-Json -Compress | dotnet user-secrets set --project $project | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Khong luu duoc cau hinh gui thu.' }
    Write-Host 'Da luu hop thu gui cho TCM.EDU. Khoi dong lai du an de ap dung.'
}
finally {
    $secret.Dispose()
    Remove-Variable password -ErrorAction SilentlyContinue
}
