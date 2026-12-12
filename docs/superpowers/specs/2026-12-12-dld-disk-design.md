# Especificação de Design — DLD Disk (*Don't Let Die Disk*)

**Data:** 2026-12-12  
**Autor:** Gustavo (`gusavior`) com apoio de design  
**Repositório planejado:** `https://github.com/gusavior/DLD_Disk` (público, em português do Brasil)

---

## 1. Intenção e Motivação

O **DLD Disk** (*Don't Let Die Disk*) nasce de um problema real e frustrante no Windows 10/11: SSDs NVMe e SATA podem esgotar seus blocos reserva (*Available Spare*) e entrar abruptamente em modo **somente leitura (*Read-Only*)** sem que o Windows avise o usuário com antecedência. Na prática, mesmo quando um NVMe (como um ADATA XPG SX6000 Lite) já entrou em estado crítico ou *read-only*, o armazenamento padrão do Windows (`MSFT_PhysicalDisk`) frequentemente continua reportando `Healthy / OK` — e os contadores reais de desgaste e blocos reserva ficam ocultos para usuários comuns.

O objetivo do DLD Disk é oferecer um **widget de área de trabalho extremamente leve, elegante e legível** que monitore continuamente o uso e o espaço livre dos discos, verifique periodicamente a **saúde real composta** (lendo diretamente os logs SMART/NVMe, incluindo *Available Spare* e flags críticas), avise o usuário antes que um disco morra ou trave em *read-only*, e disponibilize um **otimizador opt-in com reversão em 1 clique** para prolongar a vida útil dos SSDs.

---

## 2. Objetivos, Não-Objetivos e Anti-Objetivos

### Objetivos
- Exibir um widget compacto e limpo na área de trabalho do Windows 10/11 (canto superior direito por padrão, livremente reposicionável) mostrando, para cada disco físico:
  - **Nome do dispositivo**
  - **Uso pelo sistema em %** (equivalente ao Gerenciador de Tarefas)
  - **Espaço livre em %** (agregado dos volumes montados daquele disco)
  - **Saúde composta em %** (baseada em múltiplos atributos SMART/NVMe, não apenas no status genérico do Windows)
  - **Avisos claros de problemas** (blocos reserva baixos, risco/estado *read-only*, desgaste alto, erros de mídia, temperatura elevada, espaço livre crítico)
- Manter **baixo consumo de RAM (~25–45 MB)** e **CPU próxima de 0%** em repouso.
- Atualizar a saúde SMART/NVMe apenas na inicialização, a cada **1 hora** e sob demanda (evitando acordar ou consultar discos desnecessariamente).
- Oferecer um **otimizador de longevidade 100% opt-in**, com explicação clara de benefícios e efeitos colaterais e **reversão fiel** para o estado original salvo antes de qualquer alteração.
- Publicar o projeto como **código aberto público no GitHub**, totalmente documentado em **português do Brasil**, com links de apoio via LivePix (`https://livepix.gg/gusame` e `https://livepix.gg/gusame/assinatura`).
- Preparar o projeto para empacotamento **MSIX** e futura publicação na **Microsoft Store** pelo menor valor pago disponível na loja (mantendo código e releases gratuitos no GitHub).

### Não-Objetivos (fora da v1)
- Benchmark de velocidade de leitura/gravação (CrystalDiskMark-like) — além de fugir do foco, benchmarks gastam ciclos de escrita do SSD.
- Recuperação de dados, clonagem de disco, particionamento ou desfragmentação manual.
- Suporte a Linux ou macOS (o projeto é focado em APIs nativas do Windows 10/11).
- Telemetria, coleta de dados em nuvem ou conta de usuário online (o app é **100% offline e local**).
- Leitura SMART de arrays RAID proprietários (ex.: Intel VMD/RST) e gabinetes/adaptadores USB externos (passthrough proprietário SAT/USB-NVMe fica no roadmap para uma v2; na v1 o app foca em discos internos NVMe e SATA, exibindo `N/D` transparente para discos USB externos sem inventar `100%`). *(Decisão técnica proposta para manter a v1 estável e sem sondagens proprietárias frágeis.)*

### Anti-Objetivos (o que seria um fracasso mesmo funcionando)
- Consumir RAM excessiva (> 80 MB) ou gerar picos perceptíveis de CPU em segundo plano.
- Falsos positivos de tranquilidade: mostrar `100% Saudável` em um SSD cujo `AvailableSpare` já caiu ou que possui `CriticalWarning` ativo.
- Alterar qualquer configuração do Windows sem consentimento explícito do usuário ou sem backup do valor original para reversão.
- Exigir UAC na abertura do app empacotado em MSIX (causando rejeição na certificação da Microsoft Store) ou exibir janelas invasivas / pedidos insistentes de doação.

---

## 3. Restrições

- **Plataforma:** Windows 10 (versão 1903+ / build 18362+) e Windows 11, arquitetura `x64`.
- **Permissões no Windows:** a leitura de logs NVMe (`IOCTL_STORAGE_QUERY_PROPERTY` com `StorageDeviceProtocolSpecificProperty`) e SATA SMART (`SMART_RCV_DRIVE_DATA` / `IOCTL_ATA_PASS_THROUGH`) exige acesso a `\\.\PhysicalDriveN`, que no Windows moderno requer privilégios de Administrador.
- **Conformidade Microsoft Store:**
  - Tanto `DLD.Widget.exe` quanto `DLD.Helper.exe` devem declarar `asInvoker` no manifesto do executável (nunca `requireAdministrator` embutido, evitando falhas no WACK e a necessidade da capability restrita `allowElevation` na Microsoft Store).
  - Quando precisar de privilégios de Administrador (leitura SMART sob demanda, ativação da tarefa horária ou aplicação/reversão de otimizações), `DLD.Widget` invoca `DLD.Helper.exe` explicitamente com `ShellExecute` (`Verb = "runas"`).
  - Na build **MSIX (Microsoft Store)**, o `DLD.Helper.exe` expõe um `AppExecutionAlias` estável (`dld-disk-helper.exe`), e a tarefa agendada opt-in (`DLD_Disk_HealthMonitor`) aponta para esse alias — garantindo que a tarefa continue funcionando após atualizações automáticas da Store sem exigir a capability restrita `packagedServices`. A interface também oferece um botão explícito "Remover monitoramento agendado" (já que MSIX não possui hook de desinstalação) e documenta que a tarefa horária requer conta de usuário com perfil Administrador (contas padrão continuam podendo usar a leitura sob demanda). *(Decisão técnica proposta para viabilizar aprovação na Store sem bloqueio de capabilities restritas.)*
  - A build destinada à Store (`STORE_BUILD`) não inclui links externos de pagamento/doação dentro da interface do aplicativo para respeitar as políticas de monetização da Microsoft Store; na build do GitHub e na documentação pública, os links LivePix ficam normalmente disponíveis. *(Decisão técnica proposta para evitar rejeição na Store.)*
- **Distribuição no GitHub Releases:** pacote portátil `.zip` *self-contained* (.NET 8 embutido em pasta compartilhada entre `DLD.Widget` e `DLD.Helper`, zero pré-requisitos para o usuário e sem exigir certificado pago de assinatura de código), além de script auxiliar de desinstalação limpa (remove tarefa agendada e pasta de dados opcional). *(Decisão técnica proposta.)*
- **Idioma:** interface e documentação integralmente em **português do Brasil (pt-BR)**.
- **Licença:** **MIT** *(decisão proposta pelo design: simples, amplamente adotada em open-source e compatível com a distribuição comercial própria na Microsoft Store)*.

---

## 4. Abordagens Consideradas

Antes de definir a arquitetura, avaliamos alternativas reais para Windows 10/11 (descartando Electron, Tauri/WebView2 e Python por consumirem 60–200 MB de RAM só de runtime/navegador embutido):

| Abordagem | Consumo estimado | Trocas principais |
| :--- | :--- | :--- |
| **1. C# (.NET 8) com WPF + Win32 P/Invoke + MSIX *(Escolhida)*** | ~25–45 MB RAM, ~0% CPU | Melhor equilíbrio entre leveza, visual moderno no Win 10/11, produtividade para telas ricas (otimizador/histórico), fácil manutenção open-source no GitHub e suporte maduro a MSIX / Microsoft Store. |
| **2. Rust nativo + Win32 / Direct2D** | ~5–12 MB RAM, ~0% CPU | Imbatível em RAM e tamanho do binário, mas UI rica (janelas de configurações, histórico e otimizador) exige muito mais esforço de implementação/manutenção e empacotamento MSIX mais manual. |
| **3. C# (.NET 8) com WinUI 3 (Windows App SDK)** | ~60–90 MB RAM | Visual 100% nativo do Windows 11, porém maior consumo de RAM, pacote MSIX maior e mais atrito para janelas flutuantes compactas sem borda/clique-através no Windows 10. |

**Escolha aprovada:** **Opção 1 — C# (.NET 8) com WPF + APIs nativas Win32 + Helper elevado sob demanda + MSIX**.

---

## 5. Arquitetura da Solução

### 5.1 Separação em 3 Projetos (.NET 8)

1. **`DLD.Core` (Class Library — `net8.0-windows`)**
   - Modelos de domínio (`DiskSnapshot`, `SmartHealthData`, `DiskAlert`, `HealthHistoryEntry`, `OptimizationState`, `UserSettings`).
   - Motor puro e testável de **Cálculo de Saúde Composta** e geração de alertas (sem dependência de hardware real, 100% coberto por testes unitários com buffers NVMe/SATA simulados).
   - Leitor nativo Win32 (`P/Invoke`):
     - **NVMe:** `IOCTL_STORAGE_QUERY_PROPERTY` (`PropertyId = StorageDeviceProtocolSpecificProperty`, `ProtocolType = ProtocolTypeNvme`, `DataType = NVMeDataTypeLogPage`, `ProtocolDataRequestValue = 0x02` — SMART/Health Information Log, 512 bytes) + identificação do barramento e flag `ReadOnly` via `IOCTL_DISK_IS_WRITABLE` e `IOCTL_STORAGE_QUERY_PROPERTY` (`StorageDeviceProperty`).
     - **SATA / ATA:** `SMART_RCV_DRIVE_DATA` (`0x0007C088`) com fallback para `IOCTL_ATA_PASS_THROUGH` e leitura dos atributos SMART (IDs `0x05`, `0xBE`, `0xC2`, `0xC5`, `0xC6`, `0xAD`, `0xB1`, `0xCA`, `0xE7`, `0xE9`, `0xF1`).
     - **Fallback Windows (somente diagnóstico suplementar):** `MSFT_PhysicalDisk` / `MSFT_StorageReliabilityCounter` (via WMI/CIM) quando o dispositivo não responde aos IOCTLs diretos (ex.: controlador em modo RAID ou disco USB). Como o WMI não expõe `AvailableSpare` nem `CriticalWarning`, o fallback **não** gera uma porcentagem principal de saúde — o widget mantém `Saúde: N/D` (ou `0%` se `IOCTL_DISK_IS_WRITABLE` confirmar *Read-Only*) e exibe os dados parciais do Windows (temperatura, desgaste WMI se houver, status operacional) na aba de Detalhes com o aviso *"Leitura parcial via Windows — blocos reserva não verificados"*. *(Decisão técnica proposta para nunca gerar falsa tranquilidade.)*
     - **Métricas ao vivo (sem Admin):** `Pdh.dll` (`\PhysicalDisk(*)\%% Disk Time` mapeado por índice de disco físico) e `GetDiskFreeSpaceExW` + mapeamento Volume → `PhysicalDriveN` via `IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS` / WMI `Win32_DiskDriveToDiskPartition` + `Win32_LogicalDiskToPartition`.
   - Persistência local em JSON (`System.Text.Json`) e log de histórico em JSONL.

2. **`DLD.Helper` (Windows App sem console/janela — `net8.0-windows`, `asInvoker`, elevado via `runas` ou Tarefa Agendada)**
   - Executável mínimo acionado sob demanda (via `Verb = "runas"`) ou pela tarefa agendada opt-in (`RunLevel Highest`). Se executado sem elevação para um comando privilegiado, retorna código de erro específico para o widget tratar com clareza.
   - Comandos CLI:
     - `--scan-health`: coleta SMART/NVMe de todos os discos físicos, calcula saúde/alertas e grava atomicamente em `%ProgramData%\DLD_Disk\health_snapshot.json` (com ACL de leitura para `Users`), além de registrar no histórico diário `%ProgramData%\DLD_Disk\history.jsonl` (retenção de 365 dias, máximo 1 entrada por disco a cada 6 horas, armazenando `PercentageUsed`, `AvailableSpare`, `DataUnitsWrittenBytes`, `MediaErrors`, `TemperatureC` e `CompositeHealth`).
     - `--install-schedule` / `--remove-schedule`: cria ou remove a Tarefa Agendada do Windows (`DLD_Disk_HealthMonitor`) apontando para o `AppExecutionAlias` (na build MSIX) ou para o caminho estável do `DLD.Helper.exe` (na build portátil), rodando `--scan-health` no logon e a cada 1 hora silenciosamente.
     - `--optimize <id> [--volume <letra>]` / `--revert <id> [--volume <letra>]` / `--check-optimizations`: inspeciona o estado atual das otimizações, grava o estado original em `%ProgramData%\DLD_Disk\optimizer_backup.json` (sem sobrescrever o backup original caso já exista) e aplica ou restaura a configuração.

3. **`DLD.Widget` (WPF App — `net8.0-windows10.0.19041.0`, `asInvoker`)**
   - Processo principal sempre residente (ícone na bandeja + widget flutuante).
   - **Nunca pede UAC ao abrir.**
   - Lê imediatamente o último `health_snapshot.json` (se existir) e inicia o monitoramento leve de Uso % (a cada **1,5s**) e Espaço Livre % (a cada **30s**).
   - Monitora alterações em `health_snapshot.json` via `FileSystemWatcher` (ou checagem leve a cada 60s) para refletir instantaneamente novas leituras feitas pelo `DLD.Helper`.
   - Se a tarefa agendada não estiver ativa e o usuário clicar em "Atualizar Saúde" ou "Ativar Monitoramento Automático", invoca `DLD.Helper.exe` via `ShellExecute` (`Verb = "runas"`).
   - Envia notificações nativas do Windows (*Toast*) quando surge um alerta novo ou quando a saúde/blocos reserva caem de patamar (com cooldown de 6h por alerta igual para não incomodar).

4. **`DLD.Packaging` (Projeto MSIX — `wapproj` ou script de empacotamento `MakeAppx`)**
   - Empacota `DLD.Widget.exe` e `DLD.Helper.exe` com manifestos, ícones e recursos em PT-BR prontos para assinatura e upload no Microsoft Partner Center.

---

## 6. Algoritmo de Saúde Composta (`0–100%`) e Regras de Alerta

O objetivo é impedir que um SSD perto de travar em *read-only* apareça como "saudável". O cálculo é transparente e o usuário pode ver todos os fatores individuais ao passar o mouse ou abrir os detalhes do disco.

### 6.1 Discos NVMe (Log Page `0x02`)

Campos lidos do buffer de 512 bytes:
- `CriticalWarning` (byte 0):
  - Bit 0 (`0x01`): *Available Spare* abaixo do limiar.
  - Bit 1 (`0x02`): Temperatura acima do limiar crítico.
  - Bit 2 (`0x04`): Confiabilidade do subsistema NVM degradada.
  - Bit 3 (`0x08`): Mídia colocada em modo somente leitura (*Read-Only*).
  - Bit 4 (`0x10`): Falha no backup de memória volátil.
- `CompositeTemperature` (bytes 1–2, Kelvin → `°C = K - 273`).
- `AvailableSpare` (byte 3, `0–100%`).
- `AvailableSpareThreshold` (byte 4, `0–100%`, típico `10%`).
- `PercentageUsed` (byte 5, `0–255%`).
- `DataUnitsWritten` (bytes 48–63, 128-bit; `Bytes = valor × 512.000`).
- `PowerOnHours` (bytes 128–143).
- `MediaErrors` (bytes 160–175).

**Fórmula da Saúde Composta NVMe:**
1. **Score de desgaste:** `wearScore = clamp(100 - PercentageUsed, 0, 100)`
2. **Score de blocos reserva (*Available Spare*):**
   - Se `AvailableSpareThreshold == 0` ou `AvailableSpareThreshold >= 100`: `spareScore = AvailableSpare`.
   - Se `AvailableSpare <= AvailableSpareThreshold`: `spareScore = min(15, AvailableSpare)`.
   - Caso contrário: `spareScore = round(((AvailableSpare - AvailableSpareThreshold) / (100.0 - AvailableSpareThreshold)) * 100)`.
   - *Exemplo:* se o limiar é `10%` e o `AvailableSpare` caiu para `30%`, mesmo que `PercentageUsed` seja apenas `20%` (`wearScore = 80`), `spareScore` será `22%` — denunciando o consumo acelerado de blocos reserva muito antes do travamento.
3. **Penalidade por erros de mídia (`MediaErrors`):**
   - `0` erros → `0`
   - `1–10` erros → `-10`
   - `11–100` erros → `-25`
   - `> 100` erros → `-40`
4. **Composição base:** `health = clamp(min(wearScore, spareScore) - mediaErrorPenalty, 0, 100)`
5. **Tetos críticos (*Hard Caps*):**
   - `CriticalWarning & 0x08` (Read-Only) **ou** `IOCTL_DISK_IS_WRITABLE` retornar `ERROR_WRITE_PROTECT` → `health = 0` + alerta **CRÍTICO: Disco em modo somente leitura (Read-Only). Faça backup imediatamente.**
   - `CriticalWarning & 0x01` ou `AvailableSpare <= AvailableSpareThreshold` → `health = min(health, 15)` + alerta **CRÍTICO: Blocos reserva no limite — risco iminente de travamento em Read-Only.**
   - `CriticalWarning & 0x04` → `health = min(health, 20)` + alerta **CRÍTICO: Degradação severa de confiabilidade reportada pela controladora.**
   - `AvailableSpare` abaixo de `AvailableSpareThreshold + 15` (ex.: `< 25%` quando limiar é `10%`) → alerta **ATENÇÃO: Blocos reserva em queda (`X%`). Acompanhe de perto e mantenha backup em dia.**

### 6.2 Discos SATA (SSD e HDD)

Atributos SMART inspecionados (valores brutos e normalizados):
- `0x05` (Setores Realocados), `0xC5` (Setores Pendentes), `0xC6` (Setores Incorrigíveis), `0xC2`/`0xBE` (Temperatura).
- Para SSDs SATA, vida restante de desgaste (primeiro disponível na ordem): `0xE7` (SSD Life Left), `0xCA` (Percent Lifetime Remaining), `0xAD` (Wear Leveling Count), `0xE9`/`0xB1` (Media Wearout Indicator).

**Fórmula da Saúde Composta SATA:**
1. Base inicial: `wearScore` (se SSD e atributo de desgaste disponível) ou `100` (HDD).
2. Penalidades por integridade de setores:
   - `0xC6` (Incorrigíveis) > 0: teto máximo `30%`, penalidade `-20` por setor (até `-70`), alerta **CRÍTICO: Setores incorrigíveis detectados.**
   - `0xC5` (Pendentes) > 0: teto máximo `45%`, penalidade `-15` por setor (até `-60`), alerta **CRÍTICO: Setores pendentes aguardando realocação.**
   - `0x05` (Realocados) > 0: penalidade progressiva (`1–5`: `-10`, `6–20`: `-25`, `21–50`: `-45`, `>50`: `-70`), alerta de atenção ou crítico conforme quantidade.
3. `health = clamp(min(base, cap) - sectorPenalties, 0, 100)`.
4. Se `IOCTL_DISK_IS_WRITABLE` indicar proteção contra escrita → `health = 0` + alerta **CRÍTICO: Disco em modo somente leitura (Read-Only).**

### 6.3 Alertas Transversais (NVMe, SATA e HDD)
- **Temperatura:** NVMe/SSD `>= 65°C` (Atenção) / `>= 75°C` ou `CriticalWarning & 0x02` (Crítico); HDD `>= 50°C` (Atenção) / `>= 58°C` (Crítico). Temperatura alta gera alerta visual e notificação, mas não reduz permanentemente a % de saúde de desgaste.
- **Espaço livre baixo em SSD:** `< 15%` (configurável pelo usuário) → **Atenção: espaço livre baixo acelera o desgaste do SSD**; `< 10%` → **Crítico: espaço livre muito baixo (<10%)**.
- **SMART indisponível:** exibe `N/D` (nunca `100%`) e indica claramente o motivo (permissão pendente ou interface USB sem suporte SMART).

---

## 7. Design da Interface (Widget e Janelas)

### 7.1 Widget Flutuante
- **Estética:** cartão compacto, sem borda de janela tradicional, cantos arredondados (10px), borda sutil de 1px, fundo translúcido (opacidade configurável entre 40% e 100%, padrão 88%), tema **Escuro** (padrão), **Claro** ou **Seguir Windows**.
- **Tipografia:** `Segoe UI Variable` (fallback `Segoe UI`), com dígitos tabulares para evitar tremor visual quando as porcentagens mudam.
- **Estrutura visual (esboço):**

```text
┌─────────────────────────────────────────┐
│ DLD Disk                        ⚙  ↻  ─ │
├─────────────────────────────────────────┤
│ ● Netac NVMe SSD 500GB            41°C  │
│   Uso 8%    Livre 44%    Saúde 96%      │
├─────────────────────────────────────────┤
│ ▲ ADATA SX6000LNP                 45°C  │
│   Uso 0%    Livre 12%    Saúde 0%       │
│   ⚠ Read-Only: faça backup já!          │
├─────────────────────────────────────────┤
│ ● WDC WD10EARS-00Y5B1             34°C  │
│   Uso 2%    Livre 61%    Saúde 92%      │
└─────────────────────────────────────────┘
```

- **Cores semânticas:**
  - Verde (`#34D399`): Saúde ≥ 70% e sem alertas.
  - Âmbar (`#FBBF24`): Saúde 30–69% ou alerta de atenção (ex.: espaço < 15%, temperatura elevada, blocos reserva caindo).
  - Vermelho (`#F87171`): Saúde < 30% ou alerta crítico (*Read-Only*, blocos reserva no limiar, setores incorrigíveis).
  - Cinza (`#9CA3AF`): Saúde `N/D` (leitura SMART ainda não autorizada ou indisponível).
- **Posicionamento e comportamento:**
  - Padrão: **Canto superior direito** do monitor principal com margem de 16px.
  - Arrastar livremente pelo cabeçalho (com opção **Travar posição**).
  - Presets rápidos nas configurações: *Superior Direito*, *Superior Esquerdo*, *Inferior Direito*, *Inferior Esquerdo* + escolha do monitor.
  - Camada configurável: **Fixar na área de trabalho** (padrão — usa ordem Z inferior `HWND_BOTTOM` + `WS_EX_TOOLWINDOW`, ficando atrás de janelas normais e em tela cheia sem hacks frágeis de `WorkerW` que quebram no Win11 24H2; minimiza normalmente com `Win+D`), **Sempre no topo**, e **Modo clique-através** (*Click-through*, desativável pela bandeja do sistema). *(Decisão técnica proposta para máxima estabilidade no Win10/11.)*
  - Hover sobre qualquer disco abre tooltip resumido com: `Available Spare`, `Desgaste`, `Total Gravado (TBW)`, `Erros de Mídia` e horário da última verificação.
  - Clique em um disco abre a janela de **Detalhes, Histórico e Otimizador**.

### 7.2 Janela Principal (Detalhes, Otimizador e Configurações)
Organizada em 4 abas limpas:
1. **Saúde dos Discos:** ficha detalhada de cada unidade, decomposição exata de como a % de saúde foi calculada, alertas ativos e um resumo leve do histórico após 7 dias de coleta exibindo **ritmo médio de escrita (`GB/dia`) e projeção anual (`TB/ano`)** para NVMe (a partir de `DataUnitsWritten`); uma estimativa orientativa de tempo restante só é exibida quando houver variação mensurável de `PercentageUsed` ou se o usuário opcionalmente informar o TBW nominal do fabricante para aquele disco (caso contrário, exibe *"Ritmo atual: X GB/dia — desgaste estável no período"*). *(Decisão técnica proposta para evitar estimativas imprecisas.)*
2. **Otimizador (Longevidade):** cartões individuais para cada ajuste opt-in com explicação clara, trade-off, status atual e botão **Aplicar** / **Desfazer (Restaurar)**.
3. **Configurações:** posição/monitor, tema, opacidade, travar posição, clique-através, iniciar com o Windows, ativar/desativar tarefa horária de SMART, limite de alerta de espaço livre (padrão 15%), silenciar alertas por disco.
4. **Sobre & Apoio:** versão, explicação da fórmula de saúde, link para o repositório GitHub e (na build fora da Microsoft Store) botões discretos para apoiar via LivePix (`https://livepix.gg/gusame` e `https://livepix.gg/gusame/assinatura`).

---

## 8. Otimizador de Longevidade (Opt-in com Reversão)

Nenhuma alteração é feita sem clique explícito do usuário. Antes de aplicar qualquer ajuste, `DLD.Helper` lê o estado atual do Windows e grava em `%ProgramData%\DLD_Disk\optimizer_backup.json` (preservando o valor original da primeira captura). O botão **Desfazer** restaura exatamente aquele valor original.

| # | Otimização | Ação técnica (`DLD.Helper`) | Benefício para o SSD | Efeito colateral informado ao usuário |
| :--- | :--- | :--- | :--- | :--- |
| 1 | **Garantir TRIM ativo e agendado** | `fsutil behavior set DisableDeleteNotify 0` (NTFS/ReFS) + habilitar tarefa `\Microsoft\Windows\Defrag\ScheduledDefrag` (que executa ReTrim em SSDs). | Mantém blocos livres reciclados e reduz amplificação de escrita. | Nenhum relevante em uso normal (arquivos apagados ficam irrecuperáveis mais rápido). |
| 2 | **Desativar Hibernação (`hiberfil.sys`)** | `powercfg /h off` (backup guarda estado anterior de `HibernateEnabled`). | Libera vários GB de espaço livre no SSD do sistema e evita gravações de toda a RAM no disco. | Remove a opção *Hibernar* e a *Inicialização Rápida* do Windows. |
| 3 | **Desativar carimbo de Último Acesso NTFS** | `fsutil behavior set disablelastaccess 1` (se não estiver gerenciado/desativado). | Evita gravações de metadados a cada leitura de arquivo. | Programas que dependem da data de último acesso de arquivos deixam de vê-la atualizada. |
| 4 | **Desativar Indexação em volumes SSD secundários** | Adiciona regra de exclusão para o volume selecionado via COM API **`ISearchCrawlScopeManager`** do Windows Search (instantâneo, zero amplificação de escrita, reversão limpa removendo a regra; bloqueado para o volume do sistema `C:` para não degradar o Menu Iniciar e Configurações). *(Decisão técnica proposta.)* | Reduz gravações contínuas em segundo plano pelo Windows Search em discos de jogos/arquivos. | Pesquisas instantâneas pelo Windows Search naquele volume secundário ficam desativadas. |
| 5 | **Desativar SysMain (Superfetch)** *(oferecido apenas se o sistema tiver SSD no disco C:)* | Altera `Start` do serviço `SysMain` para `Disabled` e para o serviço (backup salva `Start` original, ex.: `Automatic`). | Reduz atividade de pré-carregamento e escritas de cache em SSDs já rápidos. | Abertura de alguns aplicativos pode perder otimização adaptativa do Windows. |

Além dos 5 ajustes acima, o usuário pode ativar um **Monitor de Reserva de Espaço Livre** (padrão 15% por SSD), que não altera o sistema operacional, mas avisa proativamente quando o disco está ficando cheio demais para manter o *wear leveling* saudável.

---

## 9. Publicação: GitHub (PT-BR) e Microsoft Store (MSIX)

### 9.1 Repositório Público no GitHub (`gusavior/DLD_Disk`)
- Todo conteúdo escrito em **português do Brasil**, claro e acolhedor:
  - `README.md`: história real que motivou o projeto, captura/esboço do visual, lista de recursos, explicação transparente do cálculo de saúde composta, tabela do otimizador reversível, guia de instalação (GitHub Releases e Microsoft Store), como compilar do código-fonte, garantia de privacidade (100% offline), e seção **Apoie o Projeto** com:
    - Apoio pontual (LivePix): `https://livepix.gg/gusame`
    - Assinatura mensal (LivePix): `https://livepix.gg/gusame/assinatura`
  - `docs/SAUDE_SMART.md`: explicação detalhada dos atributos NVMe/SATA lidos e da fórmula de saúde.
  - `docs/OTIMIZADOR.md`: detalhes técnicos de cada ajuste, onde o backup é salvo e como reverter manualmente se necessário.
  - `docs/MICROSOFT_STORE.md`: guia passo a passo para empacotar o `.msix`, criar a conta gratuita no Partner Center, configurar o menor preço pago da loja em BRL e submeter para certificação.
  - `CONTRIBUTING.md` e `LICENSE` (MIT).
- GitHub Actions workflow opcional (`.github/workflows/build.yml`) para compilar, rodar testes unitários e validar o projeto automaticamente a cada push/PR.

### 9.2 Preparação para Microsoft Store
- Projeto de empacotamento MSIX configurado com:
  - `Package.appxmanifest` usando `runFullTrust` + `AppExecutionAlias` para `DLD.Helper.exe` (sem exigir `allowElevation` nem `packagedServices`, facilitando a aprovação na Microsoft Store).
  - Auto-inicialização compatível com os dois modos: `StartupTask` no MSIX e chave `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` na versão portátil do GitHub.
  - Flag de build `/p:StoreBuild=true` que compila `DLD.Widget` com a constante `STORE_BUILD` (removendo links externos de pagamento dentro da UI da versão Store).
  - Ícones em todos os tamanhos exigidos pela Store (`Square44x44Logo`, `Square150x150Logo`, `StoreLogo`, etc.).
- Na submissão ao Partner Center (etapa feita manualmente pelo autor com sua conta Microsoft): selecionar a **menor faixa paga disponível** para o Brasil (e mercados globais).

---

## 10. O Que Fica a Cargo do Implementador

Os seguintes detalhes ficam sob decisão técnica na etapa de planejamento/implementação, desde que respeitem as restrições acima:
- Nomes internos de classes, namespaces, ViewModels e organização interna de pastas em `src/` e `tests/`.
- Paleta exata de cores de superfície/bordas dentro dos temas Escuro e Claro, desde que mantenha alto contraste e boa legibilidade.
- Estratégia exata de geração de ícones vetoriais/PNG para a bandeja e para os assets do MSIX.
- Mocks e fixtures binárias dos buffers NVMe (512 bytes) e SATA SMART (512 bytes) para a suíte de testes unitários (`xUnit`).
- Detalhes de sincronização segura de arquivos JSON (escrita em `.tmp` + `File.Move(..., overwrite: true)`).
