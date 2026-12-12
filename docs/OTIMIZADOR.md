# Otimizador de Longevidade — Detalhes Técnicos e Reversão

O otimizador do **DLD Disk** segue duas regras rígidas:
1. **100% opt-in:** nenhuma configuração do Windows é modificada sem clique explícito do usuário e confirmação do UAC.
2. **Backup imutável antes da primeira alteração:** o valor original do sistema é gravado em `%ProgramData%\DLD_Disk\optimizer_backup.json` e preservado mesmo se a otimização for reaplicada, garantindo que o botão **Desfazer** restaure fielmente o estado anterior.

---

## Otimizações Incluídas

### 1. Garantir TRIM ativo e agendado
- **O que faz:** executa `fsutil behavior set DisableDeleteNotify 0` e habilita a tarefa nativa `\Microsoft\Windows\Defrag\ScheduledDefrag` (que executa *ReTrim* em SSDs).
- **Reversão manual:** `fsutil behavior set DisableDeleteNotify <valor_original>`

### 2. Desativar Hibernação (`hiberfil.sys`)
- **O que faz:** executa `powercfg /h off`, removendo o arquivo `hiberfil.sys` (frequentemente 6–16 GB) do SSD do sistema e evitando gravações completas da RAM no disco.
- **Trade-off:** desativa a opção *Hibernar* e a *Inicialização Rápida* do Windows.
- **Reversão manual:** `powercfg /h on`

### 3. Desativar carimbo de Último Acesso NTFS
- **O que faz:** executa `fsutil behavior set disablelastaccess 1`, evitando escritas constantes de metadados de data de acesso a cada leitura de arquivo.
- **Reversão manual:** `fsutil behavior set disablelastaccess <valor_original>` (padrão típico do Windows: `2` ou `3`).

### 4. Desativar Indexação em volumes SSD secundários
- **O que faz:** usa a API COM nativa **`ISearchCrawlScopeManager`** do Windows Search para adicionar uma regra de exclusão instantânea para o volume escolhido (ex.: `file:///D:\`). Diferente de alterar atributos NTFS recursivamente, isso é imediato e gera **zero amplificação de escrita**.
- **Proteção integrada:** o volume do sistema (`C:` / `%SystemDrive%`) é bloqueado por padrão para nunca degradar a busca do Menu Iniciar ou das Configurações do Windows.
- **Reversão manual:** *Opções de Indexação* no Painel de Controle → *Modificar* → remover exclusão do volume.

### 5. Desativar SysMain (Superfetch) *(apenas quando `C:` é SSD)*
- **O que faz:** altera o tipo de inicialização do serviço `SysMain` para `Disabled` (`Start = 4`) e interrompe o serviço, reduzindo leituras/gravações contínuas de pré-carregamento em segundo plano.
- **Reversão manual (PowerShell como Administrador):**
  ```powershell
  Set-Service -Name SysMain -StartupType Automatic
  Start-Service -Name SysMain
  ```
