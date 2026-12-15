<p align="center">
  <strong>Português (Brasil)</strong> • <a href="README.en.md">English</a> • <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src="assets/logo.png" alt="Logo do DLD Disk" width="128" height="128" />
</p>

<h1 align="center">DLD Disk — <em>Don't Let Die Disk</em></h1>

<p align="center">
  <strong>Widget ultraleve para Windows 10/11 que monitora uso, espaço livre e a saúde real (SMART/NVMe e <em>Available Spare</em>) dos seus discos antes que eles travem em modo <em>Read-Only</em>.</strong>
</p>

<p align="center">
  <img alt="Plataforma" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20(x64)-0F172A?style=flat-square&logo=windows" />
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0%20WPF-34D399?style=flat-square" />
  <img alt="Licença" src="https://img.shields.io/badge/Licen%C3%A7a-MIT-1E293B?style=flat-square" />
  <img alt="Offline" src="https://img.shields.io/badge/Privacidade-100%25%20Offline-059669?style=flat-square" />
</p>

---

## Por que o DLD Disk existe?

SSDs NVMe e SATA podem esgotar silenciosamente seus **blocos reserva (*Available Spare*)** e entrar de repente em modo **somente leitura (*Read-Only*)** — travando o sistema operacional e impedindo qualquer gravação sem aviso prévio.

Mesmo quando isso já está prestes a acontecer (ou já aconteceu), o próprio Windows (`MSFT_PhysicalDisk`) frequentemente continua dizendo que o disco está **`Healthy / OK`**, escondendo os contadores reais de desgaste e blocos reserva.

O **DLD Disk** (*Don't Let Die Disk*) resolve esse problema de forma leve, transparente e direta na sua área de trabalho.

---

## Visual do Widget

<p align="center">
  <img src="assets/screenshots/DLD_Disk_Widget.png" alt="Widget flutuante do DLD Disk" width="320" />
</p>

### Janela de Detalhes, Otimizador e Configurações

| Saúde dos Discos | Otimizador (Longevidade) |
| :---: | :---: |
| ![Saúde dos Discos](assets/screenshots/DLD_Disk_Aba1.png) | ![Otimizador](assets/screenshots/DLD_Disk_Aba2.png) |
| **Configurações** | **Sobre & Apoio** |
| ![Configurações](assets/screenshots/DLD_Disk_Aba3.png) | ![Sobre](assets/screenshots/DLD_Disk_Aba4.png) |

---

## Principais Recursos

- **Widget compacto, elegante e reposicionável:** inicia no canto superior direito por padrão, mas você pode arrastar livremente, escolher presets (*Superior/Inferior, Esquerdo/Direito*), selecionar monitor, travar posição, ajustar opacidade (40%–100%), escolher entre **13 temas visuais** (*Escuro*, *Claro*, *Seguir Windows*, *Carbono & Vermelho*, *Grafite & Âmbar*, *Rosa Gamer*, *Branco & Rosa*, *Preto & Verde*, *Vice City Neon* e mais), fixar na área de trabalho ou ativar o **modo clique-através** (*click-through*) para jogos e trabalho.
- **Baixíssimo consumo de RAM e CPU:** escrito em C#/.NET 8 com WPF + chamadas nativas Win32 (`DeviceIoControl` e `Pdh.dll`). Uso do disco atualiza a cada 1,5s sem privilégio de Administrador; espaço livre a cada 30s; e a **saúde SMART/NVMe atualiza apenas na inicialização, a cada 1 hora (opt-in) e sob demanda**.
- **Saúde Composta real (sem falsa tranquilidade):** em NVMe, lê diretamente a *Log Page `0x02`* combinando desgaste (`PercentageUsed`), margem de blocos reserva (`AvailableSpare` vs `AvailableSpareThreshold`), erros de mídia (`MediaErrors`) e flags críticas (`CriticalWarning`, incluindo *Read-Only*). Em SATA, lê setores realocados (`0x05`), pendentes (`0xC5`), incorrigíveis (`0xC6`) e vida útil de SSD. Se o SMART direto não puder ser lido, exibe **`N/D`** — nunca inventa `100%`.
- **Alertas nativos do Windows (*Toast*):** avisa sobre queda de blocos reserva, modo *Read-Only*, temperatura crítica e espaço livre baixo em SSDs (com cooldown de 6h para não incomodar).
- **Histórico leve de escrita (7+ dias):** acompanha seu ritmo médio em `GB/dia` e projeção em `TB/ano`, com campo opcional para informar o TBW nominal do fabricante.
- **Otimizador de Longevidade 100% opt-in com reversão em 1 clique:** nada é alterado sem sua aprovação. Antes de aplicar qualquer ajuste, o estado original do Windows é salvo em `%ProgramData%\DLD_Disk\optimizer_backup.json` para desfazer com segurança.
- **Multilíngue em tempo real (8 idiomas):** suporte nativo a **Português (Brasil)**, **English**, **Español**, **Français**, **Italiano**, **Deutsch**, **日本語** e **Русский** (detecção automática do Windows ou troca instantânea em Configurações).
- **Tendência de Erros de Mídia e Verificação NTFS (`/scan`):** acompanha se erros históricos NVMe estão estáveis ou crescendo ao longo dos dias, e oferece verificação rápida somente leitura (`chkdsk /scan`, sem reiniciar) direto na aba de Saúde.
- **100% offline e zero telemetria:** nenhum dado sai do seu computador.

---

## Otimizador de Longevidade (Opt-in e Reversível)

Todas as otimizações ficam na aba **Otimizador** e exibem explicação, ganho esperado e efeito colateral antes de você clicar em **Aplicar**:

| Otimização | Benefício para o SSD | Efeito colateral informado |
| :--- | :--- | :--- |
| **Garantir TRIM ativo e agendado** | Recicla blocos livres e reduz amplificação de escrita. | Arquivos apagados ficam irrecuperáveis mais rápido. |
| **Desativar Hibernação (`hiberfil.sys`)** | Libera vários GB no SSD do sistema e evita gravações pesadas da RAM. | Remove *Hibernar* e *Inicialização Rápida*. |
| **Desativar Último Acesso NTFS** | Evita gravações de metadados a cada leitura de arquivo. | Programas legados deixam de ver data de último acesso atualizada. |
| **Desativar Indexação em SSD secundário** | Exclui o volume escolhido do Windows Search instantaneamente via `ISearchCrawlScopeManager` (sem reescrever arquivos e protegendo `C:`). | Busca instantânea desativada apenas naquele volume secundário. |
| **Desativar SysMain (Superfetch)** *(se `C:` for SSD)* | Reduz pré-carregamento e escritas de cache em segundo plano. | Alguns apps perdem pré-carregamento adaptativo. |

Para detalhes técnicos e reversão manual, veja [docs/OTIMIZADOR.md](docs/OTIMIZADOR.md).

---

## Como Instalar

### Opção 1 — Gratuito pelo GitHub (Portátil)
1. Baixe o arquivo `DLD-Disk-*-win-x64-portable.zip` na página de **Releases** (não exige instalar .NET manualmente).
2. Extraia em uma pasta fixa (em PCs multiusuário, prefira uma pasta protegida como `C:\Program Files\DLD_Disk` caso ative a tarefa agendada horária) e abra `DLD.Widget.exe`.
3. Na primeira execução, clique em **Ativar** no banner do widget (ou em **Configurações → Ativar Monitoramento a cada 1h**) para autorizar a leitura SMART/NVMe.
4. Para remover tudo de forma limpa depois, execute o script `desinstalar.ps1` incluído na pasta.

### Opção 2 — Microsoft Store
Você também pode baixar e instalar o **DLD Disk** gratuitamente direto pela **Microsoft Store** no Windows 10/11 (com instalação em 1 clique e atualizações automáticas) — basta pesquisar por **`DLD Disk`** na loja.

---

## Como Compilar do Zero

Pré-requisitos: Windows 10/11 (x64) e [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
# Clonar o repositório
git clone https://github.com/gusavior/DLD_Disk.git
cd DLD_Disk

# Rodar todos os testes unitários
dotnet test DLD_Disk.sln

# Compilar em modo Release
dotnet build DLD_Disk.sln -c Release

# Gerar o pacote ZIP portátil self-contained
powershell -NoProfile -ExecutionPolicy Bypass -File packaging\build-release.ps1
```

---

## Documentação Detalhada

- [docs/SAUDE_SMART.md](docs/SAUDE_SMART.md) — Como funciona a leitura NVMe/SATA e a fórmula de Saúde Composta
- [docs/OTIMIZADOR.md](docs/OTIMIZADOR.md) — Detalhes técnicos do otimizador, backup e reversão
- [CONTRIBUTING.md](CONTRIBUTING.md) — Como contribuir com o projeto

---

## Apoie o Projeto (LivePix & Ko-fi)

O **DLD Disk** é gratuito, sem anúncios e código aberto sob licença MIT, mantido de forma independente. Se este projeto te ajudou a cuidar melhor dos seus SSDs ou evitou a perda de dados importantes, você pode apoiar o desenvolvimento clicando nos cards abaixo:

<p align="center">
  <a href="https://livepix.gg/gusame" target="_blank">
    <img src="assets/cards/apoio-unico.png" alt="Apoio Único — LivePix" width="270" />
  </a>
  &nbsp;
  <a href="https://livepix.gg/gusame/assinatura" target="_blank">
    <img src="assets/cards/apoio-mensal.png" alt="Apoio Mensal — LivePix" width="270" />
  </a>
  &nbsp;
  <a href="https://ko-fi.com/gusame" target="_blank">
    <img src="assets/cards/apoio-kofi.png" alt="Support on Ko-fi (Internacional)" width="270" />
  </a>
</p>

- **Apoio Único (Pix / Brasil):** https://livepix.gg/gusame
- **Apoio Mensal (Pix / Brasil):** https://livepix.gg/gusame/assinatura
- **Apoio Internacional (Ko-fi):** https://ko-fi.com/gusame

Muito obrigado por apoiar projetos brasileiros de código aberto!

---

## Licença

Distribuído sob a licença **MIT**. Consulte [LICENSE](LICENSE) para mais informações.
