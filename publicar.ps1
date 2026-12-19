# Publica a versao nova do ZIM Play como release do GitHub, sozinho,
# durante a compilacao automatica. E isso que o atualizador baixa:
# quem tem versao antiga ve o aviso, aperta Atualizar e recebe este arquivo.
# Ninguem precisa colar nada na mao no arquivo de compilacao.
$ErrorActionPreference = 'Continue'

$versao = (Get-Content versao.json -Raw | ConvertFrom-Json).versao
$tag = "v$versao"
Write-Host "=== Publicando ZIM Play $versao (release $tag) ==="

if (-not (Test-Path ZIMPlay.exe)) {
    Write-Host "AVISO: ZIMPlay.exe nao existe, nada para publicar."
    exit 0
}

# A compilacao automatica ja entra no GitHub para baixar o codigo.
# Reaproveitamos essa mesma entrada, so aqui dentro, para publicar a
# release neste mesmo repositorio. A chave nunca e mostrada na tela.
if (-not $env:GH_TOKEN) {
    $cabecalho = (git config --get-regexp 'extraheader' 2>$null) -join ' '
    if ($cabecalho -match 'AUTHORIZATION: basic (.+)') {
        $decodificado = [Text.Encoding]::UTF8.GetString(
            [Convert]::FromBase64String($Matches[1].Trim()))
        if ($decodificado -match ':(.+)$') { $env:GH_TOKEN = $Matches[1] }
    }
}

if (-not $env:GH_TOKEN) {
    Write-Host "::warning::Publicacao: sem entrada do GitHub aqui, release nao publicada."
    exit 0
}

# As duas versoes para baixar: portatil (zip, sem instalar) e
# instalavel (instalador com atalhos e desinstalador), alem do
# programa sozinho, que e o que o atualizador troca.
$arquivos = @('ZIMPlay.exe', 'ZIMPlay-Portatil.zip', 'ZIMPlay-Instalador.exe') |
    Where-Object { Test-Path $_ }
gh release view $tag --repo joprozim/ZIM-Play *> $null
if ($LASTEXITCODE -eq 0) {
    $saidaGh = gh release upload $tag $arquivos --repo joprozim/ZIM-Play --clobber 2>&1
} else {
    $saidaGh = gh release create $tag $arquivos --repo joprozim/ZIM-Play `
        --title "ZIM Play $versao" --notes "Baixe a versao portatil (ZIMPlay-Portatil.zip, sem instalar) ou a instalavel (ZIMPlay-Instalador.exe, com atalhos e desinstalador). Veja o NOVIDADES.md no repositorio." 2>&1
}
if ($LASTEXITCODE -ne 0) {
    Write-Host "::warning::Publicacao: motivo do gh: $($saidaGh -join ' ')"
}

if ($LASTEXITCODE -eq 0) {
    Write-Host "::warning::Publicacao: release $tag publicada."
    exit 0
}
Write-Host "::warning::Publicacao: gh nao publicou (codigo $LASTEXITCODE), tentando API."
try {
    $cab = @{ Authorization = "Bearer $env:GH_TOKEN"; Accept = 'application/vnd.github+json' }
    $corpo = @{ tag_name = $tag; name = "ZIM Play $versao"
                body = 'Veja o NOVIDADES.md no repositorio.' } | ConvertTo-Json
    $rel = Invoke-RestMethod -Method Post -Headers $cab -Body $corpo `
        -ContentType 'application/json; charset=utf-8' `
        -Uri 'https://api.github.com/repos/joprozim/ZIM-Play/releases'
    foreach ($arquivo in $arquivos) {
        $envio = $rel.upload_url -replace '\{.*\}', "?name=$arquivo"
        Invoke-RestMethod -Method Post -Headers $cab -InFile $arquivo `
            -ContentType 'application/octet-stream' -Uri $envio | Out-Null
    }
    Write-Host "Release $tag publicada pela API com programa, portatil e instalador."
} catch {
    Write-Host "::warning::Publicacao: API tambem nao publicou: $($_.Exception.Message)"
}
exit 0
