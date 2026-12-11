<#
Gera o par de chaves da assinatura do launcher (ECDSA P-256). Rode UMA vez, no seu PC.

  .\chave-assinatura.ps1 -Saida "D:\Segredos\launcher-do-rafa.key"

- O arquivo de -Saida é a chave PRIVADA: guarde fora da pasta do repositório, faça uma cópia num pendrive e nunca
  mande para o GitHub nem para ninguém. Quem tiver esse arquivo consegue publicar um launcher que todos aceitam.
- A chave PÚBLICA aparece na tela: cole em LauncherSignKey, no Config.cs.
- Para publicar assinando:  $env:LDR_SIGN_KEY_FILE = "D:\Segredos\launcher-do-rafa.key"  e depois o publicar.cmd.

Ordem segura: (1) publique uma versão já ASSINADA mas ainda sem a LauncherSignKey no Config; (2) na versão seguinte,
ponha a LauncherSignKey. A partir dela o launcher só se atualiza para versões assinadas: se perder a chave privada,
quem tem essa versão não se atualiza mais sozinho (teria que baixar o .exe na mão).
#>
param([Parameter(Mandatory = $true)][string]$Saida)
$ErrorActionPreference = "Stop"
if (Test-Path $Saida) { Write-Host "Já existe um arquivo em $Saida. Não vou passar por cima de uma chave." -ForegroundColor Red; exit 1 }
$raiz = (Resolve-Path $PSScriptRoot).Path
$pasta = Split-Path -Parent ([IO.Path]::GetFullPath($Saida))
if ($pasta.StartsWith($raiz, [StringComparison]::OrdinalIgnoreCase)) { Write-Host "Escolha um lugar FORA da pasta do repositório." -ForegroundColor Red; exit 1 }

$p = New-Object Security.Cryptography.CngKeyCreationParameters
$p.ExportPolicy = [Security.Cryptography.CngExportPolicies]::AllowPlaintextExport
$chave = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256, $null, $p)
$privada = $chave.Export([Security.Cryptography.CngKeyBlobFormat]::Pkcs8PrivateBlob)
$publica = $chave.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)   # 8 bytes de cabeçalho + X (32) + Y (32)
[IO.File]::WriteAllText($Saida, [Convert]::ToBase64String($privada))
Write-Host "Chave privada gravada em $Saida (guarde bem, fora do GitHub)." -ForegroundColor Green
Write-Host "Chave pública (cole em LauncherSignKey, no Config.cs):" -ForegroundColor Cyan
Write-Host ([Convert]::ToBase64String($publica[8..71]))
