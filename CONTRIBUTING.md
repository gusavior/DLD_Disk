# Contribuindo com o DLD Disk

Obrigado pelo interesse em ajudar a evoluir o **DLD Disk** (*Don't Let Die Disk*)! Toda contribuição — relato de bug, melhoria de suporte a controladoras SMART, tradução, acessibilidade ou otimização de desempenho — é muito bem-vinda.

## Estrutura do Projeto

- `src/DLD.Core` — Modelos, parsers binários NVMe/SATA, cálculo de saúde composta, histórico, persistência atômica e interop Win32 (`DeviceIoControl` + `Pdh.dll`).
- `src/DLD.Helper` — Executável auxiliar sem janela (`asInvoker`, elevado sob demanda via `runas` ou tarefa agendada) responsável por ler SMART/NVMe e aplicar/reverter otimizações.
- `src/DLD.Widget` — Interface WPF do widget flutuante, bandeja do sistema e janela principal de 4 abas.
- `tests/DLD.Core.Tests` — Suíte de testes unitários em `xUnit`.
- `packaging/` — Manifesto MSIX e scripts de empacotamento portátil e Microsoft Store.

## Regras de Qualidade

1. **Idioma:** toda interface voltada ao usuário e documentação deve estar em **português do Brasil (pt-BR)** claro e direto.
2. **Testes primeiro:** alterações na lógica de saúde (`CompositeHealthCalculator`), parsers binários (`NvmeSmartParser`, `SataSmartParser`), histórico (`HistoryAnalyzer`) ou coordenador de otimização (`OptimizerCoordinator`) devem incluir testes em `DLD.Core.Tests`.
3. **Conformidade Microsoft Store:** nunca adicione `requireAdministrator` no `app.manifest` de `DLD.Widget` ou `DLD.Helper`, e mantenha links externos de pagamento/doação protegidos por `#if !STORE_BUILD`.
4. **Segurança no Otimizador:** toda nova otimização deve ser 100% opt-in, salvar o estado original antes de aplicar e oferecer reversão confiável.

## Como Enviar um Pull Request

```powershell
# 1. Faça um fork e crie sua branch
git checkout -b feat/minha-melhoria

# 2. Rode os testes e verifique builds padrão e Store
dotnet test DLD_Disk.sln
dotnet build DLD_Disk.sln -c Release
dotnet build src/DLD.Widget/DLD.Widget.csproj -c Release -p:StoreBuild=true

# 3. Abra o Pull Request descrevendo o cenário testado
```
