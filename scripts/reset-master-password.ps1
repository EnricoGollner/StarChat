# Redefine a senha do administrador principal (MasterAdmin) em caso de emergência.
# A senha é lida de forma oculta e enviada via stdin para o contêiner da API, sem aparecer no histórico ou em argumentos de processo.
$ErrorActionPreference = "Stop"

$firstSecure = Read-Host "Nova senha do administrador principal" -AsSecureString
$secondSecure = Read-Host "Confirme a nova senha" -AsSecureString

$bstr1 = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($firstSecure)
$bstr2 = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secondSecure)
try {
    $first = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr1)
    $second = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr2)
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr1)
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr2)
}

if ($first -ne $second) {
    Write-Error "As senhas não conferem."
    exit 1
}

if ([string]::IsNullOrWhiteSpace($first)) {
    Write-Error "A senha não pode estar vazia."
    exit 1
}

$first | docker compose exec -T starchat.api dotnet StarChat.API.dll --reset-master-password
exit $LASTEXITCODE
