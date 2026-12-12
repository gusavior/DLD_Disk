# Política de Privacidade — DLD Disk

**Última atualização:** 12 de dezembro de 2026  
**Desenvolvedor:** Gustavo (`gusavior`)  
**Contato / Repositório:** https://github.com/gusavior/DLD_Disk

---

## Resumo (Português do Brasil)

O **DLD Disk** (*Don't Let Die Disk*) é um aplicativo utilitário **100% offline** para Windows 10 e Windows 11.

1. **Coleta de dados pessoais:** o DLD Disk **não coleta, não armazena, não compartilha e não transmite** quaisquer informações pessoais identificáveis (nome, e-mail, endereço, localização, arquivos pessoais, contatos ou histórico de navegação).
2. **Sem conexões de rede ou telemetria:** o aplicativo não possui telemetria, analytics, anúncios nem servidores remotos. Nenhum dado sai do seu computador.
3. **Armazenamento estritamente local:** o aplicativo salva exclusivamente no próprio dispositivo do usuário:
   - Preferências visuais e de alerta em `%LocalAppData%\DLD_Disk\settings.json`.
   - Leituras técnicas locais de saúde dos discos (SMART/NVMe), histórico local de gravação e backup das configurações alteradas no otimizador opt-in em `%ProgramData%\DLD_Disk\`.
4. **Uso de `runFullTrust`:** a permissão desktop `runFullTrust` é utilizada apenas localmente para ler contadores de desempenho (`PDH`), espaço livre em volumes, atributos de hardware SMART/NVMe dos discos e aplicar/reverter otimizações opt-in autorizadas pelo usuário.
5. **Exclusão de dados:** o usuário pode remover todos os arquivos locais a qualquer momento apagando as pastas `%LocalAppData%\DLD_Disk` e `%ProgramData%\DLD_Disk`.

---

## Privacy Policy Summary (English)

**DLD Disk** (*Don't Let Die Disk*) is a **100% offline** disk health monitoring utility for Windows 10 and Windows 11.

- **No personal data collection:** DLD Disk does **not** access, collect, store, share, or transmit any personal information or telemetry.
- **No network traffic:** The application makes zero network connections and contains no ads, trackers, or analytics.
- **Local-only data:** Only user widget preferences (`%LocalAppData%\DLD_Disk\`) and local hardware disk SMART/NVMe snapshots, local wear history, and opt-in optimizer rollback backups (`%ProgramData%\DLD_Disk\`) are stored on the user's machine.
- **Purpose of `runFullTrust`:** Used solely to query local Windows storage APIs (PDH, WMI, `DeviceIoControl` for NVMe/SATA SMART) and apply/revert user-approved storage optimizations locally.
- **Contact:** https://github.com/gusavior/DLD_Disk/issues
