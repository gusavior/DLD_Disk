# Guia de Empacotamento MSIX e Publicação na Microsoft Store

O **DLD Disk** já foi projetado desde o início para atender às políticas técnicas da **Microsoft Store**:
- Tanto `DLD.Widget.exe` quanto `DLD.Helper.exe` declaram **`asInvoker`** no manifesto (nunca forçam UAC ao abrir).
- A tarefa horária de leitura SMART usa um **`AppExecutionAlias`** estável (`dld-disk-helper.exe`), evitando que atualizações automáticas da Store quebrem o agendamento e dispensando capabilities restritas (`allowElevation` ou `packagedServices`).
- A flag de compilação **`-p:StoreBuild=true`** define `STORE_BUILD` e oculta links externos de pagamento/doação dentro da interface da versão publicada na Store.

---

## Passo 1 — Criar Conta Individual Gratuita no Partner Center

1. Acesse o [Microsoft Partner Center](https://partner.microsoft.com/dashboard/windows).
2. Cadastre-se como **Desenvolvedor Individual** (atualmente a taxa de inscrição individual foi eliminada pela Microsoft; é exigida apenas verificação de identidade).
3. Em **Aplicativos e jogos → Novo produto → Aplicativo MSIX ou PWA**, reserve o nome **`DLD Disk`**.

---

## Passo 2 — Atualizar Identidade no `Package.appxmanifest`

No Partner Center, abra **Gerenciamento de produtos → Identidade do produto** e copie:
- `Package/Identity/Name`
- `Package/Identity/Publisher`
- `Package/Properties/PublisherDisplayName`

Atualize esses três campos em `packaging/Package.appxmanifest` (mantendo `Version="1.0.0.0"` ou incrementando a cada envio).

---

## Passo 3 — Gerar o Pacote `.msix`

Instale o **Windows 10/11 SDK** (para ter o `MakeAppx.exe`) e execute:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File packaging\build-release.ps1 -Version 1.0.0
```

O script compila `DLD.Widget` com `-p:StoreBuild=true`, monta `dist\msix-layout\` com todos os ícones oficiais de `assets\msix\` e gera `dist\DLD-Disk-1.0.0-x64.msix`.

*(Opcional para testar localmente antes de enviar: você pode assinar com um certificado autoassinado via `signtool` e validar com o **Windows App Certification Kit (WACK)**. Ao subir no Partner Center, a própria Microsoft assina o pacote final com o certificado oficial da Store.)*

---

## Passo 4 — Configurar o Menor Preço Pago na Loja (BRL)

1. Na submissão do Partner Center, abra **Preços e disponibilidade**.
2. Em **Preço base**, selecione a **menor faixa paga disponível** (a Store trabalha com faixas padronizadas a partir de ~US$ 0,99; no Brasil isso corresponde à menor faixa ativa em BRL, exibida automaticamente na tabela de mercados).
3. Mantenha o código-fonte e o ZIP portátil gratuitos no GitHub para quem preferir baixar por lá ou apoiar via LivePix.

---

## Passo 5 — Notas para a Certificação

No campo **Observações para certificação** do Partner Center, inclua uma nota clara para o revisor:
> *"DLD Disk is an offline disk health monitor widget. The main app runs as a standard user (`asInvoker`) without elevation. Elevation is only requested explicitly via UAC when the user clicks to perform a raw NVMe/SATA SMART scan or applies/reverts an opt-in optimization via `DLD.Helper.exe`."*
